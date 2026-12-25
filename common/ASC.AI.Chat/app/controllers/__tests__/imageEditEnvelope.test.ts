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

import { randomBytes } from "node:crypto";

import { describe, expect, it } from "vitest";

import { readImageEditEnvelope } from "../imageEditEnvelope.js";

// The envelope read out of its bytes; what the route answers to a malformed one is in
// `openaiPassthrough.test.ts` "images/edits".

const MB = 1024 * 1024;
const contentType = "multipart/form-data; boundary=b";

const read = (text: string, limit = 100 * MB) => readImageEditEnvelope(Buffer.from(text), limit);

describe("readImageEditEnvelope", () => {
  // The base64 is decoded a megabyte at a time: a group of four must survive the seam.
  it.each([0, 1, 2, 3, 4, 5])("decodes a form of 3 MB and %i bytes", async (extra) => {
    const form = randomBytes(3 * MB + extra);
    const text = JSON.stringify({ contentType, multipartBase64: form.toString("base64") });

    const plain = await read(text);
    // PHP escapes the slash, System.Text.Json the plus.
    const slashes = await read(text.replaceAll("/", "\\/"));
    const pluses = await read(text.replaceAll("+", "\\u002B"));

    for (const envelope of [plain, slashes, pluses]) {
      expect(envelope).toMatchObject({ contentType, stream: false });
      expect(typeof envelope === "object" && envelope.form.equals(form)).toBe(true);
    }
  });

  // Every offset of an escape across the seam between two pieces.
  it.each([1, 2, 3, 4, 5, 6, 7])(
    "reads an escape that starts %i bytes ahead of a seam",
    async (ahead) => {
      const start = "A".repeat(MB - ahead);
      const base64 = `${start}+${"A".repeat(MB)}`;
      const padded = base64 + "A".repeat(4 - (base64.length % 4 || 4));
      const text = JSON.stringify({ contentType, multipartBase64: padded });

      const envelope = await read(text.replace(`${start}+`, `${start}\\u002b`));

      const form = Buffer.from(padded, "base64");
      expect(typeof envelope === "object" && envelope.form.equals(form)).toBe(true);
    },
  );

  it("lets other work run between two pieces", async () => {
    const text = JSON.stringify({ contentType, multipartBase64: "AAAA".repeat(MB) });
    let turns = 0;
    let reading = true;
    const count = () => {
      turns += 1;
      if (reading) {
        setImmediate(count);
      }
    };
    setImmediate(count);

    await read(text);
    reading = false;

    expect(turns).toBeGreaterThanOrEqual(3);
  });

  it("decodes into the buffer it was given", async () => {
    const body = Buffer.from(JSON.stringify({ contentType, multipartBase64: "AAAA".repeat(MB) }));

    const envelope = await readImageEditEnvelope(body, 100 * MB);

    expect(typeof envelope === "object" && envelope.form.buffer === body.buffer).toBe(true);
  });

  it("takes a form of exactly the limit and refuses one a byte longer", async () => {
    const text = JSON.stringify({ contentType, multipartBase64: "AAAA" });

    expect(await read(text, 3)).toMatchObject({ contentType });
    expect(await read(text, 2)).toBe("tooLarge");
  });

  it.each([
    [
      "white space around the key",
      `{ "contentType" : "${contentType}", "multipartBase64" :\n\t"AAAA" }`,
    ],
    [
      "the name of the key as a value ahead of it",
      `{"model":"multipartBase64","contentType":"${contentType}","multipartBase64":"AAAA"}`,
    ],
  ])("reads an envelope with %s", async (_what, text) => {
    expect(await read(text)).toMatchObject({ form: Buffer.alloc(3) });
  });

  it("takes 64 KiB next to the base64 and refuses a byte more", async () => {
    const envelope = (model: string) =>
      JSON.stringify({ contentType, multipartBase64: "AAAA", model });
    const room = 64 * 1024 - (envelope("").length - "AAAA".length);

    expect(await read(envelope("m".repeat(room)))).toMatchObject({ contentType });
    expect(await read(envelope("m".repeat(room + 1)))).toBeUndefined();
  });

  it.each([
    ["a nested key", `{"contentType":"${contentType}","a":{"multipartBase64":"AAAA"}}`],
    [
      "the key twice",
      `{"contentType":"${contentType}","multipartBase64":"AAAA","multipartBase64":"BBBB"}`,
    ],
    [
      "a nested key next to an empty one of its own",
      `{"a":{"multipartBase64":"AAAA"},"contentType":"${contentType}","multipartBase64":""}`,
    ],
    [
      "the key twice, the last one empty",
      `{"multipartBase64":"AAAA","contentType":"${contentType}","multipartBase64":""}`,
    ],
    ["an unfinished string", `{"contentType":"${contentType}","multipartBase64":"AAAA`],
    ["an escaped quote", `{"contentType":"${contentType}","multipartBase64":"AAA\\"A"}`],
    ["another escape", `{"contentType":"${contentType}","multipartBase64":"AAA\\n"}`],
    [
      "padding in the middle of a long text",
      JSON.stringify({ contentType, multipartBase64: `${"A".repeat(MB - 6)}==${"A".repeat(MB)}` }),
    ],
  ])("refuses %s", async (_what, text) => {
    expect(await read(text)).toBeUndefined();
  });
});
