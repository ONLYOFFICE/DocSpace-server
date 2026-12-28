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
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

import { WebSearchEngine } from "@onlyoffice/ai-chat/core";
import type { WebSearchConfig } from "@onlyoffice/ai-chat/core";
import { storage } from "../storage/index.js";
import { asyncHandler, callerSignal, unpackPositional } from "./_helpers.js";
import { headerSafeKeyError, isObject, readProp, withoutTrailingLineBreaks } from "../narrow.js";
import { assertSafeBaseUrl } from "../security.js";
import { assertEntityAccessible } from "../storage/docspaceFilesApi.js";
import { badRequest } from "../httpErrors.js";
import { markForwardHeadersToProvider } from "../requestContext.js";
import { assertModelCallAccess } from "../storage/modelCallAccess.js";
import {
  SearchAnswerTooLargeError,
  SearchProviderError,
  searchProviderFetch,
} from "../storage/searchProvider.js";
import logger from "../log.js";
import type { Response } from "express";

async function checkConfigUrl(config: WebSearchConfig): Promise<void> {
  await assertSafeBaseUrl(config.baseUrl);
}

const engine = new WebSearchEngine({ storage });

// The texts of `WebSearchEngine.crawl` for a portal without a web-search configuration and for a
// configuration whose provider the engine has no request for.
const NOT_CONFIGURED = "Web search is not configured.";
const UNSUPPORTED_PROVIDER = "Unsupported web search provider.";

// What failed when the request got its answer and the engine still reports an exception.
const UNREADABLE_ANSWER = "the answer cannot be read";

// The library's `SourceMeta`, which its core entry does not export.
type CrawlSource = NonNullable<Parameters<WebSearchEngine["crawl"]>[2]>;

// The write routes reach the C# storage only after validating the body and
// (configure) probing the provider, and testConnection never reaches it at
// all, so none of them inherits the downstream gates in time. Borrow them: a
// throwaway config read runs the same [AiFeature] (AI disabled) and
// employee-type (Guest) checks and rethrows their 403 before any body is
// judged or any outbound connection is made (Bugs 83234 / 83235 for the
// probe; 84312 / 84313 for configure; 84431 / 84432 for set-active-config).
async function assertWebSearchAccess(): Promise<void> {
  await storage.webSearch.read();
}

/** A field a client actually sent a value for; `null` counts as "not set". */
function isSet(value: unknown): boolean {
  return value !== undefined && value !== null;
}

/**
 * Reads the config argument of `configure` / `setActiveConfig`.
 *
 * `ApiProvider` and the widget send a positional array, so `unpackPositional` names the
 * first element `body`. A named object is passed through untouched, and the documented
 * name for that key is `config` - accept both rather than silently reading `undefined`.
 */
function unpackConfig(body: unknown): { body: unknown; entityId: unknown } {
  const args = unpackPositional(body, ["body", "entityId"] as const);
  return {
    body: args.body ?? readProp(args, "config"),
    entityId: args.entityId,
  };
}

/**
 * Narrow a request argument to a {@link WebSearchConfig}, or reject the
 * request with 400.
 *
 * Everything the engine cannot work with has to be refused here, because
 * the engine does not guard its input: `validateConfigShape` reads
 * `config.provider` straight away, so an absent or non-object config threw
 * a TypeError that the error boundary could only report as 500 (Bug 82812).
 * The cases that got there in practice were a body carrying the config
 * unwrapped (no `body`/`config` key, so `unpackConfig` yields `undefined`)
 * and an empty `{}`.
 *
 * Optional fields are type-checked rather than dropped: a mistyped `key`
 * or `baseUrl` is a malformed request, not a request without one. `null`
 * is the exception — it is the wire form of "not set" for a client that
 * serializes every field, and the read path (`parseWebSearchConfig`) has
 * always taken it as absent, so it is accepted here too.
 */
function asConfig(value: unknown): WebSearchConfig {
  if (!isObject(value)) {
    badRequest("config is required and must be an object");
  }
  const { provider, key, baseUrl, isCloudProvider, headers } = value;
  if (typeof provider !== "string" || !provider.trim()) {
    badRequest("config.provider is required and must be a non-empty string");
  }
  const config: WebSearchConfig = { provider };
  if (typeof key === "string") {
    config.key = key;
  } else if (isSet(key)) {
    badRequest("config.key must be a string");
  }
  if (typeof baseUrl === "string") {
    config.baseUrl = baseUrl;
  } else if (isSet(baseUrl)) {
    badRequest("config.baseUrl must be a string");
  }
  if (typeof isCloudProvider === "boolean") {
    config.isCloudProvider = isCloudProvider;
  } else if (isSet(isCloudProvider)) {
    badRequest("config.isCloudProvider must be a boolean");
  }
  if (isObject(headers)) {
    config.headers = asHeaders(headers);
  } else if (isSet(headers)) {
    badRequest("config.headers must be an object");
  }
  return config;
}

// The headers are sent to the provider with every search, so each value has to be a header
// value: a number or an object would reach the request as whatever its string form is.
function asHeaders(headers: Record<string, unknown>): Record<string, string> {
  const result: Record<string, string> = {};
  for (const [name, value] of Object.entries(headers)) {
    if (typeof value !== "string") {
      badRequest("config.headers values must be strings");
    }
    result[name] = value;
  }
  return result;
}

/**
 * Narrow the optional `entityId` argument, or reject with 400.
 *
 * Absent, null and empty all mean "portal-wide scope" — the widget omits the
 * argument that way. Anything else that is not a string (a repeated query
 * parameter arrives as an array) is a malformed request: it used to be
 * silently dropped by `asString`, so a scoped read answered with the
 * portal-wide configuration instead of refusing the request.
 */
function asEntityId(value: unknown): string | undefined {
  if (value === undefined || value === null) {
    return undefined;
  }
  if (typeof value !== "string") {
    badRequest("entityId must be a string");
  }
  return value.trim() ? value : undefined;
}

/** Reads the body of `POST /internal/web-search/crawl`, or rejects the request with 400. */
function asCrawlRequest(body: unknown): { url: string; source: CrawlSource | undefined } {
  const fields = isObject(body) ? body : {};
  const url = fields["url"];
  if (typeof url !== "string" || !url.trim()) {
    badRequest("url is required and must be a non-empty string");
  }
  return { url, source: asSource(fields["source"]) };
}

// The entry the crawl is billed to: only the ONLYOFFICE gateway reads it, as the request's
// `metadata`. Only the fields the library's `SourceMeta` names are passed on.
function asSource(value: unknown): CrawlSource | undefined {
  if (!isSet(value)) {
    return undefined;
  }
  if (!isObject(value)) {
    badRequest("source must be an object");
  }
  const { id, type, title } = value;
  if (typeof id !== "string" || !id.trim()) {
    badRequest("source.id is required and must be a non-empty string");
  }
  const source: CrawlSource = { id };
  if (typeof type === "string") {
    source.type = type;
  } else if (isSet(type)) {
    badRequest("source.type must be a string");
  }
  if (typeof title === "string") {
    source.title = title;
  } else if (isSet(title)) {
    badRequest("source.title must be a string");
  }
  return source;
}

// A key that cannot travel in a request header is refused in the engine's own refusal shape
// (`{ success: false, error }`, the field named), as the profile routes refuse one
// (`profilesController.sendKeyRefusal`): the chat client hands a non-2xx body back as a value only
// in this shape, so the form shows the message at the key input.
function refusedForKey(res: Response, config: WebSearchConfig): boolean {
  if (config.key === undefined) {
    return false;
  }
  // `fetch` drops the line breaks a header value ends with, so such a key works as it is.
  const message = headerSafeKeyError(withoutTrailingLineBreaks(config.key));
  if (!message) {
    return false;
  }
  res.status(400).json({ success: false, error: { field: "key", message, code: "invalid" } });
  return true;
}

export const webSearchController = {
  getActiveConfig: asyncHandler(async (req, res) => {
    await assertWebSearchAccess();
    const entityId = asEntityId(req.query["entityId"]);
    // A room config must not be readable by someone who cannot open the
    // room (Bug 82901). Inaccessible/unknown rooms surface as 404 — the
    // same convention as threads/create.
    await assertEntityAccessible(entityId);
    const config = await storage.webSearch.readForClient();
    res.json(config);
  }),

  isConfigured: asyncHandler(async (req, res) => {
    await assertWebSearchAccess();
    const entityId = asEntityId(req.query["entityId"]);
    await assertEntityAccessible(entityId);
    const value = await engine.isConfigured(entityId);
    res.json(value);
  }),

  testConnection: asyncHandler(async (req, res) => {
    // The access gate runs first: a Guest or an AI-disabled portal must get
    // its 403 rather than a report on the shape of the body it sent.
    await assertWebSearchAccess();
    const config = asConfig(req.body);
    if (refusedForKey(res, config)) {
      return;
    }
    await checkConfigUrl(config);
    const result = await engine.testConnection(config);
    res.json(result);
  }),

  configure: asyncHandler(async (req, res) => {
    await assertWebSearchAccess();
    const args = unpackConfig(req.body);
    const entityId = asEntityId(args.entityId);
    await assertEntityAccessible(entityId);
    const config = asConfig(args.body);
    if (refusedForKey(res, config)) {
      return;
    }
    await checkConfigUrl(config);
    const result = await engine.configure(config, entityId);
    // A configuration the provider probe refused is a client error, not a
    // stored outcome: nothing was saved, so answer 400 with the engine's
    // field-level reason rather than a 200 carrying `success: false`
    // (Bug 83994).
    res.status(result.success ? 200 : 400).json(result);
  }),

  setActiveConfig: asyncHandler(async (req, res) => {
    await assertWebSearchAccess();
    const args = unpackConfig(req.body);
    const entityId = asEntityId(args.entityId);
    await assertEntityAccessible(entityId);
    const config = asConfig(args.body);
    if (refusedForKey(res, config)) {
      return;
    }
    await checkConfigUrl(config);
    await engine.setActiveConfig(config, entityId);
    res.json({ success: true });
  }),

  // `POST /internal/web-search/crawl`: the text of one page, fetched by the portal's provider on
  // the portal's key, for the server (a website of a knowledge base). Registered outside the API
  // prefix in `routes.ts`, not bound from the catalog.
  crawlPage: asyncHandler(async (req, res) => {
    const caller = callerSignal(res);
    await assertWebSearchAccess();
    // An ONLYOFFICE configuration then goes through the AI gateway with the caller's headers,
    // as in a chat round (`withWebSearchProviderOverrides`).
    markForwardHeadersToProvider();
    await assertModelCallAccess();
    const { url, source } = asCrawlRequest(req.body);
    // The library leaves the reading of an answer without a bound, writes the error of a failed
    // request to its console logger and answers its text, so it is given a request that is bounded
    // and whose error does not carry the text of `fetch`, which may quote the key.
    let failure = UNREADABLE_ANSWER;
    let tooLarge = false;
    const engine = new WebSearchEngine({
      storage,
      fetch: async (input, init) => {
        failure = UNREADABLE_ANSWER;
        tooLarge = false;
        try {
          return await searchProviderFetch(input, { ...init }, caller);
        } catch (err) {
          // The library sends a request that threw once more, and the provider charges both. An
          // answer over the limit would come again as large, so the library gets a refusal
          // instead, which it does not repeat (`webSearchEngine.crawl.test.ts`); the status is
          // not relayed.
          if (err instanceof SearchAnswerTooLargeError) {
            failure = err.message;
            tooLarge = true;
            return new globalThis.Response(null, { status: 502 });
          }
          if (err instanceof SearchProviderError) {
            failure = err.message;
          }
          throw err;
        }
      },
    });
    const result = await engine.crawl([url], undefined, source);
    if (caller.aborted) {
      return;
    }
    if (!("error" in result)) {
      if (!Array.isArray(result.data)) {
        logger.error("web-search crawl: the provider answered no list of results");
        res.status(502).json({ error: "Upstream request failed" });
        return;
      }
      res.json({ data: result.data });
      return;
    }
    if (result.error === NOT_CONFIGURED) {
      res.status(409).json({ error: NOT_CONFIGURED });
      return;
    }
    if (tooLarge) {
      logger.error(`web-search crawl: the provider request failed: ${failure}`);
      res.status(502).json({ error: "Upstream request failed" });
      return;
    }
    // A provider status is relayed with the engine's text for it ("Network error: 429"); any
    // other text but the engine's own is an exception of the request or of the reading of its
    // answer, which the log names by its kind.
    if (typeof result.error === "number" || result.error === UNSUPPORTED_PROVIDER) {
      res.status(502).json({
        error: result.error,
        ...(result.message !== undefined ? { message: result.message } : {}),
      });
      return;
    }
    logger.error(`web-search crawl: the provider request failed: ${failure}`);
    res.status(502).json({ error: "Upstream request failed" });
  }),

  clear: asyncHandler(async (_req, res) => {
    await engine.clear();
    res.json({ success: true });
  }),
};
