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

import { ThreadsEngine, ActionType } from "@onlyoffice/ai-chat/core";
import { resolveOrNull } from "./assignmentsController.js";
import type {
  Profile,
  OpenOrCreateInput,
  MessagesCursor,
  MessagesDirection,
  ThreadsCursor,
} from "@onlyoffice/ai-chat/core";
import type { ThreadMessageLike } from "@assistant-ui/react";
import { storage } from "../storage/index.js";
import {
  asyncHandler,
  unpackPositional,
  attachmentLimitError,
  invalidMessageError,
} from "./_helpers.js";
import { asString, parseInteger, isObject, getString } from "../narrow.js";
import { assertEntityAccessible, primeSourceMeta } from "../storage/docspaceFilesApi.js";
import { getSourceMeta, markForwardHeadersToProvider } from "../requestContext.js";
import { assertModelCallAccess } from "../storage/modelCallAccess.js";
import { readAiProjectChatContext } from "../storage/aiProjectChatContext.js";
import { readStoredProfile, resolveStoredProfile } from "./storedProfile.js";
import { clientFault } from "../httpErrors.js";
import { assertAiAccess } from "./aiAccess.js";

// A profile id as the AI service binds it: `TouchThreadRequestDto.ProfileId` is a `Guid?` read by
// System.Text.Json, which takes the hyphenated 36-character form alone. Braces, parentheses and
// the form without hyphens are a 400 there.
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

// `cursor` arrives JSON-stringified in the query (see the route table in
// the library: DEFAULT_THREADS_ROUTES.readMessages). Malformed or alien
// values degrade to `undefined` — an unpaginated read — rather than 400,
// matching the storage contract's "may ignore pagination" latitude.
function parseMessagesCursor(raw: unknown): MessagesCursor | undefined {
  if (typeof raw !== "string" || raw.length === 0) {
    return undefined;
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    // not JSON
    return undefined;
  }
  if (!isObject(parsed)) {
    return undefined;
  }
  const id = getString(parsed, "id");
  if (id === undefined) {
    return undefined;
  }
  return { id, createdAt: cursorCreatedAt(parsed["createdAt"]) };
}

// The storage sends `createdAt` as an ISO string, and also takes the epoch
// milliseconds a message stored before this service sent ISO strings still
// carries (`toWireCursor` in messagesStorage.ts). Anything else is no
// position, which the storage reads as an unpaginated read.
function cursorCreatedAt(value: unknown): string | null {
  if (typeof value === "string") {
    return value;
  }
  if (typeof value !== "number") {
    return null;
  }
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

// Only an explicit `desc` turns the read around; anything else — absent,
// misspelled, an array of repeated params — reads forward, which is the
// behavior every caller had before the parameter existed.
function parseDirection(raw: unknown): MessagesDirection | undefined {
  return asString(raw) === "desc" ? "desc" : undefined;
}

function parseThreadsCursor(raw: unknown): ThreadsCursor | undefined {
  if (typeof raw !== "string" || raw.length === 0) {
    return undefined;
  }
  try {
    const parsed: unknown = JSON.parse(raw);
    if (!isObject(parsed)) {
      return undefined;
    }
    const id = getString(parsed, "id") ?? getString(parsed, "threadId");
    const lastEditDate = parsed["lastEditDate"];
    if (id !== undefined && (typeof lastEditDate === "number" || lastEditDate === null)) {
      return { lastEditDate, threadId: id, id };
    }
  } catch {
    // fall through — not JSON
  }
  return undefined;
}

// `resolveSource` reads the entry `primeSourceMeta` resolved into the request
// context, so the title request carries the same `metadata` a chat round
// sends (see aiController).
const engine = new ThreadsEngine({ storage, resolveSource: () => getSourceMeta() });

interface CreateBody {
  title: string;
  profileId?: string;
  entityId?: string;
}

// Gate for creating a thread (review #6, Bug 82719). Two requirements:
//  1. If an `entityId` is supplied it must reference a folder the caller can
//     access — a missing folder surfaces as 404, a no-access response as 403
//     (see `assertEntityAccessible`). The client sends one only inside an AI
//     project (the project id), and the thread then belongs to that project;
//     any other accessible folder is allowed BY DESIGN (Bug 82719 reopen
//     decision): outside a project threads are one list per user, so
//     `HttpThreadsStorage` binds the thread to no folder instead of rejecting
//     the id. An absent entityId is the ordinary case.
//  2. A live profile must be resolvable — an explicit `profileId` that exists,
//     or the `Chat` assignment for the scope — otherwise there is no model to
//     run the thread against, so reject with 404.
// Answers the profile id the thread must be stored with: inside an AI project
// it is the project's model, whatever the caller sent (Bug 82915 — a foreign
// profileId is ignored, as the round would be pinned to the project model
// anyway); `undefined` elsewhere, where the caller's profile stands.
export async function assertThreadCreatable(
  entityId: string | undefined,
  profileId: string | undefined,
): Promise<string | undefined> {
  await assertEntityAccessible(entityId);
  // Inside an AI project only its owner, Project managers and Members may
  // chat; the project's model is what the round will use.
  const project = await readAiProjectChatContext(entityId);
  if (project) {
    if (!project.canChat) {
      throw clientFault(403, "You cannot chat in this AI project");
    }
    if (project.profileAvailable && project.effectiveProfileId) {
      return project.effectiveProfileId;
    }
    throw clientFault(409, "The model of this AI project is not available");
  }
  // A malformed profileId makes the C# lookup fail with 400; treat that the
  // same as "no such profile" and fall through to the scope-assignment
  // resolution instead of relaying an opaque error (Bug 83045). A lookup
  // that fails any other way is the service failing, and is passed on.
  if (profileId && (await readStoredProfile(profileId))) {
    return undefined;
  }
  // A chat slot whose profile is gone is no profile, not a server failure.
  const resolved = await resolveOrNull(ActionType.Chat, entityId);
  if (resolved?.profile) {
    return undefined;
  }
  throw clientFault(404, "no AI profile is available for this thread");
}

type ThreadMessageInput = Omit<ThreadMessageLike, "id" | "createdAt">;

// The title the engine gives a thread whose generated title came back empty.
const UNTITLED_THREAD = "New chat";

// A message the storage keeps verbatim: an object with a known role and
// something to store (`invalidMessageError`). Its parts are the widget's
// and are stored as they came.
function isMessageInput(message: unknown): message is ThreadMessageInput {
  return invalidMessageError(message) === null;
}

interface AppendUserMessageBody {
  threadId: string;
  message: ThreadMessageInput;
  profileId?: string;
}

interface TouchBody {
  threadId: string;
  profileId?: string;
}

interface RenameBody {
  threadId: string;
  title: string;
}

interface RegenerateTitleBody {
  threadId: string;
  profile: Profile;
}

interface UpdateMessageBody {
  messageId: string;
  message: ThreadMessageInput;
}

export const threadsController = {
  create: asyncHandler<CreateBody>(async (req, res) => {
    await assertAiAccess();
    const pinned = await assertThreadCreatable(req.body?.entityId, req.body?.profileId);
    const thread = await engine.create(pinned ? { ...req.body, profileId: pinned } : req.body);
    res.json(thread);
  }),

  openOrCreate: asyncHandler<OpenOrCreateInput>(async (req, res) => {
    await assertAiAccess();
    // Thread creation requires a profile and, when scoped, an accessible entity
    // (review #6, Bug 82826). openOrCreate carries the resolved `profile`
    // object directly, so a missing/non-object profile means there is no model
    // to run the thread against → 404 (this also avoids the engine TypeError
    // that previously collapsed to a 500). A supplied entityId must be
    // reachable; the thread belongs to it only when it is an AI project and
    // is global otherwise (see `assertThreadCreatable` for the Bug 82719
    // design decision).
    const body = req.body;
    if (!isObject(body) || !isObject(body.profile)) {
      res.status(404).json({
        error: "an AI profile is required to open or create a thread",
      });
      return;
    }
    // A first message that is sent must be a message: the engine reads its
    // role and content for the title, and anything else died there as a 500
    // (Bug 82826). Checked before anything is primed.
    const creating = !getString(body, "threadId");
    const firstMessage = body["firstMessage"];
    const hasFirstMessage = firstMessage !== undefined && firstMessage !== null;
    if (creating && hasFirstMessage) {
      const messageError = invalidMessageError(firstMessage);
      if (messageError) {
        res.status(400).json({ error: `firstMessage: ${messageError}` });
        return;
      }
    }
    await assertEntityAccessible(getString(body, "entityId"));
    // Creating generates the title through the provider. For an `onlyoffice`
    // gateway profile that call needs the caller's forwarded auth headers,
    // which the profile picks up only when marked before it is resolved;
    // without them the gateway refused the title request and the route
    // answered 500 (Bug 82826). Mirrors the aiController round handlers.
    // Opening a thread that exists only reads; a new one gets its title from
    // the provider before anything is stored, so the scope is asked here.
    if (creating) {
      await assertModelCallAccess();
    }
    markForwardHeadersToProvider();
    // The title generated on create must reach the provider with the same
    // source metadata a chat round sends. Resolved server-side into the
    // request context, where the engine's `resolveSource` reads it (mirrors
    // withSourceMetadata in aiController); a client-supplied
    // `entityMeta.source` is ignored — type and title come from the Files API
    // under the caller's credentials, so a client cannot claim someone else's
    // entry.
    await primeSourceMeta(getString(body, "entityId"));
    // Only the id of the sent profile is trusted (see storedProfile.ts).
    let profile = await resolveStoredProfile(body.profile);
    let profileId = getString(body, "profileId");
    // Without a threadId this creates a thread, so it is gated as
    // threads/create is: inside an AI project only those who may chat in it
    // get one, only while its model is available, and on that model (the
    // title included), whatever profile was sent (Bug 82915). Opening a
    // thread that exists is left to the storage, which answers the caller's
    // own threads.
    if (creating) {
      const pinned = await assertThreadCreatable(getString(body, "entityId"), profile.id);
      if (pinned) {
        if (pinned !== profile.id) {
          profile = await resolveStoredProfile({ id: pinned });
        }
        profileId = pinned;
      }
    }
    // Without a first message there is nothing to title the thread from: it
    // is created empty under the engine's own fallback title, as the engine
    // names a thread whose title came back empty (deviation A23, Bug 82826).
    if (creating && !hasFirstMessage) {
      const created = await engine.create({
        title: UNTITLED_THREAD,
        entityId: getString(body, "entityId"),
        ...(profileId === undefined ? {} : { profileId }),
      });
      res.json({ threadId: created.threadId, title: UNTITLED_THREAD, priorMessages: [] });
      return;
    }
    const result = await engine.openOrCreate({
      ...(body as OpenOrCreateInput),
      profile,
      ...(profileId === undefined ? {} : { profileId }),
    });
    res.json(result);
  }),

  appendUserMessage: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3): a guest or a portal with AI
    // off gets 403 for any body.
    await assertAiAccess();
    const args = unpackPositional(req.body, ["threadId", "message", "profileId"] as const);
    if (typeof args.threadId !== "string" || args.threadId.length === 0) {
      res.status(400).json({ error: "threadId required" });
      return;
    }
    // The storage keeps the message verbatim, so an empty text or a foreign
    // role used to be stored and served back as a user message (Bugs 84409,
    // 84410). The route stores user messages only: the engine appends the
    // other roles in-process, nothing sends them here.
    const message = args.message;
    if (!isMessageInput(message)) {
      res.status(400).json({ error: invalidMessageError(message) });
      return;
    }
    if (message.role !== "user") {
      res.status(400).json({ error: "append-user-message stores user messages only" });
      return;
    }
    // Enforce the composer's per-kind attachment cap server-side — the UI
    // cannot exceed it, so only a direct API call can (Bug 82894).
    const limitError = attachmentLimitError(message);
    if (limitError) {
      res.status(400).json({ error: limitError });
      return;
    }
    // The engine stores the message and binds the profile to the thread side by side, and the
    // AI service refuses the binding for a profile id that is no UUID (400) and for one no
    // profile carries (404, ThreadStorageService.TouchAsync reads the profile): both are checked
    // here, or the message is stored while the caller is told 4xx. A profile deleted between this
    // read and the binding still ends that way. `null` and "" stay what they were: no profile sent.
    const sentProfileId: unknown = args.profileId;
    if (sentProfileId !== undefined && sentProfileId !== null && sentProfileId !== "") {
      if (typeof sentProfileId !== "string" || !UUID.test(sentProfileId)) {
        res.status(400).json({ error: "profileId must be the id of a profile (a UUID)" });
        return;
      }
      if (!(await readStoredProfile(sentProfileId))) {
        res.status(404).json({ error: "the AI profile does not exist" });
        return;
      }
    }
    const messageId = await engine.appendUserMessage(
      args.threadId,
      message,
      args.profileId as string | undefined,
    );
    res.json({ messageId });
  }),

  touch: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const args = unpackPositional(req.body, ["threadId", "profileId"] as const);
    // Without a thread id the storage would touch `/threads/undefined`.
    if (typeof args.threadId !== "string" || args.threadId.length === 0) {
      res.status(400).json({ error: "threadId is required" });
      return;
    }
    await engine.touch(args.threadId, args.profileId as string | undefined);
    res.json({ success: true });
  }),

  rename: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const args = unpackPositional(req.body, ["threadId", "title"] as const);
    // Same title rules as threads/create: a missing/null/empty/whitespace
    // title is a 400, never a silent success — rename used to accept all of
    // those and blank the stored name, a state create can't produce
    // (Bug 83094).
    if (typeof args.threadId !== "string" || args.threadId.length === 0) {
      res.status(400).json({ error: "threadId required" });
      return;
    }
    if (typeof args.title !== "string" || args.title.trim().length === 0) {
      res.status(400).json({
        error: "title is required and must be a non-empty string",
      });
      return;
    }
    await engine.rename(args.threadId, args.title);
    res.json({ success: true });
  }),

  delete: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const { threadId } = unpackPositional(req.body, ["threadId"] as const);
    const idStr = typeof threadId === "string" ? threadId : asString(req.query["threadId"]);
    if (!idStr) {
      res.status(400).json({ error: "threadId required" });
      return;
    }
    // The storage layer deliberately swallows the C# 404 (idempotent delete
    // for engine cascades), so without this check deleting a nonexistent or
    // already-deleted thread reported success — unlike rename/clear-messages
    // on the same ids (Bug 83095). Verify existence at the HTTP boundary.
    if ((await storage.threads.readById(idStr)) === null) {
      res.status(404).json({ error: "thread not found" });
      return;
    }
    await engine.delete(idStr);
    res.json({ success: true });
  }),

  clearMessages: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const { threadId } = unpackPositional(req.body, ["threadId"] as const);
    const idStr = typeof threadId === "string" ? threadId : asString(req.query["threadId"]);
    if (!idStr) {
      res.status(400).json({ error: "threadId required" });
      return;
    }
    await engine.clearMessages(idStr);
    res.json({ success: true });
  }),

  regenerateTitle: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const args = unpackPositional(req.body, ["threadId", "profile", "entityMeta"] as const);
    // The engine dereferences `profile` (and needs a real threadId); a missing
    // profile makes it throw a TypeError → 500 (Bug 82828). Validate both up
    // front and return a clean 400.
    if (
      typeof args.threadId !== "string" ||
      args.threadId.length === 0 ||
      !isObject(args.profile)
    ) {
      res.status(400).json({
        error: "threadId (string) and profile (object) are required",
      });
      return;
    }
    // Optional third element (lib 0.5.64): the entity the title request runs
    // for. The Thread DTO does not echo its entityId back, so the body is the
    // only scope source here — but only the id is taken as a hint; the source
    // itself is re-resolved server-side under the caller's credentials into
    // the request context, where the engine's `resolveSource` reads it.
    const entityIdHint = isObject(args.entityMeta)
      ? getString(args.entityMeta, "entityId")
      : undefined;
    await primeSourceMeta(entityIdHint);
    // The title request goes to the provider: an `onlyoffice` gateway profile
    // needs the caller's forwarded auth headers, marked before the profile is
    // resolved below, or the gateway refuses it and the route answers 500
    // (Bug 82828, the same cause as Bug 82826).
    await assertModelCallAccess();
    markForwardHeadersToProvider();
    // Only the id of the sent profile is trusted (see storedProfile.ts).
    const profile = await resolveStoredProfile(args.profile);
    const title = await engine.regenerateTitle(args.threadId, profile);
    res.json({ title });
  }),

  list: asyncHandler(async (req, res) => {
    // The access gate before the query: the storage reads the folder named by `entityId` from
    // the Files API ahead of its first call to the AI service (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const entityId = asString(req.query["entityId"]);
    // A `count` that is not a whole integer ("20abc", "1.5") is left out like an
    // absent one, so the service applies its own page size; its bounds are the
    // AI service's (Range(1, 1000), 400 outside them).
    const count = parseInteger(req.query["count"]);
    const cursor = parseThreadsCursor(req.query["cursor"]);
    const query = asString(req.query["query"]);
    const threads = await engine.list(entityId, count, cursor, query);
    res.json(threads);
  }),

  readMessages: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const threadId = asString(req.query["threadId"]);
    // Used to answer 200 with an empty list, which hid a forgotten ID
    // behind "no messages yet" (Bug 84408).
    if (!threadId) {
      res.status(400).json({ error: "threadId required" });
      return;
    }
    // Read as in `list`.
    const count = parseInteger(req.query["count"]);
    const cursor = parseMessagesCursor(req.query["cursor"]);
    const direction = parseDirection(req.query["direction"]);
    const messages = await engine.readMessages(threadId, count, cursor, direction);
    res.json(messages);
  }),

  getById: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const threadId = asString(req.query["threadId"]);
    if (!threadId) {
      res.status(400).json({ error: "threadId required" });
      return;
    }
    const thread = await engine.getById(threadId);
    // Storage returns null for a missing thread; without this guard the handler
    // answers 200 with a null body for a nonexistent threadId (Bug 82718).
    if (thread === null) {
      res.status(404).json({ error: "thread not found" });
      return;
    }
    res.json(thread);
  }),

  getMessageById: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const messageId = asString(req.query["messageId"]);
    if (!messageId) {
      res.status(400).json({ error: "messageId required" });
      return;
    }
    const message = await engine.getMessageById(messageId);
    // Storage folds the AI service's 404 into null; without this guard an
    // unknown or deleted ID answered 200 with a null body (Bug 84411).
    if (message === null) {
      res.status(404).json({ error: "message not found" });
      return;
    }
    res.json(message);
  }),

  updateMessage: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const args = unpackPositional(req.body, ["messageId", "message"] as const);
    if (typeof args.messageId !== "string" || args.messageId.length === 0) {
      res.status(400).json({ error: "messageId required" });
      return;
    }
    // The replacement is stored verbatim, so an empty one used to wipe the
    // message (Bug 84412). The role is pinned to the stored one rather than
    // to `user`: the widget rewrites assistant messages through this route
    // when it cancels a client-side tool call (Bug 84413).
    const message = args.message;
    if (!isMessageInput(message)) {
      res.status(400).json({ error: invalidMessageError(message) });
      return;
    }
    const stored = await storage.messages.readById(args.messageId);
    if (stored === null) {
      res.status(404).json({ error: "message not found" });
      return;
    }
    if (message.role !== stored.role) {
      res.status(400).json({ error: "the role of a stored message cannot be changed" });
      return;
    }
    await engine.updateMessage(args.messageId, message);
    res.json({ success: true });
  }),

  deleteMessage: asyncHandler(async (req, res) => {
    // The access gate before the body (ts-ai-failure-paths.md §3).
    await assertAiAccess();
    const { messageId } = unpackPositional(req.body, ["messageId"] as const);
    const idStr = typeof messageId === "string" ? messageId : asString(req.query["messageId"]);
    if (!idStr) {
      res.status(400).json({ error: "messageId required" });
      return;
    }
    await engine.deleteMessage(idStr);
    res.json({ success: true });
  }),
};
