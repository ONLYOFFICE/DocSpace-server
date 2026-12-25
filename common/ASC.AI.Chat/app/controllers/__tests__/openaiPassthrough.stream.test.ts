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

import type { Response as ServerReply } from "express";
import express from "express";
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import {
  delay,
  http,
  HttpResponse,
  modelCallGate,
  useUpstream,
} from "../../__tests__/helpers/upstream.js";
import { responseViolations } from "../../__tests__/helpers/schema.js";
import { ioTurn, listen, send, until } from "../../__tests__/helpers/rawHttp.js";
import type { Exchange } from "../../__tests__/helpers/rawHttp.js";
import {
  CALLER,
  CHAT,
  completion,
  EDITS,
  IMAGES,
  imageResult,
  PROVIDER,
  profileDto,
  useProfile,
  useProvider,
} from "../../__tests__/fixtures/providers.js";

// The OpenAI passthrough over time: the SSE relay and its keep-alive, the grace window before
// the provider's headers (10 s for SSE, 20 s for the padded JSON of images/generations), what
// is written after the 200 is committed, and a client that goes away. The clock is fake and
// driven by the test; socket I/O runs on the real event loop (`until`, `ioTurn`).

const upstream = useUpstream();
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
  upstream.use(modelCallGate());
  vi.useFakeTimers({
    toFake: ["setTimeout", "clearTimeout", "setInterval", "clearInterval", "Date"],
  });
  vi.mocked(logger.info).mockClear();
  vi.mocked(logger.warn).mockClear();
  vi.mocked(logger.error).mockClear();
});
afterEach(() => {
  vi.useRealTimers();
});

const SSE_PING = ": ping\n\n";
const encoder = new TextEncoder();

/** A body the test writes chunk by chunk. */
function controlledStream(): {
  stream: ReadableStream<Uint8Array>;
  push: (text: string) => void;
  close: () => void;
  fail: (err: Error) => void;
} {
  let controller: ReadableStreamDefaultController<Uint8Array> | undefined;
  const stream = new ReadableStream<Uint8Array>({
    start(c) {
      controller = c;
    },
  });
  return {
    stream,
    push: (text) => controller?.enqueue(encoder.encode(text)),
    close: () => controller?.close(),
    fail: (err) => controller?.error(err),
  };
}

/** An answer the test releases when it wants the provider to speak. */
function heldAnswer(): { answer: () => Promise<Response>; release: (res: Response) => void } {
  let release: (res: Response) => void = () => undefined;
  const pending = new Promise<Response>((resolve) => {
    release = resolve;
  });
  return { answer: () => pending, release };
}

const sse = (stream: ReadableStream<Uint8Array>, status = 200) =>
  new HttpResponse(stream, { status, headers: { "Content-Type": "text/event-stream" } });

function start(path: string, body: string, headers: Record<string, string> = CALLER): Exchange {
  return send(server.port, { path, headers, body });
}

/** Lets the real event loop deliver whatever the server has written. */
async function settle(): Promise<void> {
  for (let i = 0; i < 30; i += 1) {
    await ioTurn();
  }
}

const bodyOf = (exchange: Exchange) => exchange.current()?.body;

const streamBody = '{"model":"gpt-4o","stream":true,"messages":[{"role":"user","content":"Hi"}]}';

describe("the SSE relay", () => {
  it("relays the provider's events byte for byte as they arrive", async () => {
    useProfile(upstream);
    const provider = controlledStream();
    useProvider(upstream, `${PROVIDER}/chat/completions`, () => sse(provider.stream));
    const exchange = start(CHAT, streamBody);

    await until(() => upstream.seen.length === 3);
    provider.push('data: {"a":1}\n\n');
    await until(() => bodyOf(exchange) === 'data: {"a":1}\n\n');
    provider.push('data: {"b"');
    provider.push(":2}\n\ndata: [DONE]\n\n");
    provider.close();
    const reply = await exchange.done;

    expect(reply.status).toBe(200);
    expect(reply.headers["content-type"]).toBe("text/event-stream");
    expect(reply.headers["cache-control"]).toBe("no-cache, no-transform");
    expect(reply.headers["x-accel-buffering"]).toBe("no");
    expect(reply.body).toBe('data: {"a":1}\n\ndata: {"b":2}\n\ndata: [DONE]\n\n');
  });

  it("writes a ping after 10 s of silence at a frame boundary, and none inside a half-written line", async () => {
    useProfile(upstream);
    const provider = controlledStream();
    useProvider(upstream, `${PROVIDER}/chat/completions`, () => sse(provider.stream));
    const exchange = start(CHAT, streamBody);
    await until(() => upstream.seen.length === 3);

    provider.push("data: 1\n\n");
    await until(() => bodyOf(exchange) === "data: 1\n\n");
    await vi.advanceTimersByTimeAsync(7_500);
    await settle();
    expect(bodyOf(exchange)).toBe("data: 1\n\n");
    await vi.advanceTimersByTimeAsync(2_500);
    await until(() => bodyOf(exchange) === `data: 1\n\n${SSE_PING}`);

    provider.push('data: {"x"');
    await until(() => bodyOf(exchange) === `data: 1\n\n${SSE_PING}data: {"x"`);
    await vi.advanceTimersByTimeAsync(30_000);
    await settle();
    expect(bodyOf(exchange)).toBe(`data: 1\n\n${SSE_PING}data: {"x"`);

    provider.push(":1}\n\n");
    provider.close();
    const reply = await exchange.done;

    expect(reply.body).toBe(`data: 1\n\n${SSE_PING}data: {"x":1}\n\n`);
  });

  it("ends an event-stream answer that has no body", async () => {
    useProfile(upstream);
    useProvider(
      upstream,
      `${PROVIDER}/chat/completions`,
      () =>
        new HttpResponse(null, { status: 200, headers: { "Content-Type": "text/event-stream" } }),
    );

    const reply = await start(CHAT, streamBody).done;

    expect(reply.status).toBe(200);
    expect(reply.headers["content-type"]).toBe("text/event-stream");
    expect(reply.body).toBe("");
  });

  it("ends the reply and logs a warning when the provider's stream breaks", async () => {
    useProfile(upstream);
    const provider = controlledStream();
    useProvider(upstream, `${PROVIDER}/chat/completions`, () => sse(provider.stream));
    const exchange = start(CHAT, streamBody);
    await until(() => upstream.seen.length === 3);

    provider.push("data: 1\n\n");
    await until(() => bodyOf(exchange) === "data: 1\n\n");
    provider.fail(new Error("connection reset"));
    const reply = await exchange.done;

    expect(reply.body).toBe("data: 1\n\n");
    expect(logger.warn).toHaveBeenCalledWith(
      "openai passthrough: stream ended early: Error: connection reset",
    );
  });
});

describe("a client that reads slowly", () => {
  // The answer of the server refuses more bytes until the test lets it drain, as that of a full
  // socket does.
  let reply: ServerReply | undefined;
  let full = false;
  let slow: Awaited<ReturnType<typeof listen>>;
  beforeAll(async () => {
    const app = express();
    app.use((_req, res, next) => {
      const write = res.write.bind(res) as (chunk: unknown) => boolean;
      res.write = ((chunk: unknown) => write(chunk) && !full) as typeof res.write;
      reply = res;
      next();
    });
    app.use(createApp());
    slow = await listen(app);
  });
  afterAll(() => slow.close());

  it.each([
    ["chat", "chat/completions", CHAT, streamBody, CALLER],
    [
      "an edit",
      "images/edits",
      EDITS,
      "form",
      {
        ...CALLER,
        "Content-Type": "multipart/form-data; boundary=test",
        Accept: "text/event-stream",
      },
    ],
  ])(
    "gets no ping inside an event whose end still waits: %s",
    async (_what, sub, path, body, headers) => {
      useProfile(upstream);
      const provider = controlledStream();
      useProvider(upstream, `${PROVIDER}/${sub}`, () => sse(provider.stream));
      const exchange = send(slow.port, { path, headers, body });
      await until(() => upstream.seen.length === 3);

      full = true;
      provider.push('data: {"b64_json":"AAAA');
      await until(() => bodyOf(exchange) === 'data: {"b64_json":"AAAA');
      provider.push('BBBB"}\n\n');
      await settle();
      await vi.advanceTimersByTimeAsync(30_000);
      await settle();
      expect(bodyOf(exchange)).toBe('data: {"b64_json":"AAAA');

      full = false;
      reply?.emit("drain");
      const event = 'data: {"b64_json":"AAAABBBB"}\n\n';
      await until(() => bodyOf(exchange) === event);
      await vi.advanceTimersByTimeAsync(10_000);
      await until(() => bodyOf(exchange) === event + SSE_PING);
      provider.close();
      await exchange.done;
    },
  );
});

describe("image edit streaming", () => {
  it("keeps a non-streaming edit alive with JSON whitespace", async () => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/edits`, held.answer);
    const exchange = start(
      EDITS,
      JSON.stringify({
        model: "dall-e-2",
        stream: false,
        contentType: "multipart/form-data; boundary=test",
        multipartBase64: Buffer.from('test "stream":true bytes').toString("base64"),
      }),
    );
    await until(() => calls.length === 1);
    await vi.advanceTimersByTimeAsync(20_000);
    await until(() => bodyOf(exchange) === " ");
    expect(exchange.current()?.headers["content-type"]).toContain("application/json");
    held.release(HttpResponse.json({ data: [{ b64_json: "image" }] }));
    const reply = await exchange.done;
    expect(JSON.parse(reply.body)).toEqual({ data: [{ b64_json: "image" }] });
  });

  it("returns a JSON error if an event stream arrives after JSON padding", async () => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/edits`, held.answer);
    const exchange = start(
      EDITS,
      JSON.stringify({
        stream: false,
        contentType: "multipart/form-data; boundary=test",
        multipartBase64: Buffer.from("test bytes").toString("base64"),
      }),
    );
    await until(() => calls.length === 1);
    await vi.advanceTimersByTimeAsync(20_000);
    await until(() => bodyOf(exchange) === " ");
    const provider = controlledStream();
    held.release(sse(provider.stream));
    const reply = await exchange.done;
    provider.close();
    expect(JSON.parse(reply.body)).toMatchObject({ error: { type: "server_error" } });
  });

  it("keeps the bridge request alive as an SSE stream before upstream headers", async () => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/edits`, held.answer);
    const exchange = start(
      EDITS,
      JSON.stringify({
        model: "gpt-image-1",
        stream: true,
        contentType: "multipart/form-data; boundary=test",
        multipartBase64: Buffer.from("test bytes").toString("base64"),
      }),
    );
    await until(() => calls.length === 1);
    await vi.advanceTimersByTimeAsync(10_000);
    await until(() => bodyOf(exchange) === SSE_PING);
    expect(exchange.current()?.headers["content-type"]).toContain("text/event-stream");
    const provider = controlledStream();
    held.release(sse(provider.stream));
    provider.push("data: [DONE]\n\n");
    provider.close();
    expect((await exchange.done).body).toBe(SSE_PING + "data: [DONE]\n\n");
  });

  const contentType = "multipart/form-data; boundary=test";
  const RAW = { ...CALLER, "Content-Type": contentType };

  it("writes no ping between the event line of an image event and its data", async () => {
    useProfile(upstream);
    const provider = controlledStream();
    useProvider(upstream, `${PROVIDER}/images/edits`, () => sse(provider.stream));
    const exchange = start(EDITS, "form", { ...RAW, Accept: "text/event-stream" });
    await until(() => upstream.seen.length === 3);

    const line = "event: image_edit.completed\n";
    provider.push(line);
    await until(() => bodyOf(exchange) === line);
    await vi.advanceTimersByTimeAsync(30_000);
    await settle();
    expect(bodyOf(exchange)).toBe(line);

    // The blank line that ends the event comes in a chunk of its own.
    provider.push("data: {}\n");
    provider.push("\n");
    const event = `${line}data: {}\n\n`;
    await until(() => bodyOf(exchange) === event);
    await vi.advanceTimersByTimeAsync(10_000);
    await until(() => bodyOf(exchange) === event + SSE_PING);
    provider.close();
    expect((await exchange.done).body).toBe(event + SSE_PING);
  });

  it.each([
    ["data: 1\r\n", false],
    ["data: 1\r\n\r\n", true],
    ["data: 1\r\r", true],
  ])("after %j a ping is written: %s", async (sent, pinged) => {
    useProfile(upstream);
    const provider = controlledStream();
    useProvider(upstream, `${PROVIDER}/images/edits`, () => sse(provider.stream));
    const exchange = start(EDITS, "form", { ...RAW, Accept: "text/event-stream" });
    await until(() => upstream.seen.length === 3);

    provider.push(sent);
    await until(() => bodyOf(exchange) === sent);
    await vi.advanceTimersByTimeAsync(10_000);
    await settle();

    expect(bodyOf(exchange)).toBe(pinged ? sent + SSE_PING : sent);
    provider.close();
    await exchange.done;
  });

  /** An edit whose provider is silent until the keep-alive has committed the 200. */
  async function editCommitted(stream: boolean) {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/edits`, held.answer);
    const exchange = start(EDITS, JSON.stringify({ stream, contentType, multipartBase64: "AA==" }));
    await until(() => calls.length === 1);
    await vi.advanceTimersByTimeAsync(stream ? 9_999 : 19_999);
    await settle();
    expect(exchange.current()).toBeUndefined();
    await vi.advanceTimersByTimeAsync(1);
    await until(() => bodyOf(exchange) === (stream ? SSE_PING : " "));
    return { exchange, held };
  }

  const refusal = {
    error: { message: "Bad image", type: "invalid_request_error", code: null, param: "image" },
  };
  const failure = (message: string) => ({
    error: { message, type: "server_error", code: null, param: null },
  });

  it.each([
    ["a 4xx", () => HttpResponse.json(refusal, { status: 400 }), refusal],
    [
      "a 5xx",
      () => new HttpResponse("at Gateway.Stack()", { status: 500 }),
      failure("Upstream request failed"),
    ],
    ["no answer", () => HttpResponse.error() as Response, failure("Upstream request failed")],
  ])(
    "reports %s after the JSON padding in the body of the 200",
    async (_what, answer, expected) => {
      const { exchange, held } = await editCommitted(false);

      held.release(answer());
      const reply = await exchange.done;

      expect(reply.status).toBe(200);
      expect(JSON.parse(reply.body)).toEqual(expected);
      expect(reply.body).not.toContain("Gateway.Stack");
    },
  );

  it.each([
    ["a 4xx", () => HttpResponse.json(refusal, { status: 400 }), refusal],
    [
      "a 5xx",
      () => new HttpResponse("at Gateway.Stack()", { status: 500 }),
      failure("Upstream request failed with status 500"),
    ],
    [
      "no answer",
      () => HttpResponse.error() as Response,
      failure("Upstream request failed with status 502"),
    ],
  ])("reports %s after an SSE comment as one event", async (_what, answer, expected) => {
    const { exchange, held } = await editCommitted(true);

    held.release(answer());
    const reply = await exchange.done;

    expect(reply.status).toBe(200);
    expect(reply.body).toBe(`${SSE_PING}data: ${JSON.stringify(expected)}\n\n`);
  });

  it("keeps a raw multipart edit alive when its Accept header asks for a stream", async () => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/edits`, held.answer);
    const exchange = start(EDITS, "form", { ...RAW, Accept: "text/event-stream" });
    await until(() => calls.length === 1);

    await vi.advanceTimersByTimeAsync(10_000);
    await until(() => bodyOf(exchange) === SSE_PING);

    held.release(sse(new Blob(["data: 1\n\n"]).stream()));
    expect((await exchange.done).body).toBe(`${SSE_PING}data: 1\n\n`);
  });

  const part = (name: string, value: string) =>
    `--test\r\nContent-Disposition: form-data; name="${name}"\r\n\r\n${value}\r\n`;

  it("keeps a raw multipart edit alive as a stream when its form asks for one", async () => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/edits`, held.answer);
    const exchange = start(
      EDITS,
      `${part("model", "m")}${part("stream", "true")}--test--\r\n`,
      RAW,
    );
    await until(() => calls.length === 1);

    await vi.advanceTimersByTimeAsync(10_000);
    await until(() => bodyOf(exchange) === SSE_PING);

    held.release(sse(new Blob(["data: 1\n\n"]).stream()));
    expect((await exchange.done).body).toBe(`${SSE_PING}data: 1\n\n`);
  });

  it.each([
    ["has no stream field", part("prompt", 'x\r\nname="stream"\r\n\r\ntrue')],
    ["says false", part("stream", "false")],
    ["is no form", 'form "stream":true'],
  ])("pads a raw multipart edit after 20 s when its form %s", async (_what, form) => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/edits`, held.answer);
    const exchange = start(EDITS, `${form}--test--\r\n`, RAW);
    await until(() => calls.length === 1);

    await vi.advanceTimersByTimeAsync(19_999);
    await settle();
    expect(exchange.current()).toBeUndefined();
    await vi.advanceTimersByTimeAsync(1);
    await until(() => bodyOf(exchange) === " ");

    held.release(HttpResponse.json(imageResult));
    expect((await exchange.done).body).toBe(` ${JSON.stringify(imageResult)}`);
  });

  // The provider sees the form alone, so its field says what the answer will be.
  it.each([
    ["says nothing", {}],
    ["says false", { stream: false }],
  ])(
    "keeps an edit alive as a stream when its form asks for one and its envelope %s",
    async (_what, extra) => {
      useProfile(upstream);
      const held = heldAnswer();
      const calls = useProvider(upstream, `${PROVIDER}/images/edits`, held.answer);
      const form = Buffer.from(`${part("stream", "true")}--test--\r\n`);
      const exchange = start(
        EDITS,
        JSON.stringify({ contentType, multipartBase64: form.toString("base64"), ...extra }),
      );
      await until(() => calls.length === 1);

      await vi.advanceTimersByTimeAsync(10_000);
      await until(() => bodyOf(exchange) === SSE_PING);

      const provider = controlledStream();
      held.release(sse(provider.stream));
      provider.push(picture);
      provider.close();
      expect((await exchange.done).body).toBe(SSE_PING + picture);
    },
  );

  it("relays a picture without a content type after the padding", async () => {
    const { exchange, held } = await editCommitted(false);

    held.release(new HttpResponse(encoder.encode(JSON.stringify(imageResult)), { status: 200 }));

    expect((await exchange.done).body).toBe(` ${JSON.stringify(imageResult)}`);
  });

  it("sends the pictures of a JSON answer to a streamed edit as events", async () => {
    const { exchange, held } = await editCommitted(true);

    held.release(
      HttpResponse.json({
        created: 7,
        size: "1024x1024",
        data: [{ b64_json: "ONE" }, { url: "https://x.example/2.png" }, { b64_json: "TWO" }],
      }),
    );
    const reply = await exchange.done;

    const event = (picture: string) =>
      `event: image_edit.completed\ndata: ${JSON.stringify({
        type: "image_edit.completed",
        b64_json: picture,
        created_at: 7,
        size: "1024x1024",
      })}\n\n`;
    expect(reply.body).toBe(SSE_PING + event("ONE") + event("TWO"));
  });

  const picture =
    'event: image_edit.completed\ndata: {"type":"image_edit.completed","b64_json":"ONE"}\n\n';

  it("sends the picture of a JSON answer as an event before the keep-alive too", async () => {
    useProfile(upstream);
    useProvider(upstream, `${PROVIDER}/images/edits`, () =>
      HttpResponse.json({ data: [{ b64_json: "ONE" }] }),
    );

    const reply = await start(
      EDITS,
      JSON.stringify({ stream: true, contentType, multipartBase64: "AA==" }),
    ).done;

    expect(reply.status).toBe(200);
    expect(reply.headers["content-type"]).toBe("text/event-stream; charset=utf-8");
    expect(reply.body).toBe(picture);
  });

  // The answer names no type, so its text has to tell JSON from an event stream.
  it.each([
    ["JSON", '{"data":[{"b64_json":"ONE"}]}', picture],
    ["an event stream", picture, picture],
    ["an event stream that starts with a comment", `: hi\n\n${picture}`, `: hi\n\n${picture}`],
    ["an error", '{"error":{"message":"no"}}', 'data: {"error":{"message":"no"}}\n\n'],
  ])("reads an answer without a content type by its text: %s", async (_what, text, expected) => {
    const unlabelled = () => new HttpResponse(encoder.encode(text));

    const { exchange, held } = await editCommitted(true);
    held.release(unlabelled());
    expect((await exchange.done).body).toBe(SSE_PING + expected);

    useProfile(upstream);
    useProvider(upstream, `${PROVIDER}/images/edits`, unlabelled);
    const reply = await start(
      EDITS,
      JSON.stringify({ stream: true, contentType, multipartBase64: "AA==" }),
    ).done;
    expect(reply.headers["content-type"]).toBe("text/event-stream; charset=utf-8");
    expect(reply.body).toBe(expected);
  });

  it("relays an answer of an unknown type as it came before the keep-alive", async () => {
    useProfile(upstream);
    useProvider(
      upstream,
      `${PROVIDER}/images/edits`,
      () =>
        new HttpResponse(encoder.encode(picture), {
          headers: { "Content-Type": "application/octet-stream" },
        }),
    );

    const reply = await start(
      EDITS,
      JSON.stringify({ stream: true, contentType, multipartBase64: "AA==" }),
    ).done;

    expect(reply.status).toBe(200);
    expect(reply.body).toBe(picture);
  });

  it.each([
    ["false, whatever its Accept header", part("stream", "false"), "application/json"],
    [
      "true and then false",
      part("stream", "true") + part("stream", "false"),
      "text/event-stream; charset=utf-8",
    ],
  ])("goes by the first stream field of the form: %s", async (_what, form, type) => {
    useProfile(upstream);
    useProvider(upstream, `${PROVIDER}/images/edits`, () => HttpResponse.json(imageResult));

    const reply = await start(EDITS, `${form}--test--\r\n`, {
      ...RAW,
      Accept: "application/json, text/event-stream",
    }).done;

    expect(reply.headers["content-type"]).toBe(type);
  });

  it("keeps the edit alive while a JSON answer is still arriving", async () => {
    useProfile(upstream);
    const provider = controlledStream();
    useProvider(
      upstream,
      `${PROVIDER}/images/edits`,
      () => new HttpResponse(provider.stream, { headers: { "Content-Type": "application/json" } }),
    );
    const exchange = start(
      EDITS,
      JSON.stringify({ stream: true, contentType, multipartBase64: "AA==" }),
    );
    provider.push('{"data":[{"b64_json":');
    await until(() => exchange.current() !== undefined);

    await vi.advanceTimersByTimeAsync(10_000);
    await until(() => bodyOf(exchange) === SSE_PING);
    provider.push('"ONE"}]}');
    provider.close();

    expect((await exchange.done).body).toBe(SSE_PING + picture);
  });

  it("passes on the error a provider reports inside a 200 to a streamed edit", async () => {
    const { exchange, held } = await editCommitted(true);

    held.release(HttpResponse.json(refusal));

    expect((await exchange.done).body).toBe(`${SSE_PING}data: ${JSON.stringify(refusal)}\n\n`);
  });

  it("does not wait longer than 5 s for the body of a 5xx", async () => {
    useProfile(upstream);
    const provider = controlledStream();
    const calls = useProvider(
      upstream,
      `${PROVIDER}/images/edits`,
      () => new HttpResponse(provider.stream, { status: 500 }),
    );
    const exchange = start(EDITS, "form", RAW);
    await until(() => calls.length === 1);
    await settle();
    await vi.advanceTimersByTimeAsync(4_999);
    await settle();
    expect(exchange.current()).toBeUndefined();

    await vi.advanceTimersByTimeAsync(1);

    expect((await exchange.done).status).toBe(502);
  });

  it.each([
    ["is not JSON", () => new HttpResponse("plain", { status: 200 })],
    ["is no object", () => HttpResponse.json([])],
    ["has no data", () => HttpResponse.json({ created: 1 })],
    ["has no picture", () => HttpResponse.json({ data: [null, { b64_json: "" }] })],
    [
      "breaks off",
      () =>
        new HttpResponse(
          new ReadableStream({
            start: (controller) => controller.error(new Error("reset")),
          }),
          { status: 200 },
        ),
    ],
  ])("reports a 200 to a streamed edit that %s as an error event", async (_what, answer) => {
    const { exchange, held } = await editCommitted(true);

    held.release(answer() as Response);

    expect((await exchange.done).body).toBe(
      `${SSE_PING}data: ${JSON.stringify(failure("Upstream request failed with status 502"))}\n\n`,
    );
  });
});

describe("the grace window of a streaming round", () => {
  async function graceCommitted(
    path = CHAT,
    body = streamBody,
    headers: Record<string, string> = CALLER,
  ) {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/chat/completions`, held.answer);
    const exchange = start(path, body, headers);
    await until(() => calls.length === 1);
    await vi.advanceTimersByTimeAsync(10_000);
    await until(() => bodyOf(exchange) === SSE_PING);
    return { exchange, held, calls };
  }

  it("sends nothing for 10 s, then commits a 200 event stream with a ping and keeps pinging", async () => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/chat/completions`, held.answer);
    const exchange = start(CHAT, streamBody);
    await until(() => calls.length === 1);

    await vi.advanceTimersByTimeAsync(9_999);
    await settle();
    expect(exchange.current()).toBeUndefined();

    await vi.advanceTimersByTimeAsync(1);
    await until(() => bodyOf(exchange) === SSE_PING);
    const head = exchange.current();
    expect(head?.status).toBe(200);
    expect(head?.headers["content-type"]).toBe("text/event-stream; charset=utf-8");
    expect(head?.headers["cache-control"]).toBe("no-cache, no-transform");
    expect(head?.headers["x-accel-buffering"]).toBe("no");
    expect(logger.info).toHaveBeenCalledWith(
      "openai passthrough chat/completions: no provider headers after 10000ms — keeping the response alive (sse)",
    );

    await vi.advanceTimersByTimeAsync(10_000);
    await until(() => bodyOf(exchange) === SSE_PING + SSE_PING);

    const provider = controlledStream();
    held.release(sse(provider.stream));
    provider.push("data: [DONE]\n\n");
    provider.close();
    const reply = await exchange.done;

    expect(reply.body).toBe(`${SSE_PING}${SSE_PING}data: [DONE]\n\n`);
  });

  it("keeps a round alive that asks for an event stream by its Accept header alone", async () => {
    const { exchange, held } = await graceCommitted(CHAT, '{"model":"gpt-4o"}', {
      ...CALLER,
      Accept: "text/event-stream",
    });

    held.release(sse(new Blob(["data: 1\n\n"]).stream()));
    const reply = await exchange.done;

    expect(reply.body).toBe(`${SSE_PING}data: 1\n\n`);
  });

  it("re-frames a provider 4xx with an OpenAI envelope as one compacted event", async () => {
    const { exchange, held } = await graceCommitted();
    const providerError = {
      error: { message: "Rate limit", type: "requests", code: "rate_limit_exceeded", param: null },
    };

    held.release(
      new HttpResponse(JSON.stringify(providerError, null, 2), {
        status: 429,
        headers: { "Content-Type": "application/json" },
      }),
    );
    const reply = await exchange.done;

    expect(reply.status).toBe(200);
    expect(reply.body).toBe(`${SSE_PING}data: ${JSON.stringify(providerError)}\n\n`);
    expect(vi.mocked(logger.warn).mock.calls[0]?.[0]).toBe(
      `openai passthrough chat/completions: provider answered 429 application/json, ${JSON.stringify(providerError, null, 2).length} characters, after the keep-alive was committed`,
    );
    // The provider's body goes to the caller, which sent the request, and stays out of the log.
    expect(String(vi.mocked(logger.warn).mock.calls[0]?.[0])).not.toContain("Rate limit");
  });

  it.each([
    [
      "a 5xx with an OpenAI envelope",
      503,
      '{"error":{"message":"at Internal.Stack()"}}',
      "application/json",
    ],
    ["a 4xx that is not JSON", 403, "denied", "text/plain"],
    ["a 4xx whose JSON has no error object", 400, '{"message":"bad"}', "application/json"],
    ["a 200 that is not an event stream", 200, JSON.stringify(completion), "application/json"],
  ])("re-frames %s as the generic error event", async (_what, status, text, contentType) => {
    const { exchange, held } = await graceCommitted();

    held.release(new HttpResponse(text, { status, headers: { "Content-Type": contentType } }));
    const reply = await exchange.done;

    expect(reply.status).toBe(200);
    expect(reply.body).toBe(
      `${SSE_PING}data: ${JSON.stringify({
        error: {
          message: `Upstream request failed with status ${status}`,
          type: "server_error",
          code: null,
          param: null,
        },
      })}\n\n`,
    );
    expect(reply.body).not.toContain("Internal.Stack");
  });

  it("logs a provider answer without a content type as such", async () => {
    const { exchange, held } = await graceCommitted();

    held.release(new HttpResponse(encoder.encode("x"), { status: 500 }));
    await exchange.done;

    expect(vi.mocked(logger.warn).mock.calls[0]?.[0]).toBe(
      "openai passthrough chat/completions: provider answered 500 no content-type, 1 characters, after the keep-alive was committed",
    );
  });

  it("writes the generic 502 event when the provider cannot be reached after the commit", async () => {
    const { exchange, held } = await graceCommitted();

    held.release(HttpResponse.error());
    const reply = await exchange.done;

    expect(reply.body).toBe(
      `${SSE_PING}data: ${JSON.stringify({
        error: {
          message: "Upstream request failed with status 502",
          type: "server_error",
          code: null,
          param: null,
        },
      })}\n\n`,
    );
    expect(vi.mocked(logger.error).mock.calls[0]?.[0]).toMatch(
      /^openai passthrough: upstream fetch failed: /,
    );
  });

  it("aborts the provider call when the client goes away after the commit, and logs no error", async () => {
    const { exchange, calls } = await graceCommitted();

    exchange.abort();
    await until(() => calls[0]?.signal.aborted === true);
    await vi.advanceTimersByTimeAsync(30_000);
    await settle();

    expect(logger.error).not.toHaveBeenCalled();
  });
});

describe("a client that goes away before the provider answers", () => {
  it("aborts the provider call and answers nothing", async () => {
    useProfile(upstream);
    const calls = useProvider(upstream, `${PROVIDER}/chat/completions`, async () => {
      await delay("infinite");
      return HttpResponse.json(completion);
    });
    const exchange = start(CHAT, streamBody);
    await until(() => calls.length === 1);

    exchange.abort();
    await until(() => calls[0]?.signal.aborted === true);
    await vi.advanceTimersByTimeAsync(10_000);
    await settle();

    expect(logger.info).not.toHaveBeenCalledWith(
      expect.stringContaining("keeping the response alive"),
    );
    expect(logger.error).not.toHaveBeenCalled();
  });
});

describe("a round that is not streamed", () => {
  it("is not kept alive: nothing is sent until the provider answers", async () => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/chat/completions`, held.answer);
    const exchange = start(CHAT, '{"model":"gpt-4o","messages":[]}');
    await until(() => calls.length === 1);

    await vi.advanceTimersByTimeAsync(60_000);
    await settle();
    expect(exchange.current()).toBeUndefined();

    held.release(HttpResponse.json(completion));
    const reply = await exchange.done;

    expect(reply.status).toBe(200);
    expect(reply.body).toBe(JSON.stringify(completion));
  });
});

describe("the padded JSON of images/generations", () => {
  async function padCommitted(body = '{"prompt":"a cat"}') {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/generations`, held.answer);
    const exchange = start(IMAGES, body);
    await until(() => calls.length === 1);
    await vi.advanceTimersByTimeAsync(20_000);
    await until(() => bodyOf(exchange) === " ");
    return { exchange, held };
  }

  it("sends nothing for 20 s, then commits a 200 JSON reply padded with spaces until the provider answers", async () => {
    useProfile(upstream);
    const held = heldAnswer();
    const calls = useProvider(upstream, `${PROVIDER}/images/generations`, held.answer);
    const exchange = start(IMAGES, '{"prompt":"a cat"}');
    await until(() => calls.length === 1);

    await vi.advanceTimersByTimeAsync(19_999);
    await settle();
    expect(exchange.current()).toBeUndefined();

    await vi.advanceTimersByTimeAsync(1);
    await until(() => bodyOf(exchange) === " ");
    const head = exchange.current();
    expect(head?.status).toBe(200);
    expect(head?.headers["content-type"]).toBe("application/json; charset=utf-8");
    expect(head?.headers["cache-control"]).toBe("no-cache, no-transform");
    expect(head?.headers["x-accel-buffering"]).toBe("no");
    expect(logger.info).toHaveBeenCalledWith(
      "openai passthrough images/generations: no provider headers after 20000ms — keeping the response alive (json)",
    );

    await vi.advanceTimersByTimeAsync(10_000);
    await until(() => bodyOf(exchange) === "  ");

    held.release(HttpResponse.json(imageResult));
    const reply = await exchange.done;

    expect(reply.body).toBe(`  ${JSON.stringify(imageResult)}`);
    expect(responseViolations("aiOpenaiImagesGenerations", 200, JSON.parse(reply.body))).toEqual(
      [],
    );
    expect(logger.warn).not.toHaveBeenCalled();
  });

  it("pads a body that asks for a stream as well: the route always answers JSON", async () => {
    const { exchange, held } = await padCommitted('{"prompt":"a cat","stream":true}');

    held.release(HttpResponse.json(imageResult));
    const reply = await exchange.done;

    expect(reply.headers["content-type"]).toBe("application/json; charset=utf-8");
    expect(reply.body).toBe(` ${JSON.stringify(imageResult)}`);
  });

  it("writes the generic envelope after the padding when the provider answers 5xx, and logs its status without the body", async () => {
    const { exchange, held } = await padCommitted();

    held.release(new HttpResponse("at Gateway.Stack()", { status: 500 }));
    const reply = await exchange.done;

    expect(reply.status).toBe(200);
    expect(JSON.parse(reply.body)).toEqual({
      error: { message: "Upstream request failed", type: "server_error", code: null, param: null },
    });
    expect(reply.body).not.toContain("Gateway.Stack");
    expect(logger.error).toHaveBeenCalledWith(
      "openai passthrough images/generations: upstream answered 500 text/plain;charset=UTF-8, 18 characters of body",
    );
    expect(vi.mocked(logger.error).mock.calls.flat().join("\n")).not.toContain("Gateway.Stack");
  });

  it("relays a provider 4xx inside the 200 and logs the downgrade", async () => {
    const { exchange, held } = await padCommitted();
    const providerError = {
      error: { message: "Bad size", type: "invalid_request_error", code: null, param: "size" },
    };

    held.release(HttpResponse.json(providerError, { status: 400 }));
    const reply = await exchange.done;

    expect(reply.status).toBe(200);
    expect(reply.body).toBe(` ${JSON.stringify(providerError)}`);
    expect(logger.warn).toHaveBeenCalledWith(
      "openai passthrough images/generations: provider answered 400 application/json after the keep-alive was committed — status downgraded to 200",
    );
  });

  it("logs a provider 4xx without a content type after the padding as such", async () => {
    const { exchange, held } = await padCommitted();

    held.release(new HttpResponse(encoder.encode("denied"), { status: 403 }));
    const reply = await exchange.done;

    expect(reply.body).toBe(" denied");
    expect(logger.warn).toHaveBeenCalledWith(
      "openai passthrough images/generations: provider answered 403 no content-type after the keep-alive was committed — status downgraded to 200",
    );
  });

  it("relays a 200 that is not JSON and logs it", async () => {
    const { exchange, held } = await padCommitted();

    held.release(
      new HttpResponse("plain", { status: 200, headers: { "Content-Type": "text/plain" } }),
    );
    const reply = await exchange.done;

    expect(reply.body).toBe(" plain");
    expect(logger.warn).toHaveBeenCalledWith(
      "openai passthrough images/generations: provider answered 200 text/plain after the keep-alive was committed — status downgraded to 200",
    );
  });

  it("relays an answer without a content type as JSON, without a warning", async () => {
    const { exchange, held } = await padCommitted();

    held.release(new HttpResponse(encoder.encode(JSON.stringify(imageResult)), { status: 200 }));
    const reply = await exchange.done;

    expect(reply.body).toBe(` ${JSON.stringify(imageResult)}`);
    expect(logger.warn).not.toHaveBeenCalled();
  });

  it("never relays the body of a 5xx event stream after the padding", async () => {
    const { exchange, held } = await padCommitted();

    held.release(
      new HttpResponse("data: at Gateway.Stack()\n\n", {
        status: 500,
        headers: { "Content-Type": "text/event-stream" },
      }),
    );
    const reply = await exchange.done;

    expect(JSON.parse(reply.body)).toMatchObject({ error: { type: "server_error" } });
    expect(reply.body).not.toContain("Gateway.Stack");
  });

  it("logs an event stream that meets the padded reply and relays it as it is", async () => {
    const { exchange, held } = await padCommitted();

    held.release(sse(new Blob(["data: 1\n\n"]).stream()));
    const reply = await exchange.done;

    expect(reply.headers["content-type"]).toBe("application/json; charset=utf-8");
    expect(reply.body).toBe(" data: 1\n\n");
    expect(logger.error).toHaveBeenCalledWith(
      "openai passthrough images/generations: padded reply met a text/event-stream body — the round cannot be relayed",
    );
  });

  it("writes the generic envelope after the padding when the provider cannot be reached", async () => {
    const { exchange, held } = await padCommitted();

    held.release(HttpResponse.error());
    const reply = await exchange.done;

    expect(reply.body).toBe(
      ` ${JSON.stringify({
        error: {
          message: "Upstream request failed",
          type: "server_error",
          code: null,
          param: null,
        },
      })}`,
    );
  });

  it("ends an answer without a body after the padding", async () => {
    const { exchange, held } = await padCommitted();

    held.release(new HttpResponse(null, { status: 204 }));
    const reply = await exchange.done;

    expect(reply.status).toBe(200);
    expect(reply.body).toBe(" ");
  });
});

describe("a profile read that never answers", () => {
  it("answers 500 once the upstream timeout of 300 s has passed, and never calls the provider", async () => {
    upstream.use(
      http.get(`${aiServiceBaseUrl}/internal/ai/profiles/:id`, async () => {
        await delay("infinite");
        return HttpResponse.json(profileDto());
      }),
    );
    const exchange = start(CHAT, streamBody);
    await until(() => upstream.seen.length === 2);

    await vi.advanceTimersByTimeAsync(299_999);
    await settle();
    expect(exchange.current()).toBeUndefined();
    await vi.advanceTimersByTimeAsync(1);
    const reply = await exchange.done;

    expect(reply.status).toBe(500);
    expect(JSON.parse(reply.body)).toEqual({
      error: { message: "Internal server error", type: "server_error", code: null, param: null },
    });
    expect(responseViolations("aiOpenaiChatCompletions", 500, JSON.parse(reply.body))).toEqual([]);
    expect(upstream.seen).toHaveLength(2);
  });
});
