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

import { randomUUID } from "node:crypto";
import { setImmediate as nextTurn } from "node:timers/promises";

import { isObject } from "../narrow.js";

// The JSON envelope the bridge of the document editor wraps an image edit in: the base64 of the
// whole multipart form, next to the form's own `Content-Type`. It may be over a hundred megabytes,
// and `JSON.parse` of that holds the process and makes two more copies of it. So the base64 is cut
// out of the bytes, the few fields left are parsed, and the form is decoded piece by piece into the
// buffer the envelope arrived in, with a turn of the event loop between two pieces.

// Multipart boundaries with MIME separators must be quoted in the header.
const MULTIPART_CONTENT_TYPE =
  /^multipart\/form-data;[ \t]*boundary[ \t]*=[ \t]*(?:[a-zA-Z0-9'+_.-]{1,70}|"[a-zA-Z0-9'()+_,.\/:=? -]{0,69}[a-zA-Z0-9'()+_,.\/:=?-]")$/i;

const FORM_KEY = Buffer.from('"multipartBase64"');
const QUOTE = 0x22;
const COLON = 0x3a;

// What is parsed next to the base64: a content type, a model and a flag.
const MAX_FIELDS_BYTES = 64 * 1024;

// How much base64 is decoded between two turns of the event loop.
const DECODE_STEP_BYTES = 1024 * 1024;

type ImageEditEnvelope = { form: Buffer; contentType: string; stream: boolean };

const isJsonSpace = (byte: number | undefined) =>
  byte === 0x20 || byte === 0x09 || byte === 0x0a || byte === 0x0d;

// Where the text of the `multipartBase64` string starts and ends. Inside another string the quotes
// of the key would be escaped, so the bytes of the key ahead of a colon are a key.
function findBase64(body: Buffer): { start: number; end: number } | undefined {
  for (let key = body.indexOf(FORM_KEY); key !== -1; key = body.indexOf(FORM_KEY, key + 1)) {
    let at = key + FORM_KEY.length;
    while (isJsonSpace(body[at])) {
      at += 1;
    }
    if (body[at] !== COLON) {
      continue;
    }
    at += 1;
    while (isJsonSpace(body[at])) {
      at += 1;
    }
    if (body[at] !== QUOTE) {
      return undefined;
    }
    // Base64 has no quote, and a text with an escaped one is refused by the decoding.
    const end = body.indexOf(QUOTE, at + 1);
    return end === -1 ? undefined : { start: at + 1, end };
  }
  return undefined;
}

// How many bytes the base64 text stands for, by its length and its padding.
function decodedLength(length: number, tail: string): number {
  const padding = tail.endsWith("==") ? 2 : tail.endsWith("=") ? 1 : 0;
  return (length / 4) * 3 - padding;
}

// A JSON writer may escape any character of the text: PHP writes `\/`, System.Text.Json `\u002B`.
const ESCAPE = /\\(?:\/|u00([0-9a-f]{2}))/gi;
const LONGEST_ESCAPE = 6;

const unescaped = (text: string): string =>
  text.includes("\\")
    ? text.replace(ESCAPE, (_escape, hex?: string) =>
        hex === undefined ? "/" : String.fromCharCode(Number.parseInt(hex, 16)),
      )
    : text;

/**
 * Decode `body[start, end)` in place, from the start of `body`: three bytes come out of four, so
 * the writing never reaches what is still to be read. Undefined when the text is not base64. The
 * URL-safe alphabet is read as well.
 */
async function decodeInPlace(
  body: Buffer,
  start: number,
  end: number,
): Promise<Buffer | undefined> {
  let written = 0;
  // What the last piece left: base64 short of a group of four, and an escape cut by the seam.
  let group = "";
  let cut = "";
  for (let at = start; at < end; at += DECODE_STEP_BYTES) {
    if (at > start) {
      await nextTurn();
    }
    const last = at + DECODE_STEP_BYTES >= end;
    const raw = cut + body.toString("latin1", at, Math.min(at + DECODE_STEP_BYTES, end));
    const escape = last ? -1 : raw.indexOf("\\", raw.length - LONGEST_ESCAPE + 1);
    const whole = escape === -1 ? raw.length : escape;
    cut = raw.slice(whole);
    const text = group + unescaped(raw.slice(0, whole));
    const usable = last ? text.length : text.length - (text.length % 4);
    const piece = text.slice(0, usable);
    group = text.slice(usable);
    // The decoder skips a character that is not base64 and stops at a `=` in the middle, so a text
    // that holds either decodes to fewer bytes. A pattern over the text costs several times the
    // decoding.
    const expected = decodedLength(piece.length, last ? piece.slice(-2) : "");
    if (piece.length % 4 !== 0 || body.write(piece, written, "base64") !== expected) {
      return undefined;
    }
    written += expected;
  }
  return written === 0 ? undefined : body.subarray(0, written);
}

/**
 * Read the envelope; `body` is overwritten and must not be used afterwards. "tooLarge" when the
 * form would be over `formLimit`, undefined when this is no valid envelope.
 */
export async function readImageEditEnvelope(
  body: Buffer,
  formLimit: number,
): Promise<ImageEditEnvelope | "tooLarge" | undefined> {
  const base64 = findBase64(body);
  if (!base64 || body.length - (base64.end - base64.start) > MAX_FIELDS_BYTES) {
    return undefined;
  }
  // Stands where the base64 was, so that the field it was cut from can be told from another one.
  const mark = randomUUID();
  let envelope: unknown;
  try {
    envelope = JSON.parse(
      body.toString("utf8", 0, base64.start) + mark + body.toString("utf8", base64.end),
    );
  } catch {
    return undefined;
  }
  if (!isObject(envelope) || envelope["multipartBase64"] !== mark) {
    return undefined;
  }
  const { contentType, stream } = envelope;
  if (
    typeof contentType !== "string" ||
    !MULTIPART_CONTENT_TYPE.test(contentType) ||
    (stream !== undefined && typeof stream !== "boolean")
  ) {
    return undefined;
  }
  const form = await decodeInPlace(body, base64.start, base64.end);
  if (!form) {
    return undefined;
  }
  return form.length > formLimit ? "tooLarge" : { form, contentType, stream: stream === true };
}
