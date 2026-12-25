// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU AGPL version 3.
//
// SPDX-License-Identifier: AGPL-3.0-only

import { WebSearchEngine, sourceMetadataFields } from "@onlyoffice/ai-chat/core";
import type { WebSearchConfig } from "@onlyoffice/ai-chat/core";

import logger from "../log.js";
import { isObject } from "../narrow.js";
import { markForwardHeadersToProvider } from "../requestContext.js";
import { safeResolveSource } from "../storage/docspaceFilesApi.js";
import type { SourceMeta } from "../storage/docspaceFilesApi.js";
import { storage } from "../storage/index.js";
import { asyncHandler, ENTITY_ID_PARAM, ENTITY_KIND_PARAM, sourceKindOf } from "./_helpers.js";
import { failureForLog, refusalForLog } from "../storage/errorBody.js";
import { assertModelCallAccess } from "../storage/modelCallAccess.js";
import { providerFetch, readBodyCapped, withTimeout } from "../storage/httpClient.js";

// Web-search passthrough for the document editor's AI plugin.
//
// In the editor the `web_search` / `web_crawling` tools run inside the
// plugin's client-side engine, but the plugin only holds a placeholder
// config — the real provider (ONLYOFFICE gateway or Exa) and its key
// live in the portal's web-search settings and must not reach the
// browser. The plugin's request arrives here via the same
// `ai_onExternalFetch` bridge as chat completions, always in the
// ONLYOFFICE wire shape (`{ engine: "exa", query | urls, ... }`), and
// this controller re-dispatches it against the portal's active config,
// mirroring the provider branching of ai-chat's web-search source.
//
// The plugin's `formatResponse` treats any non-2xx as an error payload,
// so provider failures pass through with their status and body.
//
// Like the OpenAI passthrough, the plugin names the entry the search is
// billed to through the `entityId` / `entityKind` query parameters. The
// source is resolved server-side from the Files API under the caller's
// credentials and added to the ONLYOFFICE-gateway body as the `metadata`
// object (`source_id` / `source_type` / `source_title`) — the same shape the
// library's own web-search source sends for an engine round. A plugin that
// sends no entry, or names one the caller cannot see, yields no metadata.

const EXA_BASE_URL = "https://api.exa.ai";

// The largest answer of a search provider that is relayed. A page of results with their
// texts is far below it; the provider is another party's server, so its answer is not read
// without a bound.
const MAX_ANSWER_BYTES = 10 * 1024 * 1024;

// The most pages one `contents` request names. Every address is fetched by the portal's search
// provider on the portal's key, so the count is bounded here and not left to the provider.
export const MAX_CONTENT_URLS = 20;

function queryParam(originalUrl: string, name: string): string | undefined {
  const queryIndex = originalUrl.indexOf("?");
  if (queryIndex < 0) {
    return undefined;
  }
  return new URLSearchParams(originalUrl.slice(queryIndex + 1)).get(name) ?? undefined;
}

function usesOnlyofficeBranch(config: WebSearchConfig): boolean {
  return config.isCloudProvider === true || !isExaProvider(config.provider);
}

const engine = new WebSearchEngine({ storage });

function isExaProvider(provider: string): boolean {
  return provider.toLowerCase() === "exa";
}

function normalizeBaseUrl(baseUrl: string): string {
  return baseUrl.endsWith("/") ? baseUrl : `${baseUrl}/`;
}

type UpstreamRequest = {
  url: string;
  headers: Record<string, string>;
  body: string;
};

// Rebuild the outgoing request for the portal's active provider. The
// incoming body is always the ONLYOFFICE-branch shape produced by the
// plugin's placeholder config; the Exa branch re-encodes it exactly the
// way ai-chat's own source does for that provider.
function buildUpstream(
  config: WebSearchConfig,
  subPath: "search" | "contents",
  incoming: Record<string, unknown>,
  source: SourceMeta | undefined,
): UpstreamRequest | undefined {
  if (usesOnlyofficeBranch(config)) {
    const baseUrl = config.baseUrl || (config.isCloudProvider ? config.provider : "");
    if (!baseUrl) {
      return undefined;
    }
    // Inserted first so a `metadata` the plugin sent itself wins, matching
    // the OpenAI passthrough. Only this branch: Exa has no use for it.
    const metadata = sourceMetadataFields(source);
    return {
      url: new URL(subPath, normalizeBaseUrl(baseUrl)).href,
      headers: {
        "Content-Type": "application/json",
        ...(config.key ? { Authorization: `Bearer ${config.key}` } : {}),
        ...config.headers,
      },
      body: JSON.stringify(metadata ? { metadata, ...incoming } : incoming),
    };
  }
  return {
    url: `${EXA_BASE_URL}/${subPath}`,
    headers: {
      "Content-Type": "application/json",
      "x-api-key": config.key ?? "",
    },
    body: JSON.stringify(
      subPath === "search"
        ? {
            query: incoming["query"],
            text: true,
            numResults: 5,
            livecrawl: "preferred",
          }
        : { urls: incoming["urls"], text: true },
    ),
  };
}

// The plugin's body goes to the gateway as-is, and the gateway answers a
// wrong field type with a 500 that names its Go struct fields. Check the
// fields this route documents before anything is sent, so a malformed body
// is a 400 naming the field (Bugs 84433, 84434).
function bodyError(
  subPath: "search" | "contents",
  body: Record<string, unknown>,
): { error: string; field: string } | undefined {
  const engineName = body["engine"];
  if (engineName !== undefined && engineName !== null && typeof engineName !== "string") {
    return { error: "engine must be a string", field: "engine" };
  }
  if (subPath === "search") {
    const query = body["query"];
    if (typeof query !== "string" || query.trim().length === 0) {
      return { error: "query is required and must be a non-empty string", field: "query" };
    }
    const numResults = body["numResults"];
    if (
      numResults !== undefined &&
      numResults !== null &&
      (typeof numResults !== "number" || !Number.isInteger(numResults) || numResults < 1)
    ) {
      return { error: "numResults must be a positive integer", field: "numResults" };
    }
    return undefined;
  }
  const urls = body["urls"];
  if (
    !Array.isArray(urls) ||
    urls.length === 0 ||
    !urls.every((u) => typeof u === "string" && u.trim().length > 0)
  ) {
    return { error: "urls is required and must be a non-empty array of strings", field: "urls" };
  }
  // Counted as they are sent on: a page named twice is one address.
  if (new Set<unknown>(urls).size > MAX_CONTENT_URLS) {
    return { error: `urls must name at most ${MAX_CONTENT_URLS} addresses`, field: "urls" };
  }
  return undefined;
}

function passthrough(subPath: "search" | "contents") {
  return asyncHandler(async (req, res) => {
    // Needed so an ONLYOFFICE-gateway config resolved from storage gets
    // the caller's forwarded auth headers, same as the chat engine does.
    markForwardHeadersToProvider();

    // First, before the configuration is read: a caller whose token or API key
    // lacks the write scope is refused whatever provider is configured.
    await assertModelCallAccess();
    const config = await engine.getActiveConfig(undefined);
    if (!config) {
      res.status(404).json({ error: "Web search is not configured" });
      return;
    }

    // The Files API round trip is spent only where the answer is used — the
    // Exa branch sends no metadata.
    const source = usesOnlyofficeBranch(config)
      ? await safeResolveSource(
          queryParam(req.originalUrl, ENTITY_ID_PARAM),
          sourceKindOf(queryParam(req.originalUrl, ENTITY_KIND_PARAM) ?? null),
        )
      : undefined;

    const incoming = isObject(req.body) ? req.body : {};
    const problem = bodyError(subPath, incoming);
    if (problem) {
      res.status(400).json(problem);
      return;
    }
    // A page named twice is fetched once (ts-ai-failure-paths.md §4).
    const urls = incoming["urls"];
    const request =
      subPath === "contents" && Array.isArray(urls)
        ? { ...incoming, urls: [...new Set<unknown>(urls)] }
        : incoming;
    const upstream = buildUpstream(config, subPath, request, source);
    if (!upstream) {
      res.status(404).json({ error: "Web search is not configured" });
      return;
    }

    const controller = new AbortController();
    res.on("close", () => {
      if (!res.writableEnded && !controller.signal.aborted) {
        controller.abort();
      }
    });

    // One bound for the call and for the reading of its answer: a provider that stalls would
    // otherwise hold the request until the client gives up.
    const { signal, cancel } = withTimeout(controller.signal);
    try {
      let response: globalThis.Response;
      try {
        // Bounded by the signal above, which covers the reading of the answer too.
        response = await providerFetch(
          upstream.url,
          { method: "POST", headers: upstream.headers, body: upstream.body, signal },
          "none",
        );
      } catch (err) {
        if (err instanceof Error && err.name === "AbortError") {
          return;
        }
        logger.error(
          `web-search passthrough ${subPath}: upstream fetch failed: ${
            signal.aborted ? "upstream timeout" : failureForLog(err)
          }`,
        );
        res.status(502).json({ error: "Upstream request failed" });
        return;
      }

      // A 5xx from the gateway, or from the AI service in front of it, is not
      // relayed: its body carries internals (a stack trace, Go type names). The
      // log names the status and the size of that body, not the body, and the
      // client gets a fixed 502; 4xx answers still pass through for the
      // plugin's `formatResponse`.
      if (response.status >= 500) {
        logger.error(
          `web-search passthrough ${subPath}: upstream answered ${await refusalForLog(response)}`,
        );
        res.status(502).json({ error: "Upstream request failed" });
        return;
      }

      let answer: Uint8Array | null;
      try {
        answer = await readBodyCapped(response, MAX_ANSWER_BYTES);
      } catch (err) {
        if (err instanceof Error && err.name === "AbortError") {
          return;
        }
        logger.error(
          `web-search passthrough ${subPath}: reading the answer failed: ${
            signal.aborted ? "upstream timeout" : failureForLog(err)
          }`,
        );
        res.status(502).json({ error: "Upstream request failed" });
        return;
      }
      if (answer === null) {
        logger.error(
          `web-search passthrough ${subPath}: the answer is over ${MAX_ANSWER_BYTES} bytes`,
        );
        res.status(502).json({ error: "Upstream request failed" });
        return;
      }

      res.status(response.status);
      const contentType = response.headers.get("content-type");
      if (contentType) {
        res.setHeader("Content-Type", contentType);
      }
      res.setHeader("Cache-Control", "no-cache, no-transform");
      res.send(Buffer.from(answer));
    } finally {
      cancel();
    }
  });
}

export const webSearchPassthroughController = {
  search: passthrough("search"),
  contents: passthrough("contents"),
};
