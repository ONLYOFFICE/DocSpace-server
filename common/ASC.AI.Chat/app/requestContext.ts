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

import { AsyncLocalStorage } from "async_hooks";
import type { IncomingHttpHeaders } from "http";
import type { Request, Response, NextFunction } from "express";
import type { ForwardedHeaders, RequestContext } from "./types.js";
import type {
  DocspaceFolderInfo,
  DocspaceFileInfo,
  SourceMeta,
} from "./storage/docspaceFilesApi.js";
import type { ChatContextSnapshot } from "./storage/chatContextSnapshot.js";
import type { PluginInstallScope } from "./storage/docspacePeopleApi.js";

const HOP_BY_HOP = new Set<string>([
  "host",
  "content-length",
  "content-type",
  "connection",
  "keep-alive",
  "proxy-authenticate",
  "proxy-authorization",
  "te",
  "trailer",
  "transfer-encoding",
  "upgrade",
  "expect",
  "accept-encoding",
  // A caller's `x-session-id` must never be forwarded to the provider. The
  // engine derives this header itself from the round's thread id
  // (`ActionArgs.threadId` -> `ProviderCredentials.sessionId`, attached by
  // `OnlyOfficeProvider`), and its own rule is that an explicit `x-session-id`
  // already present in `profile.headers` wins. Forwarded caller headers are
  // merged into exactly that set for `onlyoffice` profiles
  // (`profilesStorage.withOnlyofficeProviderOverrides`), so a client-supplied
  // value would silently displace the thread id and collapse every thread of
  // that caller into one upstream session. The thread id is the only
  // trustworthy source, so the caller's copy is dropped here.
  "x-session-id",
  // A caller's `Mcp-Session-Id` must never be forwarded upstream. The shared
  // docspace-mcp container binds the target portal + credentials to a session
  // at `initialize`, so relaying a client-supplied session id makes a request
  // attach to a foreign session and inherit its portal — a cross-tenant leak,
  // and the cause of tool calls reaching a stale portal. The MCP client threads
  // its own session id through its call arguments, so stripping this is safe.
  "mcp-session-id",
]);

const als = new AsyncLocalStorage<RequestContext>();

function pickForwardableHeaders(rawHeaders: IncomingHttpHeaders | undefined): ForwardedHeaders {
  const out: ForwardedHeaders = {};
  if (!rawHeaders) {
    return out;
  }
  for (const [name, value] of Object.entries(rawHeaders)) {
    if (value === undefined || value === null) {
      continue;
    }
    const lower = name.toLowerCase();
    if (HOP_BY_HOP.has(lower)) {
      continue;
    }
    out[lower] = Array.isArray(value) ? value.join(", ") : String(value);
  }
  return out;
}

export function requestContextMiddleware(req: Request, _res: Response, next: NextFunction): void {
  const ctx: RequestContext = {
    headers: pickForwardableHeaders(req.headers),
    folderInfoCache: new Map(),
    fileInfoCache: new Map(),
  };
  als.run(ctx, () => next());
}

export function getForwardedHeaders(): ForwardedHeaders {
  return als.getStore()?.headers ?? {};
}

// Opt the current request into forwarding the client headers down to the
// provider (see RequestContext.forwardHeadersToProvider). Set by the
// chat-stream handlers; read when the provider profile is resolved.
export function markForwardHeadersToProvider(): void {
  const store = als.getStore();
  if (store) {
    store.forwardHeadersToProvider = true;
  }
}

export function shouldForwardHeadersToProvider(): boolean {
  return als.getStore()?.forwardHeadersToProvider === true;
}

// Remember the form id resolved from the current message's attachments so a
// same-request tool call (whose `ToolsAdapter.callTool` signature carries no
// attachment refs) still targets the right form. Request-scoped: dies with
// the request, never visible to other users or threads.
export function setResolvedFormId(formId: number): void {
  const store = als.getStore();
  if (store) {
    store.resolvedFormId = formId;
  }
}

export function getResolvedFormId(): number | undefined {
  return als.getStore()?.resolvedFormId;
}

// The attachment id resolvedFormId came from — passed to the tool context to key
// the per-attachment analyze intent.
export function setResolvedAttachmentId(attachmentId: string): void {
  const store = als.getStore();
  if (store) {
    store.resolvedAttachmentId = attachmentId;
  }
}

export function getResolvedAttachmentId(): string | undefined {
  return als.getStore()?.resolvedAttachmentId;
}

// Entry ids of the forms the current save-files-many attaches for analysis (the
// client's per-file `analyzeOnly`). Stashed here because the engine's fixed
// `createMany(entryIds)` signature can't carry them, and createMany runs in the
// same request.
export function setAnalyzeEntryIds(entryIds: string[]): void {
  const store = als.getStore();
  if (store) {
    store.analyzeEntryIds = entryIds;
  }
}

export function getAnalyzeEntryIds(): string[] {
  return als.getStore()?.analyzeEntryIds ?? [];
}

// The profile the current chat round runs on (see RequestContext.roundProfileId).
// Set by the send handlers once the effective profileId is known; read by the
// document agent tool, which runs the agent on the same model as the chat.
export function setRoundProfileId(profileId: string | undefined): void {
  const store = als.getStore();
  if (store && typeof profileId === "string" && profileId.length > 0) {
    store.roundProfileId = profileId;
  }
}

export function getRoundProfileId(): string | undefined {
  return als.getStore()?.roundProfileId;
}

// The thread the current chat round runs in (see RequestContext.roundThreadId).
// Set by the send handlers for an existing thread and by the threads storage
// when the round creates one; the first value stays.
export function setRoundThreadId(threadId: string | undefined): void {
  const store = als.getStore();
  if (
    store &&
    store.roundThreadId === undefined &&
    typeof threadId === "string" &&
    threadId.length > 0
  ) {
    store.roundThreadId = threadId;
  }
}

export function getRoundThreadId(): string | undefined {
  return als.getStore()?.roundThreadId;
}

// The signal of the current chat round: fired when the client goes away before the reply ended
// (see `responseAbortSignal` of aiController.ts). A tool that works for minutes reads it to stop
// with the reply; a tool call itself is handed none. The first value stays.
export function setRoundSignal(signal: AbortSignal): void {
  const store = als.getStore();
  if (store && store.roundSignal === undefined) {
    store.roundSignal = signal;
  }
}

export function getRoundSignal(): AbortSignal | undefined {
  return als.getStore()?.roundSignal;
}

// Attachment ref ids of the current user message (see RequestContext.roundAttachmentIds).
export function setRoundAttachmentIds(ids: string[]): void {
  const store = als.getStore();
  if (store) {
    store.roundAttachmentIds = ids;
  }
}

export function getRoundAttachmentIds(): string[] {
  return als.getStore()?.roundAttachmentIds ?? [];
}

// Adds ids to the attachments of the current round, once each, from wherever it is called later:
// the context is the one current when the recorder was made. The round's queue records with it the
// attachments of the queued messages the engine reads, which become turns of the round. Without a
// request context the recorder does nothing.
export function roundAttachmentRecorder(): (ids: readonly string[]) => void {
  const store = als.getStore();
  return (ids) => {
    if (!store) {
      return;
    }
    const current = store.roundAttachmentIds ?? [];
    const added = ids.filter((id, index) => !current.includes(id) && ids.indexOf(id) === index);
    if (added.length > 0) {
      store.roundAttachmentIds = [...current, ...added];
    }
  };
}

// Names of the custom MCP servers resolved for the current round's scope.
// Set by the custom-tools resolver (app/tools/customTools.ts) whenever it
// runs; read by the engine's `systemServerTypes` callback, which is
// synchronous and therefore cannot resolve the registry itself. The send
// handlers prime the resolver before calling the engine so the value is
// present when the callback fires. Request-scoped: dies with the request.
export function setCustomServerNames(names: string[]): void {
  const store = als.getStore();
  if (store) {
    store.customServerNames = names;
  }
}

export function getCustomServerNames(): string[] {
  return als.getStore()?.customServerNames ?? [];
}

// The knowledge rooms the round searches (see RequestContext.knowledgeRoomIds).
// Taken off `actionArgs.knowledgeRooms` when the request comes in, read when
// the tool context for `tools/list` and `tools/call` is built.
export function setKnowledgeRoomIds(roomIds: number[]): void {
  const store = als.getStore();
  if (store) {
    store.knowledgeRoomIds = roomIds;
  }
}

export function getKnowledgeRoomIds(): number[] {
  return als.getStore()?.knowledgeRoomIds ?? [];
}

// Per-request folder-info memoization store (see RequestContext). Undefined
// outside a request context, where callers fall back to a direct fetch.
export function getFolderInfoCache():
  Map<string, Promise<DocspaceFolderInfo | undefined>> | undefined {
  return als.getStore()?.folderInfoCache;
}

export function getFileInfoCache(): Map<string, Promise<DocspaceFileInfo | undefined>> | undefined {
  return als.getStore()?.fileInfoCache;
}

export function setPluginScope(scope: PluginInstallScope | "unknown"): void {
  const store = als.getStore();
  if (store) {
    store.pluginScope = scope;
  }
}

export function getPluginScope(): PluginInstallScope | "unknown" | undefined {
  return als.getStore()?.pluginScope;
}

// The round is bound to an AI project (see RequestContext.aiProjectRound). Set by
// `applyAiProjectChatContext`, which every route that runs a round or resumes one calls first.
export function markAiProjectRound(): void {
  const store = als.getStore();
  if (store) {
    store.aiProjectRound = true;
  }
}

export function isAiProjectRound(): boolean {
  return als.getStore()?.aiProjectRound === true;
}

// The entry the current round is attributed to (see RequestContext.sourceMeta).
// Set by `primeSourceMeta` before the engine runs; read back by the engines'
// `resolveSource` dep, which the library carries into every request of the
// round — streaming chat, tool-call resume rounds, one-shot actions, title
// generation, web search. Passing
// `undefined` clears a value left by an earlier resolution in the same request.
export function setSourceMeta(source: SourceMeta | undefined): void {
  const store = als.getStore();
  if (store) {
    store.sourceMeta = source;
  }
}

export function getSourceMeta(): SourceMeta | undefined {
  return als.getStore()?.sourceMeta;
}

// The round's aggregate read (see RequestContext.chatContext). Set once by the
// send handlers after `GET internal/ai/chat-context`; read by every storage
// read method. Undefined outside a request context and on non-round routes.
export function setChatContextSnapshot(snapshot: ChatContextSnapshot | undefined): void {
  const store = als.getStore();
  if (store) {
    store.chatContext = snapshot;
  }
}

export function getChatContextSnapshot(): ChatContextSnapshot | undefined {
  return als.getStore()?.chatContext;
}

// Per-request count of GET requests that reached the AI service. With a
// primed snapshot a round should end at exactly one (the aggregate itself);
// anything above is a read the snapshot does not cover yet.
export function countUpstreamRead(): void {
  const store = als.getStore();
  if (store) {
    store.upstreamReads = (store.upstreamReads ?? 0) + 1;
  }
}

export function getUpstreamReadCount(): number {
  return als.getStore()?.upstreamReads ?? 0;
}

export function countUpstreamCall(method: string): void {
  const store = als.getStore();
  if (store) {
    const calls = (store.upstreamCalls ??= {});
    calls[method] = (calls[method] ?? 0) + 1;
  }
}

export function getUpstreamCalls(): Record<string, number> {
  return als.getStore()?.upstreamCalls ?? {};
}

export function countFilesApiRead(): void {
  const store = als.getStore();
  if (store) {
    store.filesApiReads = (store.filesApiReads ?? 0) + 1;
  }
}

export function getFilesApiReadCount(): number {
  return als.getStore()?.filesApiReads ?? 0;
}

export function noteChatContextMiss(label: string): void {
  const store = als.getStore();
  if (store) {
    (store.chatContextMisses ??= []).push(label);
  }
}

export function getChatContextMisses(): string[] {
  return als.getStore()?.chatContextMisses ?? [];
}
