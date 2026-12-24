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

import { Readable, Transform } from "node:stream";

import { afterAll, beforeAll, beforeEach, describe, expect, it } from "vitest";
import {
  http,
  HttpResponse,
  modelCallGate,
  useUpstream,
} from "../../__tests__/helpers/upstream.js";
import { responseViolations } from "../../__tests__/helpers/schema.js";
import { listen, send } from "../../__tests__/helpers/rawHttp.js";
import {
  CALLER,
  EDITS,
  IMAGES,
  profileDto,
  useProfile,
} from "../../__tests__/fixtures/providers.js";

// The image operations of a Google profile, through the whole application: Google has no
// OpenAI-style image routes, so the service calls `generateContent` / `predict` itself.

const upstream = useUpstream();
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

    expect((await post(EDITS, bridge(editForm(fields)))).status).toBe(400);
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
    expect(JSON.parse(reply.body).error.message).toContain("Permission denied");
  });

  it("says so when the model returned no picture", async () => {
    google(() => HttpResponse.json({ candidates: [{ content: { parts: [{ text: "No" }] } }] }));

    const reply = await post(IMAGES, generation);

    expect(reply.status).toBe(422);
    expect(JSON.parse(reply.body).error.message).toBe("The model returned no image");
  });

  it("answers a failed connection with a 502", async () => {
    google(() => HttpResponse.error());

    expect((await post(IMAGES, generation)).status).toBe(502);
  });
});
