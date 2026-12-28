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

import { afterAll, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import {
  docspaceError,
  http,
  HttpResponse,
  modelCallGate,
  useUpstream,
} from "../../__tests__/helpers/upstream.js";
import { responseViolations } from "../../__tests__/helpers/schema.js";
import { listen, send, until, ioTurn } from "../../__tests__/helpers/rawHttp.js";
import type { RawReply, RawRequest } from "../../__tests__/helpers/rawHttp.js";
import {
  CALLER,
  CHAT,
  completion,
  EDITS,
  envelope,
  GATEWAY,
  IMAGES,
  imageResult,
  MB,
  profileDto,
  PROFILE_ID,
  PROVIDER,
  useFile,
  useFolder,
  useProfile as profileStub,
  useProvider as providerStub,
} from "../../__tests__/fixtures/providers.js";

// The OpenAI-compatible passthrough through the whole application: the body parser left out
// for `/openai/*`, the gate, the request context, the real profile read and Files API lookup.
// The AI service, the Files API and the provider are stubbed with msw; the client is a raw
// socket (openaiPassthrough.harness.ts), so the unparsed body reaches the handler as sent.

const upstream = useUpstream();
const useProfile = (dto?: unknown): void => profileStub(upstream, dto);
const useProvider = (url: string, answer: () => Response | Promise<Response>) =>
  providerStub(upstream, url, answer);
const { default: logger } = await import("../../log.js");
const { createApp } = await import("../../createApp.js");
const { aiServiceBaseUrl } = await import("../../storage/httpClient.js");

let server: Awaited<ReturnType<typeof listen>>;
beforeAll(async () => {
  server = await listen(createApp());
});
afterAll(async () => {
  await server.close();
  vi.unstubAllEnvs();
});
beforeEach(() => {
  // The caller's credentials may make a model call; the tests of a refusal answer it otherwise.
  upstream.use(modelCallGate());
  vi.mocked(logger.info).mockClear();
  vi.mocked(logger.warn).mockClear();
  vi.mocked(logger.error).mockClear();
});

function post(path: string, body: RawRequest["body"], headers: Record<string, string> = CALLER) {
  return send(server.port, { path, headers, body }).done;
}

function json(reply: RawReply): unknown {
  return JSON.parse(reply.body);
}

describe("chat/completions to a third-party provider", () => {
  it("relays the answer with its status and content type, and sends the profile key as a Bearer token", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));
    const body = '{"model":"gpt-4o","messages":[{"role":"user","content":"Hi"}]}';

    const reply = await post(CHAT, body);

    expect(reply.status).toBe(200);
    expect(reply.headers["content-type"]).toBe("application/json");
    expect(reply.headers["cache-control"]).toBe("no-cache, no-transform");
    expect(reply.headers["x-accel-buffering"]).toBe("no");
    expect(reply.body).toBe(JSON.stringify(completion));
    expect(responseViolations("aiOpenaiChatCompletions", 200, json(reply))).toEqual([]);
    expect(calls).toEqual([
      {
        path: "/v1/chat/completions",
        headers: { authorization: "Bearer sk-profile-secret", "content-type": "application/json" },
        body,
        signal: expect.any(AbortSignal),
      },
    ]);
    expect(upstream.seen.map((r) => `${r.method} ${r.path}`)).toEqual([
      "POST /internal/ai/modelCalls",
      `GET /internal/ai/profiles/${PROFILE_ID}`,
      "POST /v1/chat/completions",
    ]);
  });

  it("forwards none of the caller's own headers to a third-party provider", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, "{}", {
      ...CALLER,
      Cookie: "asc_auth_key=caller-cookie",
      Accept: "application/json",
      "X-Session-Id": "caller-session",
    });

    expect(calls[0]?.headers).toEqual({
      authorization: "Bearer sk-profile-secret",
      "content-type": "application/json",
    });
  });

  it("sends no Authorization when the profile carries no key", async () => {
    useProfile(profileDto({ key: null }));
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, "{}");

    expect(calls[0]?.headers).toEqual({ "content-type": "application/json" });
  });

  it("drops a trailing slash of the base URL", async () => {
    useProfile(profileDto({ baseUrl: `${PROVIDER}/` }));
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, "{}");

    expect(calls[0]?.path).toBe("/v1/chat/completions");
  });

  it("consumes entityId, entityKind and sessionId, relays the rest of the query and sends the session as x-session-id", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(
      `${CHAT}?api-version=2024-10-21&entityId=17&entityKind=file&sessionId=thread-9&user=u%201`,
      "{}",
    );

    expect(calls[0]?.path).toBe("/v1/chat/completions?api-version=2024-10-21&user=u+1");
    expect(calls[0]?.headers).toEqual({
      authorization: "Bearer sk-profile-secret",
      "content-type": "application/json",
      "x-session-id": "thread-9",
    });
    // The Files API is asked only for the ONLYOFFICE provider.
    expect(upstream.seen.some((r) => r.path.startsWith("/api/2.0/files/"))).toBe(false);
  });

  it("fills in the profile's model when the body names none (Bug 84416)", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, '{ "messages": [ {"role":"user","content":"Hi"} ] }');

    expect(calls[0]?.body).toBe('{"model":"gpt-4o","messages":[{"role":"user","content":"Hi"}]}');
  });

  it.each([
    ["a model of its own", '{ "model": "o3",  "messages": [] }'],
    ["a null model", '{ "model": null, "messages": [] }'],
    ["a JSON array", '[ {"messages": []} ]'],
    ["JSON null", "null"],
    ["a JSON string", '"text"'],
    ["broken JSON", '{"messages": ['],
    ["an empty body", ""],
  ])("forwards a body with %s byte for byte", async (_what, body) => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    const reply = await post(CHAT, body);

    expect(reply.status).toBe(200);
    expect(calls[0]?.body).toBe(body);
  });

  it("leaves the model out when the profile's model is empty", async () => {
    useProfile(profileDto({ modelId: "" }));
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, '{"messages":[]}');

    expect(calls[0]?.body).toBe('{"messages":[]}');
  });

  it("does not parse a JSON body over 2 MB, so no model is filled in", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));
    const body = `{"messages":[{"role":"user","content":"${"x".repeat(2 * MB)}"}]}`;

    await post(CHAT, body);

    expect(calls[0]?.body).toBe(body);
  });

  it("parses a JSON body of exactly 2 MB", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));
    const frame = '{"messages":[{"role":"user","content":""}]}';
    const body = `{"messages":[{"role":"user","content":"${"x".repeat(2 * MB - frame.length)}"}]}`;

    await post(CHAT, body);

    expect(calls[0]?.body.startsWith('{"model":"gpt-4o","messages"')).toBe(true);
  });

  it("forwards a body of another content type untouched, under that content type", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, '{"messages":[]}', { ...CALLER, "Content-Type": "text/plain" });

    expect(calls[0]?.body).toBe('{"messages":[]}');
    expect(calls[0]?.headers["content-type"]).toBe("text/plain");
  });

  it("sends application/json to the provider when the request has no content type", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, '{"messages":[]}', { Authorization: "Bearer caller-token" });

    // Not parsed: without a JSON content type the body is not shaped either.
    expect(calls[0]?.body).toBe('{"messages":[]}');
    expect(calls[0]?.headers["content-type"]).toBe("application/json");
  });

  it("relays a provider 4xx with its status, content type and body", async () => {
    useProfile();
    const providerError = {
      error: {
        message: "Rate limit reached",
        type: "requests",
        code: "rate_limit_exceeded",
        param: null,
      },
    };
    useProvider(`${PROVIDER}/chat/completions`, () =>
      HttpResponse.json(providerError, { status: 429 }),
    );

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(429);
    expect(reply.headers["content-type"]).toBe("application/json");
    expect(json(reply)).toEqual(providerError);
    expect(responseViolations("aiOpenaiChatCompletions", 429, json(reply))).toEqual([]);
  });

  it("relays a provider 400 in the published error shape", async () => {
    useProfile();
    const providerError = {
      error: {
        message: "Invalid model",
        type: "invalid_request_error",
        code: null,
        param: "model",
      },
    };
    useProvider(`${PROVIDER}/chat/completions`, () =>
      HttpResponse.json(providerError, { status: 400 }),
    );

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(400);
    expect(json(reply)).toEqual(providerError);
    expect(responseViolations("aiOpenaiChatCompletions", 400, json(reply))).toEqual([]);
  });

  it("relays a provider 4xx without a content type with none", async () => {
    useProfile();
    useProvider(
      `${PROVIDER}/chat/completions`,
      () => new HttpResponse(new TextEncoder().encode("denied"), { status: 403 }),
    );

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(403);
    expect(reply.headers["content-type"]).toBeUndefined();
    expect(reply.body).toBe("denied");
  });

  it("ends an answer without a body", async () => {
    useProfile();
    useProvider(`${PROVIDER}/chat/completions`, () => new HttpResponse(null, { status: 204 }));

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(204);
    expect(reply.body).toBe("");
  });

  it("answers a provider 5xx with a fixed 502 and keeps the provider's body out of the answer and the log", async () => {
    useProfile();
    useProvider(
      `${PROVIDER}/chat/completions`,
      () => new HttpResponse("at Gateway.Proxy() in /src/internal.cs", { status: 503 }),
    );

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(502);
    expect(json(reply)).toEqual(envelope("Upstream request failed", "server_error"));
    expect(reply.body).not.toContain("internal.cs");
    expect(responseViolations("aiOpenaiChatCompletions", 502, json(reply))).toEqual([]);
    expect(logger.error).toHaveBeenCalledWith(
      "openai passthrough chat/completions: upstream answered 503 text/plain;charset=UTF-8, 38 characters of body",
    );
    expect(vi.mocked(logger.error).mock.calls.flat().join("\n")).not.toContain("internal.cs");
  });

  it("answers 502 when the provider cannot be reached, and keeps the URL out of the answer", async () => {
    useProfile();
    useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.error());

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(502);
    expect(json(reply)).toEqual(envelope("Upstream request failed", "server_error"));
    expect(reply.body).not.toContain("provider.test");
    expect(vi.mocked(logger.error).mock.calls[0]?.[0]).toMatch(
      /^openai passthrough: upstream fetch failed: /,
    );
  });
});

describe("the profile", () => {
  it("answers 404 in the OpenAI envelope when the AI service does not know the profile", async () => {
    upstream.use(
      http.get(`${aiServiceBaseUrl}/internal/ai/profiles/:id`, () => docspaceError(404)),
    );

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(404);
    expect(json(reply)).toEqual(envelope("Profile not found", "invalid_request_error"));
    expect(responseViolations("aiOpenaiChatCompletions", 404, json(reply))).toEqual([]);
    expect(upstream.seen).toHaveLength(2);
  });

  it("answers 404 for a profile with an empty base URL", async () => {
    useProfile(profileDto({ baseUrl: "" }));

    const reply = await post(IMAGES, '{"prompt":"a cat"}');

    expect(reply.status).toBe(404);
    expect(json(reply)).toEqual(envelope("Profile not found", "invalid_request_error"));
    expect(responseViolations("aiOpenaiImagesGenerations", 404, json(reply))).toEqual([]);
  });

  it.each([
    ["chat/completions", CHAT, "aiOpenaiChatCompletions"],
    ["images/generations", IMAGES, "aiOpenaiImagesGenerations"],
    ["images/edits", EDITS, "aiOpenaiImagesEdits"],
  ])(
    "answers a 403 of the AI service for the profile on %s in the OpenAI envelope, with no call to the provider",
    async (_route, path, operationId) => {
      upstream.use(
        http.get(`${aiServiceBaseUrl}/internal/ai/profiles/:id`, () =>
          docspaceError(403, "secret detail"),
        ),
      );

      const reply = await post(path, '{"prompt":"a cat"}');

      expect(reply.status).toBe(403);
      expect(json(reply)).toEqual(envelope("Forbidden", "invalid_request_error"));
      expect(responseViolations(operationId, 403, json(reply))).toEqual([]);
      expect(reply.body).not.toContain("secret");
      expect(upstream.seen).toHaveLength(2);
      expect(logger.error).not.toHaveBeenCalled();
    },
  );

  it("names a refusal of the AI service that carries no reason phrase generically", async () => {
    upstream.use(
      http.get(
        `${aiServiceBaseUrl}/internal/ai/profiles/:id`,
        () => new HttpResponse(null, { status: 499 }),
      ),
    );

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(499);
    expect(json(reply)).toEqual(envelope("Upstream error", "invalid_request_error"));
  });

  it("answers a 500 of the AI service with 500 in the OpenAI envelope, and logs it", async () => {
    upstream.use(
      http.get(`${aiServiceBaseUrl}/internal/ai/profiles/:id`, () =>
        docspaceError(500, "secret detail"),
      ),
    );

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(500);
    expect(json(reply)).toEqual(envelope("Internal Server Error", "server_error"));
    expect(responseViolations("aiOpenaiChatCompletions", 500, json(reply))).toEqual([]);
    expect(reply.body).not.toContain("secret");
    expect(reply.body).not.toContain(aiServiceBaseUrl);
    expect(vi.mocked(logger.error).mock.calls[0]?.[0]).toMatch(
      /^openai passthrough chat\/completions failed: /,
    );
  });

  // products/ASC.AI/Server/Models/ResponseDto/ProfileDto.cs: each required field of the DTO
  // missing, null and of the wrong type.
  it.each(
    ["id", "name", "providerType", "baseUrl", "modelId", "createdAt"].flatMap((field) => [
      [field, "missing", undefined],
      [field, "null", null],
      [field, "of the wrong type", field === "createdAt" ? "1767225600000" : 42],
    ]),
  )("answers 502 when the profile's %s is %s", async (field, _what, value) => {
    const dto = profileDto();
    if (value === undefined) {
      delete dto[field as string];
    } else {
      dto[field as string] = value;
    }
    useProfile(dto);

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(502);
    expect(json(reply)).toEqual(envelope("Bad Gateway", "server_error"));
    expect(responseViolations("aiOpenaiChatCompletions", 502, json(reply))).toEqual([]);
  });

  it.each([
    ["missing", undefined],
    ["null", null],
    ["of the wrong type", 42],
    ["empty", ""],
  ])("sends no Authorization when the profile's key is %s", async (_what, value) => {
    const dto = profileDto();
    if (value === undefined) {
      delete dto["key"];
    } else {
      dto["key"] = value;
    }
    useProfile(dto);
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, "{}");

    expect(calls[0]?.headers).toEqual({ "content-type": "application/json" });
  });

  it("answers 502 for a profile whose answer is not an object", async () => {
    useProfile("a string");

    const reply = await post(CHAT, "{}");

    expect(reply.status).toBe(502);
  });
});

describe("the body limits", () => {
  it("answers 413 on a declared length over 100 MB without reading the body or calling the provider", async () => {
    useProfile();

    const reply = await send(server.port, {
      path: CHAT,
      headers: { ...CALLER, "Content-Length": String(100 * MB + 1) },
    }).done;

    expect(reply.status).toBe(413);
    expect(json(reply)).toEqual(envelope("Request body too large", "invalid_request_error"));
    expect(responseViolations("aiOpenaiChatCompletions", 413, json(reply))).toEqual([]);
    expect(upstream.seen).toHaveLength(2);
  });

  it("answers 413 on a declared length over 28 MB for the ONLYOFFICE provider (Bug 84415)", async () => {
    useProfile(profileDto({ providerType: "onlyoffice" }));

    const reply = await send(server.port, {
      path: IMAGES,
      headers: { ...CALLER, "Content-Length": String(28 * MB + 1) },
    }).done;

    expect(reply.status).toBe(413);
    expect(json(reply)).toEqual(envelope("Request body too large", "invalid_request_error"));
    expect(responseViolations("aiOpenaiImagesGenerations", 413, json(reply))).toEqual([]);
  });

  it("answers 413 on a chunked body that grows over 28 MB for the ONLYOFFICE provider", async () => {
    useProfile(profileDto({ providerType: "onlyoffice" }));

    const reply = await send(server.port, {
      path: CHAT,
      headers: CALLER,
      body: Buffer.alloc(28 * MB + 1, 0x20),
      chunked: true,
    }).done;

    expect(reply.status).toBe(413);
    expect(json(reply)).toEqual(envelope("Request body too large", "invalid_request_error"));
    expect(upstream.seen).toHaveLength(2);
  });

  it("answers nothing and logs a warning when the client goes away during the upload", async () => {
    useProfile();
    const exchange = send(server.port, {
      path: CHAT,
      headers: { ...CALLER, "Content-Length": "1000" },
    });
    await until(() => upstream.seen.length === 2);
    exchange.abort();

    await until(() => vi.mocked(logger.warn).mock.calls.length > 0);

    expect(vi.mocked(logger.warn).mock.calls[0]?.[0]).toMatch(
      /^openai passthrough: reading request body failed: /,
    );
    expect(upstream.seen).toHaveLength(2);
  });
});

describe("the ONLYOFFICE provider", () => {
  const onlyoffice = () => useProfile(profileDto({ providerType: "onlyoffice", key: null }));

  it("sends the round to the AI service's gateway with the caller's forwarded headers and the source as metadata", async () => {
    onlyoffice();
    useFolder(upstream, "17", "Contracts");
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    const reply = await post(
      `${CHAT}?entityId=17&sessionId=thread-9`,
      '{"model":"x","messages":[]}',
      {
        ...CALLER,
        Cookie: "asc_auth_key=caller-cookie",
        "X-Session-Id": "caller-session",
      },
    );

    expect(reply.status).toBe(200);
    expect(calls).toEqual([
      {
        path: "/api/2.0/ai/gateway/chat/completions",
        headers: {
          authorization: "Bearer caller-token",
          cookie: "asc_auth_key=caller-cookie",
          "content-type": "application/json",
          "x-session-id": "thread-9",
        },
        body: '{"metadata":{"source_id":"17","source_type":"Room","source_title":"Contracts"},"model":"x","messages":[]}',
        signal: expect.any(AbortSignal),
      },
    ]);
    expect(upstream.seen.map((r) => `${r.method} ${r.path}`)).toEqual([
      "POST /internal/ai/modelCalls",
      `GET /internal/ai/profiles/${PROFILE_ID}`,
      "GET /api/2.0/files/folder/17",
      "POST /api/2.0/ai/gateway/chat/completions",
    ]);
  });

  it("sends a profile that runs on the portal's own key through the BYOK route of the gateway", async () => {
    useProfile(profileDto({ providerType: "onlyoffice", key: null, byokProvider: "openai" }));
    const calls = useProvider(`${GATEWAY}/byok/${PROFILE_ID}/chat/completions`, () =>
      HttpResponse.json(completion),
    );

    const reply = await post(CHAT, '{"model":"x"}');

    expect(reply.status).toBe(200);
    expect(calls[0]?.path).toBe(`/api/2.0/ai/gateway/byok/${PROFILE_ID}/chat/completions`);
  });

  it("keeps the caller's Authorization over the profile key", async () => {
    useProfile(profileDto({ providerType: "onlyoffice", key: "sk-profile-secret" }));
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, '{"model":"x"}');

    expect(calls[0]?.headers["authorization"]).toBe("Bearer caller-token");
  });

  it("sends the profile key when the caller authenticated by cookie alone", async () => {
    useProfile(profileDto({ providerType: "onlyoffice", key: "sk-profile-secret" }));
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, '{"model":"x"}', {
      "Content-Type": "application/json",
      Cookie: "asc_auth_key=caller-cookie",
    });

    expect(calls[0]?.headers).toEqual({
      authorization: "Bearer sk-profile-secret",
      cookie: "asc_auth_key=caller-cookie",
      "content-type": "application/json",
    });
  });

  it("resolves a file entry through the file route when entityKind is file", async () => {
    onlyoffice();
    useFile(upstream, "17", "Offer.docx");
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(`${CHAT}?entityId=17&entityKind=file`, '{"model":"x"}');

    expect(calls[0]?.body).toBe(
      '{"metadata":{"source_id":"17","source_type":"File","source_title":"Offer.docx"},"model":"x"}',
    );
  });

  it("sends no metadata when the Files API fails, and logs the failure", async () => {
    onlyoffice();
    upstream.use(http.get(`*/api/2.0/files/folder/17`, () => docspaceError(500)));
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    const reply = await post(`${CHAT}?entityId=17`, '{"model":"x"}');

    expect(reply.status).toBe(200);
    expect(calls[0]?.body).toBe('{"model":"x"}');
    expect(vi.mocked(logger.warn).mock.calls[0]?.[0]).toMatch(
      /^source entity fetch failed \(folder 17\): /,
    );
  });

  it("re-serializes a parsed chat body without metadata when no entry is named", async () => {
    onlyoffice();
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, '{ "model": "x",  "messages": [] }');

    expect(calls[0]?.body).toBe('{"model":"x","messages":[]}');
  });

  it("puts the metadata into an empty object without a separator", async () => {
    useProfile(profileDto({ providerType: "onlyoffice", key: null, modelId: "" }));
    useFolder(upstream, "17", "Contracts");
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(`${CHAT}?entityId=17`, "{}");

    expect(calls[0]?.body).toBe(
      '{"metadata":{"source_id":"17","source_type":"Room","source_title":"Contracts"}}',
    );
  });

  it("marks the system prompt and the last message for prompt caching on a streaming round", async () => {
    onlyoffice();
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));
    const body = {
      model: "x",
      stream: true,
      messages: [
        { role: "system", content: "Be brief" },
        { role: "user", content: "Hi" },
        { role: "assistant", content: "Hello" },
        { role: "user", content: "Again" },
      ],
    };

    await post(CHAT, JSON.stringify(body));

    const ephemeral = { type: "ephemeral" };
    expect(JSON.parse(calls[0]?.body ?? "")).toEqual({
      model: "x",
      stream: true,
      messages: [
        { role: "system", content: [{ type: "text", text: "Be brief", cache_control: ephemeral }] },
        { role: "user", content: "Hi" },
        { role: "assistant", content: "Hello" },
        { role: "user", content: [{ type: "text", text: "Again", cache_control: ephemeral }] },
      ],
    });
  });

  it.each([
    ["a round that is not streamed", { model: "x", messages: [{ role: "user", content: "Hi" }] }],
    ["a round whose messages are not a list", { model: "x", stream: true, messages: "Hi" }],
    [
      "a round that carries breakpoints of its own",
      {
        model: "x",
        stream: true,
        messages: [
          { role: "system", content: "Be brief" },
          { role: "user", content: [{ type: "text", text: "Hi", cache_control: null }] },
        ],
      },
    ],
  ])("adds no breakpoints to %s", async (_what, body) => {
    onlyoffice();
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(CHAT, JSON.stringify(body));

    expect(calls[0]?.body).toBe(JSON.stringify(body));
  });

  it.each([
    ["broken JSON", '{"model": "x",'],
    ["a JSON array", '[{"model":"x"}]'],
  ])("forwards %s untouched", async (_what, body) => {
    onlyoffice();
    useFolder(upstream, "17", "Contracts");
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(`${CHAT}?entityId=17`, body);

    expect(calls[0]?.body).toBe(body);
  });

  it("forwards a body of another content type untouched and does not resolve metadata into it", async () => {
    onlyoffice();
    useFolder(upstream, "17", "Contracts");
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(`${CHAT}?entityId=17`, '{"model":"x"}', { ...CALLER, "Content-Type": "text/plain" });

    expect(calls[0]?.body).toBe('{"model":"x"}');
  });

  it("splices the metadata into a body over 2 MB without parsing it, and logs that the breakpoints were skipped", async () => {
    onlyoffice();
    useFolder(upstream, "17", "Contracts");
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));
    const rest = `"stream":true,"messages":[{"role":"user","content":"${"x".repeat(2 * MB)}"}]}`;
    const body = `  {${rest}`;

    await post(`${CHAT}?entityId=17`, body);

    expect(calls[0]?.body).toBe(
      `  {"metadata":{"source_id":"17","source_type":"Room","source_title":"Contracts"},${rest}`,
    );
    expect(logger.info).toHaveBeenCalledWith(
      `openai passthrough chat/completions: body ${body.length}B over ${2 * MB}B — prompt-cache breakpoints skipped, metadata still sent`,
    );
  });

  // A chat body over the 2 MB parse limit is not parsed, so only such a body reaches the splice
  // without being a JSON object. (An image body of that size is refused with 413.)
  it.each([
    ["a JSON array", (big: string) => `[{"prompt":"${big}"}]`],
    ["text before the object", (big: string) => `x{"prompt":"${big}"}`],
    ["no object at all", (big: string) => `"${big}"`],
  ])("splices no metadata into a chat body over 2 MB that is %s", async (_what, make) => {
    const body = make("x".repeat(2 * MB));
    onlyoffice();
    useFolder(upstream, "17", "Contracts");
    const calls = useProvider(`${GATEWAY}/chat/completions`, () => HttpResponse.json(completion));

    await post(`${CHAT}?entityId=17`, body);

    expect(calls[0]?.body).toBe(body);
  });

  it("splices the metadata into an image body as sent, with no prompt-cache work", async () => {
    onlyoffice();
    useFolder(upstream, "17", "Contracts");
    const calls = useProvider(`${GATEWAY}/images/generations`, () =>
      HttpResponse.json(imageResult),
    );

    const reply = await post(`${IMAGES}?entityId=17`, '\n {  "prompt": "a cat", "stream": true }');

    expect(reply.status).toBe(200);
    expect(calls[0]?.body).toBe(
      '\n {"metadata":{"source_id":"17","source_type":"Room","source_title":"Contracts"},  "prompt": "a cat", "stream": true }',
    );
  });
});

describe("images/generations", () => {
  it("relays the provider's answer and leaves the body as sent", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/generations`, () =>
      HttpResponse.json(imageResult),
    );
    const body = '{ "prompt": "a cat", "n": 1, "size": "1024x1024" }';

    const reply = await post(IMAGES, body);

    expect(reply.status).toBe(200);
    expect(reply.headers["content-type"]).toBe("application/json");
    expect(json(reply)).toEqual(imageResult);
    expect(responseViolations("aiOpenaiImagesGenerations", 200, json(reply))).toEqual([]);
    expect(calls[0]?.body).toBe(body);
    expect(calls[0]?.path).toBe("/v1/images/generations");
  });

  it.each([
    ["no prompt", {}, "prompt is required and must be a non-empty string"],
    ["a null prompt", { prompt: null }, "prompt is required and must be a non-empty string"],
    [
      "a prompt that is a number",
      { prompt: 5 },
      "prompt is required and must be a non-empty string",
    ],
    ["an empty prompt", { prompt: "" }, "prompt is required and must be a non-empty string"],
    ["a blank prompt", { prompt: "   " }, "prompt is required and must be a non-empty string"],
    ["n of 0", { prompt: "p", n: 0 }, "n must be a positive integer"],
    ["a negative n", { prompt: "p", n: -1 }, "n must be a positive integer"],
    ["a fractional n", { prompt: "p", n: 1.5 }, "n must be a positive integer"],
    ["n as a string", { prompt: "p", n: "2" }, "n must be a positive integer"],
    ["a model that is a number", { prompt: "p", model: 1 }, "model must be a string"],
    ["a size that is an object", { prompt: "p", size: {} }, "size must be a string"],
    ["a quality that is a boolean", { prompt: "p", quality: true }, "quality must be a string"],
    ["a style that is an array", { prompt: "p", style: ["vivid"] }, "style must be a string"],
    [
      "a response_format that is a number",
      { prompt: "p", response_format: 1 },
      "response_format must be a string",
    ],
  ])(
    "answers 400 for a body with %s and does not call the provider (Bug 84414)",
    async (_what, body, message) => {
      useProfile();

      const reply = await post(IMAGES, JSON.stringify(body));

      expect(reply.status).toBe(400);
      expect(json(reply)).toEqual(envelope(message, "invalid_request_error"));
      expect(responseViolations("aiOpenaiImagesGenerations", 400, json(reply))).toEqual([]);
      expect(upstream.seen).toHaveLength(2);
    },
  );

  it.each([
    [
      "null optional fields",
      {
        prompt: "p",
        n: null,
        model: null,
        size: null,
        quality: null,
        style: null,
        response_format: null,
      },
    ],
    [
      "n of 3 and every string field",
      {
        prompt: "p",
        n: 3,
        model: "m",
        size: "s",
        quality: "q",
        style: "v",
        response_format: "url",
      },
    ],
    ["fields the route does not check", { prompt: "p", user: 7, background: false }],
  ])("forwards a body with %s", async (_what, body) => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/generations`, () =>
      HttpResponse.json(imageResult),
    );

    const reply = await post(IMAGES, JSON.stringify(body));

    expect(reply.status).toBe(200);
    expect(calls[0]?.body).toBe(JSON.stringify(body));
  });

  it.each([
    ["JSON null", "null"],
    ["a JSON array", "[]"],
    ["a JSON string", '"a cat"'],
    ["broken JSON", '{"prompt":'],
    ["empty", ""],
  ])(
    "answers 400 for a JSON body that is %s, and never calls the provider",
    async (_what, body) => {
      useProfile();
      const calls = useProvider(`${PROVIDER}/images/generations`, () =>
        HttpResponse.json(imageResult),
      );

      const reply = await post(IMAGES, body);

      expect(reply.status).toBe(400);
      expect(json(reply)).toEqual(
        envelope("The request body must be a JSON object", "invalid_request_error"),
      );
      expect(responseViolations("aiOpenaiImagesGenerations", 400, json(reply))).toEqual([]);
      expect(calls).toEqual([]);
    },
  );

  // The checks of the documented fields run on a parsed body only: padded over the parse limit,
  // `n: -1` used to reach the provider unchecked.
  it("answers 413 for a JSON body one byte over 2 MiB, and never calls the provider", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/generations`, () =>
      HttpResponse.json(imageResult),
    );
    const head = '{"prompt":"x","n":-1,"pad":"';
    const body = `${head}${"p".repeat(2 * 1024 * 1024 + 1 - head.length - 2)}"}`;
    expect(Buffer.byteLength(body)).toBe(2 * 1024 * 1024 + 1);

    const reply = await post(IMAGES, body);

    expect(reply.status).toBe(413);
    expect(json(reply)).toEqual(envelope("Request body too large", "invalid_request_error"));
    expect(responseViolations("aiOpenaiImagesGenerations", 413, json(reply))).toEqual([]);
    expect(calls).toEqual([]);
  });

  it("checks the fields of a JSON body of exactly 2 MiB", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/generations`, () =>
      HttpResponse.json(imageResult),
    );
    const head = '{"prompt":"x","n":-1,"pad":"';
    const body = `${head}${"p".repeat(2 * 1024 * 1024 - head.length - 2)}"}`;

    const reply = await post(IMAGES, body);

    expect(reply.status).toBe(400);
    expect(json(reply)).toEqual(envelope("n must be a positive integer", "invalid_request_error"));
    expect(calls).toEqual([]);
  });

  // The route takes JSON only: a body labelled otherwise is checked all the same, or an empty
  // or garbage one reached the provider and came back as a 502 (Bug 84414).
  it.each([
    ["text/plain", "{}", "prompt is required and must be a non-empty string"],
    ["text/plain", "", "The request body must be a JSON object"],
    ["application/x-www-form-urlencoded", "prompt=a", "The request body must be a JSON object"],
  ])(
    "checks a %s body %j as JSON and never calls the provider",
    async (contentType, body, message) => {
      useProfile();
      const calls = useProvider(`${PROVIDER}/images/generations`, () =>
        HttpResponse.json(imageResult),
      );

      const reply = await post(IMAGES, body, { ...CALLER, "Content-Type": contentType });

      expect(reply.status).toBe(400);
      expect(json(reply)).toEqual(envelope(message, "invalid_request_error"));
      expect(calls).toEqual([]);
    },
  );

  it("forwards a valid body sent with another content type as it came", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/generations`, () =>
      HttpResponse.json(imageResult),
    );

    const reply = await post(IMAGES, '{"prompt":"p"}', { ...CALLER, "Content-Type": "text/plain" });

    expect(reply.status).toBe(200);
    expect(calls[0]?.body).toBe('{"prompt":"p"}');
  });

  it("answers a provider 5xx that comes before the padding window with a fixed 502", async () => {
    useProfile();
    useProvider(`${PROVIDER}/images/generations`, () => new HttpResponse("boom", { status: 500 }));

    const reply = await post(IMAGES, '{"prompt":"p"}');

    expect(reply.status).toBe(502);
    expect(json(reply)).toEqual(envelope("Upstream request failed", "server_error"));
    expect(responseViolations("aiOpenaiImagesGenerations", 502, json(reply))).toEqual([]);
  });

  it("relays a provider 4xx that comes before the padding window with its status", async () => {
    useProfile();
    const providerError = {
      error: { message: "Bad size", type: "invalid_request_error", code: null, param: "size" },
    };
    useProvider(`${PROVIDER}/images/generations`, () =>
      HttpResponse.json(providerError, { status: 400 }),
    );

    const reply = await post(IMAGES, '{"prompt":"p"}');

    expect(reply.status).toBe(400);
    expect(json(reply)).toEqual(providerError);
    expect(responseViolations("aiOpenaiImagesGenerations", 400, json(reply))).toEqual([]);
  });
});

// `POST internal/ai/modelCalls` (SettingsController): the write the route makes first, so that
// the AI service checks the caller's scope for it. A profile of a third-party provider is
// otherwise only read there, and the provider is called with the key the portal keeps.
describe("the scope check of a model call", () => {
  it.each([
    ["chat/completions", CHAT, "aiOpenaiChatCompletions"],
    ["images/generations", IMAGES, "aiOpenaiImagesGenerations"],
    ["images/edits", EDITS, "aiOpenaiImagesEdits"],
  ])(
    "answers 403 on %s when the AI service refuses the model call, and reads no profile and calls no provider",
    async (_route, path, operationId) => {
      upstream.use(modelCallGate(403));
      useProfile();
      const calls = useProvider(`${PROVIDER}/${_route}`, () => HttpResponse.json(completion));

      const reply = await post(path, '{"prompt":"a cat","messages":[]}');

      expect(reply.status).toBe(403);
      expect(json(reply)).toEqual(envelope("Forbidden", "invalid_request_error"));
      expect(responseViolations(operationId, 403, json(reply))).toEqual([]);
      expect(calls).toEqual([]);
      expect(upstream.seen.map((r) => `${r.method} ${r.path}`)).toEqual([
        "POST /internal/ai/modelCalls",
      ]);
      expect(logger.error).not.toHaveBeenCalled();
    },
  );

  it("refuses a profile of the ONLYOFFICE provider the same way, before the gateway is asked", async () => {
    upstream.use(modelCallGate(403));
    useProfile(profileDto({ providerType: "onlyoffice" }));

    const reply = await post(CHAT, '{"messages":[]}');

    expect(reply.status).toBe(403);
    expect(upstream.seen.map((r) => `${r.method} ${r.path}`)).toEqual([
      "POST /internal/ai/modelCalls",
    ]);
  });

  it("answers 500 and calls no provider when the check itself fails", async () => {
    upstream.use(modelCallGate(500));
    useProfile();
    const calls = useProvider(`${PROVIDER}/chat/completions`, () => HttpResponse.json(completion));

    const reply = await post(CHAT, '{"messages":[]}');

    expect(reply.status).toBe(500);
    expect(json(reply)).toEqual(envelope("Internal Server Error", "server_error"));
    expect(responseViolations("aiOpenaiChatCompletions", 500, json(reply))).toEqual([]);
    expect(calls).toEqual([]);
    expect(upstream.seen).toHaveLength(1);
  });
});

describe("images/edits", () => {
  const route = EDITS;
  const contentType = "multipart/form-data; boundary=test-boundary";

  it("decodes and forwards the original multipart bytes with server credentials", async () => {
    useProfile();
    const contentType = 'multipart/form-data; boundary="test-json:boundary"';
    let captured: Uint8Array | undefined;
    let headers: Headers | undefined;
    upstream.use(
      http.post(`${PROVIDER}/images/edits`, async ({ request }) => {
        captured = new Uint8Array(await request.arrayBuffer());
        headers = request.headers;
        return HttpResponse.json(imageResult);
      }),
    );
    const bytes = Buffer.from([0, 255, 128, 13, 10, 45, 45, 1]);
    const reply = await post(
      route,
      JSON.stringify({
        model: "gpt-image-1",
        stream: false,
        contentType,
        multipartBase64: bytes.toString("base64"),
      }),
    );

    expect(reply.status).toBe(200);
    expect(captured).toEqual(new Uint8Array(bytes));
    expect(headers?.get("content-type")).toBe(contentType);
    expect(headers?.get("authorization")).toBe("Bearer sk-profile-secret");
  });

  it("accepts a large image without overflowing the base64 validator", async () => {
    useProfile();
    let size = 0;
    upstream.use(
      http.post(`${PROVIDER}/images/edits`, async ({ request }) => {
        size = (await request.arrayBuffer()).byteLength;
        return HttpResponse.json(imageResult);
      }),
    );
    const bytes = Buffer.alloc(12 * MB, 0xff);
    const reply = await post(
      route,
      JSON.stringify({
        model: "gpt-image-1",
        contentType,
        multipartBase64: bytes.toString("base64"),
      }),
    );
    expect(reply.status).toBe(200);
    expect(size).toBe(bytes.length);
  }, 20_000);

  it.each([
    null,
    [],
    "text",
    42,
    {},
    { contentType },
    { multipartBase64: null, contentType },
    { multipartBase64: 42, contentType },
    { multipartBase64: "AAA", contentType },
    { multipartBase64: "AA==" },
    { multipartBase64: "AA==", contentType: null },
    { multipartBase64: "AA==", contentType: 42 },
    { multipartBase64: "AA==", contentType: "multipart/form-data" },
    { multipartBase64: "AA==", contentType, stream: null },
    { multipartBase64: "", contentType },
    { multipartBase64: "%%%%", contentType },
    { multipartBase64: "AAA%", contentType },
    { multipartBase64: "AA=A", contentType },
    { multipartBase64: "A===", contentType },
    { multipartBase64: "AA==", contentType: "application/json" },
    { multipartBase64: "AA==", contentType, stream: "true" },
  ])("rejects the malformed bridge envelope %j before contacting the provider", async (body) => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));
    const reply = await post(route, JSON.stringify(body));
    expect(reply.status).toBe(400);
    expect(calls).toHaveLength(0);
    expect(responseViolations("aiOpenaiImagesEdits", 400, json(reply))).toEqual([]);
  });

  it("forwards the multipart request to the ONLYOFFICE gateway", async () => {
    useProfile(profileDto({ providerType: "onlyoffice" }));
    const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));
    const body = "--test-boundary--\r\n";

    const reply = await post(
      route,
      JSON.stringify({ contentType, multipartBase64: Buffer.from(body).toString("base64") }),
    );

    expect(reply.status).toBe(200);
    expect(calls[0]).toMatchObject({ headers: { "content-type": contentType }, body });
  });

  describe("the source of the edit", () => {
    const form =
      '--test-boundary\r\nContent-Disposition: form-data; name="model"\r\n\r\ngpt-image-1\r\n';
    const field = (name: string, value: string) =>
      `--test-boundary\r\nContent-Disposition: form-data; name="${name}"\r\n\r\n${value}\r\n`;
    const source = '{"source_id":"17","source_type":"File","source_title":"Offer.docx"}';
    const bridge = (body: string) =>
      JSON.stringify({ contentType, multipartBase64: Buffer.from(body).toString("base64") });

    it("adds it to the form the ONLYOFFICE gateway gets, files untouched", async () => {
      useProfile(profileDto({ providerType: "onlyoffice" }));
      useFile(upstream, "17", "Offer.docx");
      const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));

      const reply = await post(
        `${route}?entityId=17&entityKind=file`,
        bridge(`${form}--test-boundary--\r\n`),
      );

      expect(reply.status).toBe(200);
      expect(calls[0]?.body).toBe(`${form}${field("metadata", source)}--test-boundary--\r\n`);
    });

    it("adds it to a raw multipart request too", async () => {
      useProfile(profileDto({ providerType: "onlyoffice" }));
      useFile(upstream, "17", "Offer.docx");
      const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));

      const reply = await post(
        `${route}?entityId=17&entityKind=file`,
        `${form}--test-boundary--\r\n`,
        {
          ...CALLER,
          "Content-Type": contentType,
        },
      );

      expect(reply.status).toBe(200);
      expect(calls[0]?.body).toBe(`${form}${field("metadata", source)}--test-boundary--\r\n`);
    });

    it("finds the boundary when it is quoted", async () => {
      useProfile(profileDto({ providerType: "onlyoffice" }));
      useFile(upstream, "17", "Offer.docx");
      const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));

      await post(`${route}?entityId=17&entityKind=file`, `${form}--test-boundary--\r\n`, {
        ...CALLER,
        "Content-Type": 'multipart/form-data; boundary="test-boundary"',
      });

      expect(calls[0]?.body).toContain('name="metadata"');
    });

    it.each([
      ["names no entry", "", form],
      [
        "already has a metadata field",
        "?entityId=17&entityKind=file",
        form + field("metadata", "{}"),
      ],
    ])("leaves the form alone when it %s", async (_what, query, body) => {
      useProfile(profileDto({ providerType: "onlyoffice" }));
      useFile(upstream, "17", "Offer.docx");
      const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));

      await post(`${route}${query}`, bridge(`${body}--test-boundary--\r\n`));

      expect(calls[0]?.body).toBe(`${body}--test-boundary--\r\n`);
    });

    it.each([
      ["a file called metadata", '; filename="metadata"', "x"],
      ["a file name that quotes the field", '; filename="a\\"; name=\\"metadata\\""', "x"],
      ["a value that quotes the field", "", 'Content-Disposition: form-data; name="metadata"'],
    ])("adds it to a form with %s", async (_what, parameters, value) => {
      useProfile(profileDto({ providerType: "onlyoffice" }));
      useFile(upstream, "17", "Offer.docx");
      const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));
      const body = `--test-boundary\r\nContent-Disposition: form-data; name="image"${parameters}\r\n\r\n${value}\r\n`;

      await post(`${route}?entityId=17&entityKind=file`, bridge(`${body}--test-boundary--\r\n`));

      expect(calls[0]?.body).toBe(`${body}${field("metadata", source)}--test-boundary--\r\n`);
    });

    it.each([
      ["without quotes", "form-data; name=metadata"],
      ["after the file name", 'form-data; filename="a.json"; NAME="metadata"'],
    ])("leaves alone a form that names the field %s, after a preamble", async (_what, value) => {
      useProfile(profileDto({ providerType: "onlyoffice" }));
      useFile(upstream, "17", "Offer.docx");
      const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));
      const body = `preamble\r\n--test-boundary\r\ncontent-disposition: ${value}\r\n\r\n{}\r\n--test-boundary--\r\n`;

      await post(`${route}?entityId=17&entityKind=file`, bridge(body));

      expect(calls[0]?.body).toBe(body);
    });

    it.each([
      [8192, false],
      [8193, true],
    ])(
      "with a metadata part whose headers take %i bytes, adds one more: %s",
      async (size, added) => {
        useProfile(profileDto({ providerType: "onlyoffice" }));
        useFile(upstream, "17", "Offer.docx");
        const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));
        const headers = '\r\nContent-Disposition: form-data; name="metadata"; x=';
        const body = `--test-boundary${headers.padEnd(size - 4, "a")}\r\n\r\n{}\r\n`;

        await post(`${route}?entityId=17&entityKind=file`, bridge(`${body}--test-boundary--\r\n`));

        expect(calls[0]?.body).toBe(
          `${body}${added ? field("metadata", source) : ""}--test-boundary--\r\n`,
        );
      },
    );

    it("does not call the provider for a client that left while the entry was read", async () => {
      useProfile(profileDto({ providerType: "onlyoffice" }));
      let release = () => {};
      const read = new Promise<void>((resolve) => (release = resolve));
      let asked = false;
      upstream.use(
        http.get(`*/api/2.0/files/file/17`, async () => {
          asked = true;
          await read;
          return docspaceError(403);
        }),
      );
      const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));
      const exchange = send(server.port, {
        path: `${route}?entityId=17&entityKind=file`,
        headers: CALLER,
        body: bridge(`${form}--test-boundary--\r\n`),
      });
      await until(() => asked);

      exchange.abort();
      await until(() => server.connections() === 0);
      release();
      await until(() => vi.mocked(logger.warn).mock.calls.length > 0);
      for (let i = 0; i < 30; i += 1) {
        await ioTurn();
      }

      expect(calls).toEqual([]);
    });

    it("sends nothing of it to a third-party provider", async () => {
      useProfile();
      const calls = useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));

      await post(`${route}?entityId=17&entityKind=file`, bridge(`${form}--test-boundary--\r\n`));

      expect(calls[0]?.body).toBe(`${form}--test-boundary--\r\n`);
    });
  });

  it("rejects a decoded body that exceeds the ONLYOFFICE multipart limit", async () => {
    useProfile(profileDto({ providerType: "onlyoffice" }));
    const reply = await post(
      route,
      JSON.stringify({
        contentType,
        multipartBase64: Buffer.alloc(28 * MB + 1).toString("base64"),
      }),
    );
    expect(reply.status).toBe(413);
    expect(upstream.seen).toHaveLength(2);
  }, 20_000);

  it("accepts a decoded body of exactly the ONLYOFFICE multipart limit", async () => {
    useProfile(profileDto({ providerType: "onlyoffice" }));
    let size = 0;
    upstream.use(
      http.post(`${GATEWAY}/images/edits`, async ({ request }) => {
        size = (await request.arrayBuffer()).byteLength;
        return HttpResponse.json(imageResult);
      }),
    );

    const reply = await post(
      route,
      JSON.stringify({ contentType, multipartBase64: Buffer.alloc(28 * MB).toString("base64") }),
    );

    expect(reply.status).toBe(200);
    expect(size).toBe(28 * MB);
  }, 20_000);

  // PHP's `json_encode` writes `/` as `\\/`.
  it("reads an envelope whose slashes are escaped, whatever the order of its fields", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));
    const body = JSON.stringify({
      multipartBase64: Buffer.from("???>>>").toString("base64"),
      note: 'a "multipartBase64": "x"',
      contentType,
    }).replaceAll("/", "\\/");

    const reply = await post(route, body);

    expect(reply.status).toBe(200);
    expect(calls[0]?.body).toBe("???>>>");
  });

  it("reads the URL-safe alphabet of base64 as well", async () => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));

    const reply = await post(route, JSON.stringify({ contentType, multipartBase64: "Pz8_Pj4-" }));

    expect(reply.status).toBe(200);
    expect(calls[0]?.body).toBe("???>>>");
  });

  // Every part costs the scan of the form, which holds the process.
  it.each([
    [100, 200],
    [101, 400],
  ])("answers a form of %i parts with %i, in both forms of the body", async (parts, status) => {
    const form = `${'--test-boundary\r\nContent-Disposition: form-data; name="a"\r\n\r\n1\r\n'.repeat(parts)}--test-boundary--\r\n`;
    const envelope = JSON.stringify({
      contentType,
      multipartBase64: Buffer.from(form).toString("base64"),
    });
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));

    const raw = await post(route, form, { ...CALLER, "Content-Type": contentType });
    const wrapped = await post(route, envelope);

    expect([raw.status, wrapped.status]).toEqual([status, status]);
    expect(calls).toHaveLength(status === 200 ? 2 : 0);
    expect(responseViolations("aiOpenaiImagesEdits", status, json(raw))).toEqual([]);
  });

  it.each([
    ["is empty", "", contentType, 400],
    ["has no boundary", "form", "multipart/form-data", 400],
    [
      "has a boundary of 70 characters",
      "form",
      `multipart/form-data; boundary=${"b".repeat(70)}`,
      200,
    ],
    [
      "has a boundary of 71 characters",
      "form",
      `multipart/form-data; boundary=${"b".repeat(71)}`,
      400,
    ],
  ])("answers a raw form that %s", async (_what, body, type, status) => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));

    const reply = await post(route, body, { ...CALLER, "Content-Type": type });

    expect(reply.status).toBe(status);
    expect(calls).toHaveLength(status === 200 ? 1 : 0);
  });

  it("applies the raw multipart limit before reading the body", async () => {
    useProfile(profileDto({ providerType: "onlyoffice" }));
    const reply = await post(route, undefined, {
      ...CALLER,
      "Content-Type": contentType,
      "Content-Length": String(28 * MB + 1),
    });
    expect(reply.status).toBe(413);
    expect(upstream.seen).toHaveLength(2);
  });

  it("passes raw multipart requests through without changing their bytes", async () => {
    useProfile();
    let captured: Uint8Array | undefined;
    upstream.use(
      http.post(`${PROVIDER}/images/edits`, async ({ request }) => {
        captured = new Uint8Array(await request.arrayBuffer());
        return HttpResponse.json(imageResult);
      }),
    );
    const bytes = Buffer.from([0, 255, 128, 13, 10]);
    const reply = await post(route, bytes, {
      ...CALLER,
      "Content-Type": "multipart/form-data; boundary=test-json",
    });
    expect(reply.status).toBe(200);
    expect(captured).toEqual(new Uint8Array(bytes));
  });

  it.each([
    ["broken JSON", '{"multipartBase64":', CALLER],
    ["an empty JSON body", "", CALLER],
    ["another content type", "a cat", { ...CALLER, "Content-Type": "text/plain" }],
    ["no content type", "a cat", { Authorization: "Bearer caller-token" }],
  ])("answers 400 to %s, with no call to the provider", async (_what, body, headers) => {
    useProfile();
    const calls = useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));

    const reply = await post(route, body, headers as Record<string, string>);

    expect(reply.status).toBe(400);
    expect(json(reply)).toMatchObject({ error: { type: "invalid_request_error" } });
    expect(responseViolations("aiOpenaiImagesEdits", 400, json(reply))).toEqual([]);
    expect(calls).toEqual([]);
  });

  const edit = JSON.stringify({ contentType, multipartBase64: "AA==" });

  it("relays the answer of the provider in the published shape", async () => {
    useProfile();
    useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));

    const reply = await post(route, edit);

    expect(reply.status).toBe(200);
    expect(json(reply)).toEqual(imageResult);
    expect(responseViolations("aiOpenaiImagesEdits", 200, json(reply))).toEqual([]);
  });

  it.each([400, 429])("relays a provider %i with its status and body", async (status) => {
    useProfile();
    const providerError = {
      error: { message: "Refused", type: "invalid_request_error", code: null, param: "image" },
    };
    useProvider(`${PROVIDER}/images/edits`, () => HttpResponse.json(providerError, { status }));

    const reply = await post(route, edit);

    expect(reply.status).toBe(status);
    expect(json(reply)).toEqual(providerError);
    expect(responseViolations("aiOpenaiImagesEdits", status, json(reply))).toEqual([]);
  });

  it.each([
    ["answers a 5xx", () => new HttpResponse("at Gateway.Stack()", { status: 500 })],
    ["cannot be reached", () => HttpResponse.error()],
  ])("answers a fixed 502 when the provider %s", async (_what, answer) => {
    useProfile();
    useProvider(`${PROVIDER}/images/edits`, answer);

    const reply = await post(route, edit);

    expect(reply.status).toBe(502);
    expect(json(reply)).toEqual(envelope("Upstream request failed", "server_error"));
    expect(reply.body).not.toContain("Gateway.Stack");
    expect(responseViolations("aiOpenaiImagesEdits", 502, json(reply))).toEqual([]);
  });

  // The limit is on the multipart bytes; the envelope may add its base64 and 4 KiB on top.
  const bridgeLimit = (limit: number) => Math.ceil(limit / 3) * 4 + 4096;

  it.each([
    ["raw multipart", contentType, "openai", 100 * MB],
    ["raw multipart", contentType, "onlyoffice", 28 * MB],
    ["a bridge envelope", "application/json", "openai", bridgeLimit(100 * MB)],
    ["a bridge envelope", "application/json", "onlyoffice", bridgeLimit(28 * MB)],
  ])(
    "answers 413 to %s (%s) for the %s provider from a declared length of %i bytes and one",
    async (_what, type, providerType, limit) => {
      useProfile(profileDto({ providerType }));
      const headers = { ...CALLER, "Content-Type": type };

      const over = await post(route, undefined, {
        ...headers,
        "Content-Length": String(limit + 1),
      });

      expect(over.status).toBe(413);
      expect(json(over)).toEqual(envelope("Request body too large", "invalid_request_error"));
      expect(responseViolations("aiOpenaiImagesEdits", 413, json(over))).toEqual([]);

      // At the limit the handler goes on to read the body: nothing is answered until the client leaves.
      const atLimit = send(server.port, {
        path: route,
        headers: { ...headers, "Content-Length": String(limit) },
      });
      await until(() => upstream.seen.length === 4);
      atLimit.abort();
      await until(() => vi.mocked(logger.warn).mock.calls.length > 0);
      expect(vi.mocked(logger.warn).mock.calls[0]?.[0]).toMatch(
        /^openai passthrough: reading request body failed: /,
      );
    },
  );

  it("answers 413 to a chunked multipart body that grows over 28 MB for the ONLYOFFICE provider", async () => {
    useProfile(profileDto({ providerType: "onlyoffice" }));

    const reply = await send(server.port, {
      path: route,
      headers: { ...CALLER, "Content-Type": contentType },
      body: Buffer.alloc(28 * MB + 1, 0x20),
      chunked: true,
    }).done;

    expect(reply.status).toBe(413);
    expect(upstream.seen).toHaveLength(2);
  });

  it.each([
    ["has no closing delimiter", "--test-boundary\r\n"],
    ["ends its last part without a line break", "--test-boundary\r\n\r\nx--test-boundary--\r\n"],
  ])("forwards a form that %s as it came", async (_what, body) => {
    useProfile(profileDto({ providerType: "onlyoffice" }));
    useFile(upstream, "17", "Offer.docx");
    const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));

    await post(`${route}?entityId=17&entityKind=file`, body, {
      ...CALLER,
      "Content-Type": contentType,
    });

    expect(calls[0]?.body).toBe(body);
  });

  it("forwards the form without a source when the caller cannot read the entry", async () => {
    useProfile(profileDto({ providerType: "onlyoffice" }));
    upstream.use(http.get(`*/api/2.0/files/file/17`, () => docspaceError(403)));
    const calls = useProvider(`${GATEWAY}/images/edits`, () => HttpResponse.json(imageResult));
    const body = "--test-boundary\r\n\r\nx\r\n--test-boundary--\r\n";

    const reply = await post(`${route}?entityId=17&entityKind=file`, body, {
      ...CALLER,
      "Content-Type": contentType,
    });

    expect(reply.status).toBe(200);
    expect(calls[0]?.body).toBe(body);
  });
});
