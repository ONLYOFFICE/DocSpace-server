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

import { inspect } from "node:util";

import request from "supertest";
import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  docspace,
  docspaceError,
  http,
  HttpResponse,
  modelCallGate,
  useUpstream,
} from "./helpers/upstream.js";
import { ioTurn, listen, send, until } from "./helpers/rawHttp.js";
import { useFastTimers } from "./helpers/time.js";
import { createApp } from "../createApp.js";
import logger from "../log.js";
import { aiServiceBaseUrl } from "../storage/httpClient.js";

// `POST /internal/web-search/crawl` through the whole application and the real engine of the
// library: the route outside the API prefix, its 401 gate, the headers the server's call carries
// down to the AI service, and what `WebSearchEngine.crawl` answers for each provider outcome
// (dependency-behaviour.md §1), mapped to the route's status.

const upstream = useUpstream({ localApp: true });
const app = createApp();

const PATH = "/internal/web-search/crawl";
const url = "https://example.test/page";
const results = [{ url, title: "Page", text: "The text of the page" }];

// What the server's client sends: the user's cookie as Authorization, the portal's address in
// Origin and X-Forwarded-*, by which the .NET services find the tenant.
const PORTAL_HEADERS = {
  Authorization: "asc-auth-cookie",
  Origin: "https://portal.test",
  "X-Forwarded-Host": "portal.test",
  "X-Forwarded-Proto": "https",
};

// products/ASC.AI/Server/Models/ResponseDto/WebSearchConfigDto.cs, GET internal/ai/web-search.
function configIs(config: Record<string, unknown> | null): void {
  upstream.use(http.get(`${aiServiceBaseUrl}/internal/ai/web-search`, () => docspace(config)));
}

const GATEWAY = `${aiServiceBaseUrl}/api/2.0/ai/gateway/contents`;
// What WebSearchStorageService.ReadVerifiedAsync answers while the AI gateway is configured: the
// provider and the portal's address, no key.
const onlyoffice = { provider: "onlyoffice", key: null, baseUrl: "https://portal.test/" };

const crawl = (body: unknown, headers: Record<string, string> = PORTAL_HEADERS) =>
  request(app)
    .post(PATH)
    .set(headers)
    .send(body as object);

const paths = () => upstream.seen.map((r) => `${r.method} ${r.path}`);

describe("POST /internal/web-search/crawl", () => {
  it("answers 401 to a request with neither the session cookie nor Authorization", async () => {
    const reply = await request(app).post(PATH).send({ url });

    expect(reply.status).toBe(401);
    expect(reply.body).toEqual({ error: "Unauthorized" });
    expect(paths()).toEqual([]);
  });

  it("crawls the page through the AI gateway with the caller's headers", async () => {
    configIs(onlyoffice);
    upstream.use(
      modelCallGate(),
      http.post(GATEWAY, () => HttpResponse.json({ results })),
    );

    const reply = await crawl({ url, source: { id: "17", type: "Room", title: "Knowledge" } });

    expect(reply.status).toBe(200);
    expect(reply.body).toEqual({ data: results });
    expect(paths()).toEqual([
      "GET /internal/ai/web-search",
      "POST /internal/ai/modelCalls",
      "GET /internal/ai/web-search",
      "POST /api/2.0/ai/gateway/contents",
    ]);
    const gateway = upstream.seen[3];
    expect(gateway?.headers["authorization"]).toBe("asc-auth-cookie");
    expect(gateway?.body).toEqual({
      engine: "exa",
      urls: [url],
      metadata: { source_id: "17", source_type: "Room", source_title: "Knowledge" },
    });
  });

  it("carries the caller's Authorization, Origin and X-Forwarded-* to the AI service", async () => {
    configIs(onlyoffice);
    upstream.use(
      modelCallGate(),
      http.post(GATEWAY, () => HttpResponse.json({ results })),
    );

    await crawl({ url });

    for (const call of upstream.seen.slice(0, 3)) {
      expect(call.headers).toMatchObject({
        authorization: "asc-auth-cookie",
        origin: "https://portal.test",
        "x-forwarded-host": "portal.test",
        "x-forwarded-proto": "https",
      });
    }
  });

  it("takes the session cookie in place of Authorization", async () => {
    configIs(onlyoffice);
    upstream.use(
      modelCallGate(),
      http.post(GATEWAY, () => HttpResponse.json({ results })),
    );

    const reply = await crawl({ url }, { Cookie: "asc_auth_key=session" });

    expect(reply.status).toBe(200);
  });

  it("sends the portal's key to Exa and not the caller's credentials", async () => {
    configIs({ provider: "exa", key: "exa-key", baseUrl: null });
    upstream.use(
      modelCallGate(),
      http.post("https://api.exa.ai/contents", () => HttpResponse.json({ results })),
    );

    const reply = await crawl({ url });

    expect(reply.status).toBe(200);
    const exa = upstream.seen[3];
    expect(exa?.path).toBe("/contents");
    expect(exa?.headers["x-api-key"]).toBe("exa-key");
    expect(exa?.headers["authorization"]).toBeUndefined();
    expect(exa?.body).toEqual({ urls: [url], text: true });
  });

  it("answers 409 when the portal has no web-search configuration", async () => {
    configIs(null);
    upstream.use(modelCallGate());

    const reply = await crawl({ url });

    expect(reply.status).toBe(409);
    expect(reply.body).toEqual({ error: "Web search is not configured." });
  });

  it("answers 403 when the AI service refuses the configuration read", async () => {
    upstream.use(http.get(`${aiServiceBaseUrl}/internal/ai/web-search`, () => docspaceError(403)));

    const reply = await crawl({ url });

    expect(reply.status).toBe(403);
    expect(paths()).toEqual(["GET /internal/ai/web-search"]);
  });

  it("answers 502 with the status of a provider that refused the request", async () => {
    configIs(onlyoffice);
    upstream.use(
      modelCallGate(),
      http.post(GATEWAY, () => HttpResponse.json({ error: "slow down" }, { status: 429 })),
    );

    const reply = await crawl({ url });

    expect(reply.status).toBe(502);
    expect(reply.body).toEqual({ error: 429, message: "Network error: 429" });
  });

  it("answers 502 when the provider answers an error in place of the results", async () => {
    configIs(onlyoffice);
    upstream.use(
      modelCallGate(),
      http.post(GATEWAY, () => HttpResponse.json({ error: "invalid urls" })),
    );

    const reply = await crawl({ url });

    expect(reply.status).toBe(502);
    expect(reply.body).toEqual({ error: "Upstream request failed" });
  });

  it("answers 502 naming a provider the engine has no request for", async () => {
    configIs({ provider: "searxng", key: null, baseUrl: "https://search.test" });
    upstream.use(modelCallGate());

    const reply = await crawl({ url });

    expect(reply.status).toBe(502);
    expect(reply.body).toEqual({ error: "Unsupported web search provider." });
  });

  describe("with a provider that cannot be reached", () => {
    // The engine tries a failed request twice, a moment apart.
    useFastTimers();

    it("answers a fixed 502", async () => {
      configIs(onlyoffice);
      upstream.use(
        modelCallGate(),
        http.post(GATEWAY, () => HttpResponse.error()),
      );

      const reply = await crawl({ url });

      expect(reply.status).toBe(502);
      expect(reply.body).toEqual({ error: "Upstream request failed" });
      expect(paths().filter((p) => p === "POST /api/2.0/ai/gateway/contents")).toHaveLength(2);
    });
  });

  // The library writes a failed request to its own console logger as well as into its answer, so
  // both are read here.
  describe("with a provider request that fails with a text that names the key", () => {
    useFastTimers(10);

    let written: () => string;

    beforeEach(() => {
      vi.mocked(logger.error).mockClear();
      const library = vi.spyOn(console, "error").mockImplementation(() => undefined);
      written = () =>
        inspect([vi.mocked(logger.error).mock.calls, library.mock.calls], { depth: null });
    });

    it("answers a fixed 502 and keeps a stored key no header can carry out of the answer and the logs", async () => {
      configIs({ provider: "exa", key: "stored\u0000SECRET", baseUrl: null });
      upstream.use(modelCallGate());

      const reply = await crawl({ url });

      expect(reply.status).toBe(502);
      expect(reply.body).toEqual({ error: "Upstream request failed" });
      expect(logger.error).toHaveBeenCalledWith(
        "web-search crawl: the provider request failed: upstream fetch failed: TypeError",
      );
      expect(written()).not.toContain("SECRET");
    });

    it("answers a fixed 502 to an answer that is not JSON and keeps its text out of the service's log", async () => {
      configIs({ provider: "exa", key: "exa-key", baseUrl: null });
      upstream.use(
        modelCallGate(),
        http.post("https://api.exa.ai/contents", () => new HttpResponse("SECRET")),
      );

      const reply = await crawl({ url });

      expect(reply.status).toBe(502);
      expect(reply.body).toEqual({ error: "Upstream request failed" });
      expect(logger.error).toHaveBeenCalledWith(
        "web-search crawl: the provider request failed: the answer cannot be read",
      );
    });
  });

  // An answer whose headers arrive and whose body does not. msw does not end a body when the
  // request is aborted, so the body follows the signal here.
  function gatewayStalls(): AbortSignal[] {
    const signals: AbortSignal[] = [];
    upstream.use(
      modelCallGate(),
      http.post(GATEWAY, ({ request: asked }) => {
        signals.push(asked.signal);
        return new HttpResponse(
          new ReadableStream<Uint8Array>({
            start(controller) {
              asked.signal.addEventListener("abort", () => controller.error(asked.signal.reason));
            },
          }),
          { headers: { "Content-Type": "application/json" } },
        );
      }),
    );
    return signals;
  }

  describe("with a provider that stalls after its headers", () => {
    useFastTimers();

    it("answers 502", async () => {
      vi.mocked(logger.error).mockClear();
      vi.spyOn(console, "error").mockImplementation(() => undefined);
      configIs(onlyoffice);
      const signals = gatewayStalls();

      const reply = await crawl({ url });

      expect(reply.status).toBe(502);
      expect(reply.body).toEqual({ error: "Upstream request failed" });
      expect(signals.map((signal) => signal.aborted)).toEqual([true, true]);
      expect(logger.error).toHaveBeenCalledWith(
        expect.stringMatching(/^web-search crawl: .* failed: upstream timeout$/),
      );
    });
  });

  describe("with a provider whose answer is larger than the limit", () => {
    // Slow enough for the answer to be read before the engine's timeout of a request.
    useFastTimers(10);

    it("answers 502 to an answer over 10 MiB instead of reading it whole, and asks the provider once", async () => {
      vi.mocked(logger.error).mockClear();
      vi.spyOn(console, "error").mockImplementation(() => undefined);
      configIs(onlyoffice);
      const megabyte = new Uint8Array(1024 * 1024).fill(0x78);
      upstream.use(
        modelCallGate(),
        http.post(GATEWAY, () => {
          // Without a declared length: the size shows only by reading.
          const chunks = Array.from({ length: 11 }, () => megabyte);
          return new HttpResponse(
            new ReadableStream<Uint8Array>({
              pull(controller) {
                const chunk = chunks.shift();
                if (chunk) {
                  controller.enqueue(chunk);
                } else {
                  controller.close();
                }
              },
            }),
            { headers: { "Content-Type": "application/json" } },
          );
        }),
      );

      const reply = await crawl({ url });

      expect(reply.status).toBe(502);
      expect(reply.body).toEqual({ error: "Upstream request failed" });
      expect(logger.error).toHaveBeenCalledWith(
        "web-search crawl: the provider request failed: the answer is over 10485760 bytes",
      );
      // The engine sends a request that threw once more; the provider charges each.
      expect(paths().filter((p) => p === "POST /api/2.0/ai/gateway/contents")).toHaveLength(1);
    });
  });

  it("ends the provider request when the caller goes away, and makes no other", async () => {
    vi.mocked(logger.error).mockClear();
    vi.spyOn(console, "error").mockImplementation(() => undefined);
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
    const server = await listen(app);
    try {
      configIs(onlyoffice);
      const signals = gatewayStalls();
      const exchange = send(server.port, {
        path: PATH,
        headers: { ...PORTAL_HEADERS, "Content-Type": "application/json" },
        body: JSON.stringify({ url }),
      });
      await until(() => signals.length === 1);

      exchange.abort();
      await until(() => signals[0]?.aborted === true);
      // Past the pause after which the engine tries a failed request again.
      for (let i = 0; i < 30; i += 1) {
        await vi.advanceTimersByTimeAsync(100);
        await ioTurn();
      }

      expect(signals).toHaveLength(1);
      expect(logger.error).not.toHaveBeenCalled();
    } finally {
      vi.useRealTimers();
      await server.close();
    }
  });

  it.each(["get", "put", "delete"] as const)("answers 404 to %s", async (method) => {
    const reply = await request(app)[method](PATH).set(PORTAL_HEADERS);

    expect(reply.status).toBe(404);
    expect(paths()).toEqual([]);
  });
});

describe("the web-search routes the library declares and this service does not serve", () => {
  it.each(["/api/2.0/ai/web-search/crawl", "/api/2.0/ai/web-search/search", `/api/2.0/ai${PATH}`])(
    "answers 404 to POST %s",
    async (path) => {
      const reply = await request(app).post(path).set(PORTAL_HEADERS).send({ url, query: "q" });

      expect(reply.status).toBe(404);
      expect(reply.body).toEqual({ error: "Not Found" });
      expect(paths()).toEqual([]);
    },
  );
});
