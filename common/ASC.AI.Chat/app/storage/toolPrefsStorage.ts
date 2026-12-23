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

import {
  PORTAL_MCP_SERVER_NAME,
  DOCSPACE_INTEGRATION_SERVER_TYPE,
  DOCSPACE_INTEGRATION_APPROVAL_SERVER_TYPE,
} from "../../config/index.js";
import { aiService, AiServiceHttpError, type QueryValue } from "./httpClient.js";
import { isObject } from "../narrow.js";
import { objectOrNone } from "./upstreamShape.js";
import type { ToolPrefsScope, ToolPrefsStorage } from "@onlyoffice/ai-chat/core";
import {
  invalidateChatContext,
  readChatContext,
  reportChatContextMiss,
} from "./chatContextSnapshot.js";

const BASE_PATH = "/tool-prefs";
const DISABLED_PATH = `${BASE_PATH}/disabled`;
const ALLOW_ALWAYS_PATH = `${BASE_PATH}/allow-always`;

// Tool preferences are one list per user (plus the tenant list). The
// `entityId` the library passes with every call (the folder the chat is
// opened from) is accepted for the interface's sake and ignored; the C#
// storage keeps the user's list under `entityId: null`.

// The `scope` the AI service is asked for. Only the tenant list is named on
// the wire: a request without a scope is the user's effective list, which
// is what every reader expected before scopes existed, so an AI service that
// predates them keeps answering exactly as it did.
function scopeQuery(scope: ToolPrefsScope | undefined): Record<string, QueryValue> | undefined {
  return scope === TENANT_SCOPE ? { scope } : undefined;
}

const TENANT_SCOPE: ToolPrefsScope = "tenant";

// The round snapshot's raw `serverType -> { disabled, allowAlways }` map, or
// `undefined` when the read must go to the AI service (no snapshot, or stale
// after a write).
function snapshotToolPrefs(): unknown {
  return readChatContext("toolPrefs")?.global.toolPrefs;
}

// The round snapshot carries the effective (user) list only, so a
// tenant-scoped read always goes to the AI service.
async function fetchToolPrefs(scope?: ToolPrefsScope): Promise<unknown> {
  const fromSnapshot = scope === TENANT_SCOPE ? undefined : snapshotToolPrefs();
  if (fromSnapshot !== undefined) {
    return fromSnapshot;
  }
  if (scope !== TENANT_SCOPE) {
    reportChatContextMiss("toolPrefs.read");
  }
  const query = scopeQuery(scope);
  // Nothing stored is no body; a body of another shape is unknown. Read as "nothing disabled",
  // it switched back on every tool the administrator had switched off, and a write built on it
  // cleared none of the stored keys (ts-ai-failure-paths.md §1).
  return objectOrNone(
    await aiService.get(BASE_PATH, query ? { query } : undefined),
    "GET tool-prefs",
  );
}

// Same fetch, but a missing prefs row (404) reads as "nothing stored".
async function fetchToolPrefsSafe(scope?: ToolPrefsScope): Promise<unknown> {
  try {
    return await fetchToolPrefs(scope);
  } catch (err) {
    if (err instanceof AiServiceHttpError && err.status === 404) {
      return {};
    }
    throw err;
  }
}

function pickStringArray(pref: unknown, key: string): string[] {
  if (!isObject(pref)) {
    return [];
  }
  const value = pref[key];
  if (!Array.isArray(value)) {
    return [];
  }
  const result: string[] = [];
  for (const item of value) {
    if (typeof item === "string") {
      result.push(item);
    }
  }
  return result;
}

function parseDisabled(raw: unknown): Record<string, string[]> {
  if (!isObject(raw)) {
    return {};
  }
  const result: Record<string, string[]> = {};
  for (const [serverType, pref] of Object.entries(raw)) {
    const disabled = pickStringArray(pref, "disabled");
    if (disabled.length > 0) {
      result[serverType] = disabled;
    }
  }
  return result;
}

// The list is answered as `${serverType}_${toolName}` tokens, the form `GET tools/get-allow-always`
// publishes; the engine reads it next to its own `tool:` form (`isAllowAlwaysListed`).
function parseAllowAlwaysTokens(raw: unknown): string[] {
  if (!isObject(raw)) {
    return [];
  }
  const tokens: string[] = [];
  for (const [serverType, pref] of Object.entries(raw)) {
    for (const toolName of pickStringArray(pref, "allowAlways")) {
      tokens.push(`${serverType}_${toolName}`);
    }
  }
  return tokens;
}

function parseAllowAlwaysGrouped(raw: unknown): Record<string, string[]> {
  if (!isObject(raw)) {
    return {};
  }
  const result: Record<string, string[]> = {};
  for (const [serverType, pref] of Object.entries(raw)) {
    const allowAlways = pickStringArray(pref, "allowAlways");
    if (allowAlways.length > 0) {
      result[serverType] = allowAlways;
    }
  }
  return result;
}

const ENGINE_TOKEN_PREFIX = "tool:";

// The server type and the tool name of one token of the engine's list, `undefined` for a token
// that names neither. The engine writes `tool:<serverType>/<toolName>`, with `%` and `/` of the
// server type percent-encoded (`allowAlwaysToken` of @onlyoffice/ai-chat); the list it adds that
// token to is the one `readAllowAlways` answered, whose tokens are `${serverType}_${toolName}`,
// so one write carries both forms. The older form is split on the first underscore: tool names
// may contain `_`, server types are not expected to.
function splitAllowAlwaysToken(token: string): [serverType: string, toolName: string] | undefined {
  const named = token.startsWith(ENGINE_TOKEN_PREFIX);
  const body = named ? token.slice(ENGINE_TOKEN_PREFIX.length) : token;
  const idx = body.indexOf(named ? "/" : "_");
  if (idx <= 0 || idx === body.length - 1) {
    return undefined;
  }
  const serverType = body.slice(0, idx);
  return [
    named ? serverType.replace(/%(2F|25)/g, (_, code) => (code === "2F" ? "/" : "%")) : serverType,
    body.slice(idx + 1),
  ];
}

// A token the stored list answers (`parseAllowAlwaysTokens`) goes back to the server type and
// the tool it was read from, whatever its text looks like: a server type may itself start with
// `tool:` or hold an underscore. Any other token is split by its form. A tool named by both
// forms in one list is stored once.
function groupAllowAlwaysTokens(
  tokens: string[],
  stored: Record<string, string[]>,
): Record<string, string[]> {
  const read = new Map<string, [serverType: string, toolName: string]>();
  for (const [serverType, tools] of Object.entries(stored)) {
    for (const toolName of tools) {
      read.set(`${serverType}_${toolName}`, [serverType, toolName]);
    }
  }
  const grouped: Record<string, string[]> = {};
  for (const token of tokens) {
    const split = read.get(token) ?? splitAllowAlwaysToken(token);
    if (!split) {
      continue;
    }
    const [serverType, toolName] = split;
    const tools = (grouped[serverType] ??= []);
    if (!tools.includes(toolName)) {
      tools.push(toolName);
    }
  }
  return grouped;
}

// The engine expresses "cleared" by dropping a server type from the map
// (`ToolsEngine.setDisabled` deletes the key when every tool is enabled),
// but the C# upsert merges by the keys present in the payload — an absent
// key leaves the stored row untouched, and an empty payload is a no-op. To
// keep the library's replace-snapshot semantics, re-add every stored server
// type that vanished from the payload with an explicit empty list so the
// upsert overwrites it.
function withClearedKeys(
  payload: Record<string, string[]>,
  stored: Record<string, string[]>,
): Record<string, string[]> {
  const next: Record<string, string[]> = { ...payload };
  for (const serverType of Object.keys(stored)) {
    next[serverType] ??= [];
  }
  return next;
}

// The portal MCP server's tools are always enabled and cannot be disabled
// anywhere (the chat, the editor plugin). Its "disabled"
// entries are dropped on read — so a legacy stored entry has no effect —
// and never persisted on write. Enforced here, at the single storage
// chokepoint every consumer (engine tool context, UI permission cards)
// goes through.
function withoutPortalServer(disabled: Record<string, string[]>): Record<string, string[]> {
  if (!(PORTAL_MCP_SERVER_NAME in disabled)) {
    return disabled;
  }
  const { [PORTAL_MCP_SERVER_NAME]: _dropped, ...rest } = disabled;
  return rest;
}

// The DocSpace integration tools are one logical source split over two group
// keys only because the engine gates approval per serverType (the approval
// tools live under the `-approval` group). A user disabling e.g.
// onlyoffice_generate_docx cannot know which of the two keys the tool is
// grouped under — the split is an implementation detail — so on read the two
// disabled lists are merged and served under BOTH keys: a name disabled
// under either takes effect regardless of the group the tool is emitted in
// (Bug 83013). The filter matches names within a group, so an unrelated
// name in the merged list is inert.
function aliasIntegrationGroups(disabled: Record<string, string[]>): Record<string, string[]> {
  const base = disabled[DOCSPACE_INTEGRATION_SERVER_TYPE] ?? [];
  const approval = disabled[DOCSPACE_INTEGRATION_APPROVAL_SERVER_TYPE] ?? [];
  if (base.length === 0 && approval.length === 0) {
    return disabled;
  }
  const merged = [...new Set([...base, ...approval])];
  return {
    ...disabled,
    [DOCSPACE_INTEGRATION_SERVER_TYPE]: merged,
    [DOCSPACE_INTEGRATION_APPROVAL_SERVER_TYPE]: merged,
  };
}

// `scope` names the list the write lands in. The tenant scope travels on
// the wire as `scope: "tenant"`; an AI service that predates the field
// ignores it and stores the caller's own list, as it always did. The
// cleared-keys pass reads the same list, so a tenant write never re-adds the
// caller's personal server types to the tenant list.
async function putDisabled(
  disabled: Record<string, string[]>,
  scope?: ToolPrefsScope,
): Promise<void> {
  const stored = parseDisabled(await fetchToolPrefsSafe(scope));
  await aiService.put(DISABLED_PATH, {
    disabled: withoutPortalServer(withClearedKeys(disabled, stored)),
    entityId: null,
    ...(scope === TENANT_SCOPE ? { scope } : {}),
  });
  invalidateChatContext("toolPrefs");
}

async function putAllowAlways(tokens: string[]): Promise<void> {
  const stored = parseAllowAlwaysGrouped(await fetchToolPrefsSafe());
  await aiService.put(ALLOW_ALWAYS_PATH, {
    allowAlways: withClearedKeys(groupAllowAlwaysTokens(tokens, stored), stored),
    entityId: null,
  });
  invalidateChatContext("toolPrefs");
}

export class HttpToolPrefsStorage implements ToolPrefsStorage {
  async createDisabled(
    disabled: Record<string, string[]>,
    _entityId?: string,
    scope?: ToolPrefsScope,
  ): Promise<void> {
    await putDisabled(disabled, scope);
  }

  async readDisabled(
    _entityId?: string,
    scope?: ToolPrefsScope,
  ): Promise<Record<string, string[]>> {
    try {
      const raw = await fetchToolPrefs(scope);
      return aliasIntegrationGroups(withoutPortalServer(parseDisabled(raw)));
    } catch (err) {
      if (err instanceof AiServiceHttpError && err.status === 404) {
        return {};
      }
      throw err;
    }
  }

  async updateDisabled(
    disabled: Record<string, string[]>,
    _entityId?: string,
    scope?: ToolPrefsScope,
  ): Promise<void> {
    await putDisabled(disabled, scope);
  }

  async upsertDisabled(
    disabled: Record<string, string[]>,
    _entityId?: string,
    scope?: ToolPrefsScope,
  ): Promise<void> {
    await putDisabled(disabled, scope);
  }

  async deleteDisabled(_entityId?: string, scope?: ToolPrefsScope): Promise<void> {
    // No DELETE endpoint on the C# side; clear by upserting an empty map
    // (`putDisabled` re-adds every stored key with an empty list).
    await putDisabled({}, scope);
  }

  async createAllowAlways(tokens: string[], _entityId?: string): Promise<void> {
    await putAllowAlways(tokens);
  }

  async readAllowAlways(_entityId?: string): Promise<string[]> {
    try {
      const raw = await fetchToolPrefs();
      return parseAllowAlwaysTokens(raw);
    } catch (err) {
      if (err instanceof AiServiceHttpError && err.status === 404) {
        return [];
      }
      throw err;
    }
  }

  async updateAllowAlways(tokens: string[], _entityId?: string): Promise<void> {
    await putAllowAlways(tokens);
  }

  async upsertAllowAlways(tokens: string[], _entityId?: string): Promise<void> {
    await putAllowAlways(tokens);
  }

  async deleteAllowAlways(_entityId?: string): Promise<void> {
    await putAllowAlways([]);
  }
}
