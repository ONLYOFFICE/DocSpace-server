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

import { ActionType } from "@onlyoffice/ai-chat/core";

export type JsonObject = Record<string, unknown>;

export function isObject(v: unknown): v is JsonObject {
  return typeof v === "object" && v !== null && !Array.isArray(v);
}

export function getString(obj: JsonObject, key: string): string | undefined {
  const v = obj[key];
  return typeof v === "string" ? v : undefined;
}

export function getNumber(obj: JsonObject, key: string): number | undefined {
  const v = obj[key];
  return typeof v === "number" && Number.isFinite(v) ? v : undefined;
}

export function getEntityId(obj: JsonObject, key: string): string | undefined {
  const v = obj[key];
  if (typeof v === "number" && Number.isFinite(v)) {
    return String(v);
  }
  return typeof v === "string" && v.length > 0 ? v : undefined;
}

export function getBoolean(obj: JsonObject, key: string): boolean | undefined {
  const v = obj[key];
  return typeof v === "boolean" ? v : undefined;
}

export function getObject(obj: JsonObject, key: string): JsonObject | undefined {
  const v = obj[key];
  return isObject(v) ? v : undefined;
}

export function getArray(obj: JsonObject, key: string): unknown[] | undefined {
  const v = obj[key];
  return Array.isArray(v) ? v : undefined;
}

// Non-object entries are dropped so one malformed element cannot cost the caller the whole list.
export function getObjectArray(obj: JsonObject, key: string): JsonObject[] | undefined {
  return getArray(obj, key)?.filter(isObject);
}

/**
 * `value[key]` of anything, as `unknown`: what `value?.[key]` reads on an untyped value, without
 * a cast that would also claim the type of the property.
 */
export function readProp(value: unknown, key: string): unknown {
  return value === undefined || value === null ? undefined : Reflect.get(Object(value), key);
}

export function asString(v: unknown): string | undefined {
  return typeof v === "string" ? v : undefined;
}

export function asNumber(v: unknown): number | undefined {
  return typeof v === "number" && Number.isFinite(v) ? v : undefined;
}

export function parseInt10(value: unknown, fallback?: number): number | undefined {
  if (value === undefined || value === null || value === "") {
    return fallback;
  }
  if (typeof value === "number") {
    return Number.isFinite(value) ? value : fallback;
  }
  if (typeof value !== "string") {
    return fallback;
  }
  const n = Number.parseInt(value, 10);
  return Number.isFinite(n) ? n : fallback;
}

/**
 * An integer of a request: a safe integer number, or a string that is one whole, written in
 * decimal digits with an optional leading `-` (leading zeros read as decimal, `"010"` is 10).
 * Anything else is `undefined`: `"65abc"`, `"1.5"`, `"1e3"`, `"0x10"`, `" 7"`, `"+7"`, `""`, a
 * fraction, a number past `Number.MAX_SAFE_INTEGER`. Unlike {@link parseInt10}, which reads the
 * leading digits of a string (`"20abc"` is 20), it does not take part of a value for the whole.
 */
export function parseInteger(value: unknown): number | undefined {
  if (typeof value === "number") {
    return Number.isSafeInteger(value) ? value : undefined;
  }
  if (typeof value !== "string" || !/^-?\d+$/.test(value)) {
    return undefined;
  }
  const n = Number(value);
  if (!Number.isSafeInteger(n)) {
    return undefined;
  }
  // "-0" is 0, not -0.
  return n === 0 ? 0 : n;
}

const ACTION_TYPES = new Set<string>(Object.values(ActionType));

/** The {@link ActionType} named by a query or body value, or `undefined` for anything else. */
export function asActionType(v: unknown): ActionType | undefined {
  if (typeof v !== "string" || !ACTION_TYPES.has(v)) {
    return undefined;
  }
  return v as ActionType;
}

/**
 * The value without the line breaks it ends with, in one pass from its end. A pattern such as
 * `/[\r\n]+$/` starts again at every line break of a value that does not end with one, so its
 * time grows with the square of their number.
 */
export function withoutTrailingLineBreaks(value: string): string {
  let end = value.length;
  while (end > 0 && (value[end - 1] === "\r" || value[end - 1] === "\n")) {
    end -= 1;
  }
  return value.slice(0, end);
}

const HEADER_UNSAFE_KEY_MESSAGE =
  "the API key contains characters that cannot be sent in an HTTP header";

// An API key travels as a request header, and header values are ByteStrings:
// printable ASCII (plus tab) only. Anything else makes the SDK throw a bare
// TypeError from inside fetch, which read as a provider failure (502)
// instead of the input error it is (Bug 84428). Every provider puts a
// non-empty key into the header, Ollama included, so the rule is uniform.
export function headerSafeKeyError(value: unknown): string | undefined {
  if (value === undefined || value === null || value === "") {
    return undefined;
  }
  if (typeof value !== "string" || !/^[\t\x20-\x7E]*$/.test(value)) {
    return HEADER_UNSAFE_KEY_MESSAGE;
  }
  return undefined;
}
