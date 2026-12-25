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

import { createProvider } from "@onlyoffice/ai-chat/core";
import { afterAll, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import {
  http,
  HttpResponse,
  modelCallGate,
  useUpstream,
} from "../../__tests__/helpers/upstream.js";
import { responseViolations } from "../../__tests__/helpers/schema.js";
import { ioTurn, listen, send, until } from "../../__tests__/helpers/rawHttp.js";
import {
  CALLER,
  EDITS,
  IMAGES,
  profileDto,
  useProfile,
} from "../../__tests__/fixtures/providers.js";

// The image operations of a Google profile, through the whole application: Google has no
// OpenAI-style image routes, so the service calls `generateContent` itself.

const upstream = useUpstream();
const { default: logger } = await import("../../log.js");
const { createApp } = await import("../../createApp.js");

const GOOGLE = "https://generativelanguage.googleapis.com";
const MODEL = "gemini-3.1-flash-image-preview";
const GENERATE = `${GOOGLE}/v1beta/models/${MODEL}:generateContent`;
const PICTURE = "iVBORw0KGgo=";
const BOUNDARY = "----aichat3f8a91c2d4e5";

let server: Awaited<ReturnType<typeof listen>>;
beforeAll(async () => {
  server = await listen(createApp());
});
afterAll(async () => {
  await server.close();
});
beforeEach(() => {
  upstream.use(modelCallGate());
  useProfile(
    upstream,
    profileDto({ providerType: "genai", baseUrl: GOOGLE, modelId: MODEL, key: "google-key" }),
  );
});

const post = (path: string, body: string | Buffer, headers: Record<string, string> = CALLER) =>
  send(server.port, { path, headers, body }).done;

function google(answer: () => Response) {
  const calls: { key: string | null; body: unknown }[] = [];
  upstream.use(
    http.post(GENERATE, async ({ request }) => {
      calls.push({ key: request.headers.get("x-goog-api-key"), body: await request.json() });
      return answer();
    }),
  );
  return calls;
}

const picture = () =>
  HttpResponse.json({
    candidates: [
      { content: { parts: [{ inlineData: { mimeType: "image/png", data: PICTURE } }] } },
    ],
  });

const generation = JSON.stringify({ model: MODEL, prompt: "A ball", size: "1024x1024" });

const field = (name: string, value: string) =>
  `--${BOUNDARY}\r\nContent-Disposition: form-data; name="${name}"\r\n\r\n${value}\r\n`;

const filePart = (name: string, type: string | undefined) =>
  `--${BOUNDARY}\r\nContent-Disposition: form-data; name="${name}"; filename="a"\r\n${
    type === undefined ? "" : `Content-Type: ${type}\r\n`
  }\r\nJPEG\r\n`;

const formOf = (...parts: string[]) => Buffer.from(`${parts.join("")}--${BOUNDARY}--\r\n`, "utf8");

function editForm(fields: { prompt?: string; image?: string }) {
  const parts = [
    `--${BOUNDARY}\r\nContent-Disposition: form-data; name="model"\r\n\r\n${MODEL}\r\n`,
    ...(fields.prompt
      ? [
          `--${BOUNDARY}\r\nContent-Disposition: form-data; name="prompt"\r\n\r\n${fields.prompt}\r\n`,
        ]
      : []),
    ...(fields.image
      ? [
          `--${BOUNDARY}\r\nContent-Disposition: form-data; name="image[]"; filename="image-1.jpg"\r\nContent-Type: image/jpeg\r\n\r\n${fields.image}\r\n`,
        ]
      : []),
    `--${BOUNDARY}--\r\n`,
  ];
  return Buffer.from(parts.join(""), "utf8");
}

const bridge = (form: Buffer) =>
  JSON.stringify({
    model: MODEL,
    contentType: `multipart/form-data; boundary=${BOUNDARY}`,
    multipartBase64: form.toString("base64"),
  });

describe("images of a Google profile", () => {
  it("draws through generateContent and answers in the OpenAI shape", async () => {
    const calls = google(picture);

    const reply = await post(IMAGES, generation);

    expect(reply.status).toBe(200);
    expect(JSON.parse(reply.body)).toEqual({
      created: expect.any(Number),
      data: [{ b64_json: PICTURE }],
    });
    expect(responseViolations("aiOpenaiImagesGenerations", 200, JSON.parse(reply.body))).toEqual(
      [],
    );
    expect(calls).toEqual([
      {
        key: "google-key",
        body: expect.objectContaining({
          contents: [{ role: "user", parts: [{ text: "A ball" }] }],
        }),
      },
    ]);
  });

  it("uses the profile's model when the body names none", async () => {
    const calls = google(picture);

    expect((await post(IMAGES, '{"prompt":"A ball"}')).status).toBe(200);
    expect(calls).toHaveLength(1);
  });

  it("sends the source picture of an edit from the editor bridge", async () => {
    const calls = google(picture);

    const reply = await post(EDITS, bridge(editForm({ prompt: "Make it blue", image: "JPEG" })));

    expect(reply.status).toBe(200);
    expect(JSON.parse(reply.body).data).toEqual([{ b64_json: PICTURE }]);
    expect(responseViolations("aiOpenaiImagesEdits", 200, JSON.parse(reply.body))).toEqual([]);
    expect(calls[0]?.body).toMatchObject({
      contents: [
        {
          role: "user",
          parts: [
            {
              inlineData: {
                mimeType: "image/jpeg",
                data: Buffer.from("JPEG").toString("base64"),
              },
            },
            { text: "Make it blue" },
          ],
        },
      ],
    });
  });

  it.each([
    ["no picture", { prompt: "Make it blue" }],
    ["no prompt", { image: "JPEG" }],
  ])("refuses an edit with %s before calling Google", async (_name, fields) => {
    const calls = google(picture);

    const reply = await post(EDITS, bridge(editForm(fields)));

    expect(reply.status).toBe(400);
    expect(responseViolations("aiOpenaiImagesEdits", 400, JSON.parse(reply.body))).toEqual([]);
    expect(calls).toEqual([]);
  });

  it("relays a refusal of Google with its status and message", async () => {
    google(() =>
      HttpResponse.json(
        { error: { code: 403, message: "Permission denied", status: "PERMISSION_DENIED" } },
        { status: 403 },
      ),
    );

    const reply = await post(IMAGES, generation);

    expect(reply.status).toBe(403);
    expect(JSON.parse(reply.body).error.message).toBe("Permission denied");
    expect(responseViolations("aiOpenaiImagesGenerations", 403, JSON.parse(reply.body))).toEqual(
      [],
    );
  });

  // The SDK of Google wraps a body that is not JSON into an error object of its own.
  it.each([
    ["is a list", () => HttpResponse.json([{ error: { message: "No" } }], { status: 413 }), "No"],
    ["has a plain error", () => HttpResponse.json({ error: "No" }, { status: 413 }), "No"],
    ["has a plain message", () => HttpResponse.json({ message: "No" }, { status: 413 }), "No"],
    [
      "is JSON under another type",
      () => new HttpResponse('{"error":{"message":"No"}}', { status: 413 }),
      "No",
    ],
    ["is not JSON", () => new HttpResponse("Too large", { status: 413 }), "Too large"],
    [
      "has no message",
      () => HttpResponse.json({ error: { code: 413 } }, { status: 413 }),
      "The image request failed",
    ],
    ["is a JSON string", () => HttpResponse.json("No", { status: 413 }), "No"],
    ["has a plain detail", () => HttpResponse.json({ detail: "No" }, { status: 413 }), "No"],
    [
      "has digits for a message",
      () => HttpResponse.json({ error: { message: "1e3" } }, { status: 413 }),
      "1e3",
    ],
    [
      "is encoded twice",
      () => HttpResponse.json('{"error":{"message":"No"}}', { status: 413 }),
      "No",
    ],
  ])("tells the reason of a refusal of Google whose body %s", async (_what, refusal, message) => {
    google(refusal);

    const reply = await post(IMAGES, generation);

    expect(reply.status).toBe(413);
    expect(JSON.parse(reply.body).error.message).toBe(message);
  });

  it.each([
    ["generation", "aiOpenaiImagesGenerations", IMAGES, generation],
    [
      "edit",
      "aiOpenaiImagesEdits",
      EDITS,
      bridge(editForm({ prompt: "Make it blue", image: "JPEG" })),
    ],
  ])(
    "answers 422 to a %s for which the model returned no picture",
    async (_what, operation, path, body) => {
      google(() => HttpResponse.json({ candidates: [{ content: { parts: [{ text: "No" }] } }] }));

      const reply = await post(path, body);

      expect(reply.status).toBe(422);
      expect(JSON.parse(reply.body).error.message).toBe("The model returned no image");
      expect(responseViolations(operation, 422, JSON.parse(reply.body))).toEqual([]);
    },
  );

  it("refuses an edit on an Imagen model with the library's reason", async () => {
    const form = formOf(
      field("model", "imagen-4.0-generate-001"),
      field("prompt", "Make it blue"),
      filePart("image", "image/jpeg"),
    );

    const reply = await post(EDITS, bridge(form));

    expect(reply.status).toBe(400);
    expect(JSON.parse(reply.body).error).toMatchObject({
      message: expect.stringContaining("cannot edit images"),
      type: "invalid_request_error",
    });
    expect(responseViolations("aiOpenaiImagesEdits", 400, JSON.parse(reply.body))).toEqual([]);
  });

  it.each([
    [undefined, "image/png"],
    ["application/octet-stream", "image/png"],
    ["image/webp", "image/webp"],
    ["image/jpeg; charset=utf-8", "image/jpeg"],
  ])("sends a source picture of the type %s as %s", async (type, sent) => {
    const calls = google(picture);

    await post(EDITS, bridge(formOf(field("prompt", "Make it blue"), filePart("image", type))));

    expect(calls[0]?.body).toMatchObject({
      contents: [{ parts: [{ inlineData: { mimeType: sent } }, { text: "Make it blue" }] }],
    });
  });

  it("refuses an edit one of whose pictures is empty before calling Google", async () => {
    const calls = google(picture);
    const empty = filePart("image", "image/png").replace("JPEG", "");

    const reply = await post(
      EDITS,
      bridge(formOf(field("prompt", "Make it blue"), filePart("image", "image/png"), empty)),
    );

    expect(reply.status).toBe(400);
    expect(responseViolations("aiOpenaiImagesEdits", 400, JSON.parse(reply.body))).toEqual([]);
    expect(calls).toEqual([]);
  });

  // A picture drawn without them would pass for the one that was asked for.
  it.each([
    ["a mask", [filePart("mask", "image/png")], "mask"],
    ["two pictures", [field("n", "2")], "n above 1"],
  ])("refuses an edit that asks for %s before calling Google", async (_what, extra, name) => {
    const calls = google(picture);

    const reply = await post(
      EDITS,
      bridge(formOf(field("prompt", "Make it blue"), filePart("image", "image/png"), ...extra)),
    );

    expect(reply.status).toBe(400);
    expect(JSON.parse(reply.body).error.message).toBe(
      `${name} is not supported for a Google profile`,
    );
    expect(responseViolations("aiOpenaiImagesEdits", 400, JSON.parse(reply.body))).toEqual([]);
    expect(calls).toEqual([]);
  });

  it("refuses a generation of two pictures before calling Google", async () => {
    const calls = google(picture);

    const reply = await post(IMAGES, '{"prompt":"A ball","n":2}');

    expect(reply.status).toBe(400);
    expect(JSON.parse(reply.body).error.message).toBe(
      "n above 1 is not supported for a Google profile",
    );
    expect(calls).toEqual([]);
  });

  it("refuses a generation on an Imagen model", async () => {
    const reply = await post(IMAGES, '{"model":"imagen-4.0-generate-001","prompt":"A ball"}');

    expect(reply.status).toBe(400);
    expect(JSON.parse(reply.body).error.message).toBe(
      "an Imagen model is not supported for a Google profile",
    );
    expect(responseViolations("aiOpenaiImagesGenerations", 400, JSON.parse(reply.body))).toEqual(
      [],
    );
  });

  // Why the service reads no `size` (dependency-behaviour.md §1): once the library passes one on,
  // this fails and the size has a use.
  it("the library passes no size on to a Gemini model", async () => {
    const sent: unknown[] = [];
    const provider = await createProvider("genai", {
      baseUrl: GOOGLE,
      apiKey: "google-key",
      fetch: (_url, init) => {
        sent.push(JSON.parse(String(init?.body)));
        return Promise.resolve(Response.json({ candidates: [] }));
      },
    });

    await provider?.imageGeneration?.({
      model: MODEL,
      prompt: "A ball",
      width: 1792,
      height: 1024,
    });

    expect(sent).toEqual([
      {
        contents: [{ role: "user", parts: [{ text: "A ball" }] }],
        generationConfig: { responseModalities: ["TEXT", "IMAGE"] },
      },
    ]);
  });

  // Why the service refuses it (dependency-behaviour.md §1): once the library can draw with an
  // Imagen model through an API key, this fails and the refusal has to go.
  it("the library cannot draw with an Imagen model through an API key", async () => {
    let asked = 0;
    const provider = await createProvider("genai", {
      baseUrl: GOOGLE,
      apiKey: "google-key",
      fetch: () => {
        asked += 1;
        return Promise.resolve(Response.json({ predictions: [{ bytesBase64Encoded: PICTURE }] }));
      },
    });

    await expect(
      provider?.imageGeneration?.({ model: "imagen-4.0-generate-001", prompt: "A ball" }),
    ).rejects.toThrow();
    expect(asked).toBe(0);
  });

  it("takes the fields the editor always sends", async () => {
    const calls = google(picture);
    const extra = { n: 1, response_format: "b64_json" };

    const drawn = await post(IMAGES, JSON.stringify({ prompt: "A ball", ...extra }));
    const edited = await post(
      EDITS,
      bridge(
        formOf(
          field("prompt", "Make it blue"),
          field("n", "1"),
          field("response_format", "b64_json"),
          filePart("image[]", "image/png"),
        ),
      ),
    );

    expect([drawn.status, edited.status]).toEqual([200, 200]);
    expect(calls).toHaveLength(2);
  });

  it("sends the picture of a streamed edit as an event, without a warning", async () => {
    google(picture);
    vi.mocked(logger.warn).mockClear();

    const reply = await post(
      EDITS,
      bridge(
        formOf(
          field("prompt", "Make it blue"),
          field("stream", "true"),
          filePart("image", "image/png"),
        ),
      ),
    );

    expect(reply.headers["content-type"]).toContain("text/event-stream");
    expect(reply.body).toContain("event: image_edit.completed\n");
    expect(reply.body).toContain(PICTURE);
    expect(logger.warn).not.toHaveBeenCalled();
  });

  // The behaviour of the library `googleImageResponse` relies on (dependency-behaviour.md §1): an
  // abort is no error of its `imageGeneration`, so the service has to ask the signal itself.
  it("the library answers an aborted image request with an empty picture", async () => {
    const client = new AbortController();
    let asked = 0;
    const provider = await createProvider("genai", {
      baseUrl: GOOGLE,
      apiKey: "google-key",
      fetch: (_url, init) => {
        asked += 1;
        return new Promise((_resolve, reject) => {
          init?.signal?.addEventListener("abort", () => reject(init.signal?.reason));
          client.abort();
        });
      },
    });

    const drawn = await provider?.imageGeneration?.({
      model: MODEL,
      prompt: "A ball",
      signal: client.signal,
    });

    expect(asked).toBe(1);
    expect(drawn).toBe("");
  });

  it("answers nothing to a client that left, and logs no failure", async () => {
    let asked = () => undefined as void;
    const called = new Promise<void>((resolve) => {
      asked = resolve;
    });
    upstream.use(
      http.post(GENERATE, async ({ request }) => {
        asked();
        await new Promise((resolve) => request.signal.addEventListener("abort", resolve));
        return HttpResponse.error();
      }),
    );
    vi.mocked(logger.error).mockClear();
    const exchange = send(server.port, { path: IMAGES, headers: CALLER, body: generation });
    await called;

    exchange.abort();
    await until(() => exchange.closed());
    for (let i = 0; i < 30; i += 1) {
      await ioTurn();
    }

    expect(exchange.current()).toBeUndefined();
    expect(logger.error).not.toHaveBeenCalled();
  });

  it("answers a failed connection with a 502", async () => {
    google(() => HttpResponse.error());

    expect((await post(IMAGES, generation)).status).toBe(502);
  });
});
