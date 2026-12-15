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

// The messages a user queues while a reply of theirs runs. A client sends the queue as it
// stands when a round's request leaves (`queuedMessages`) and, with a `queueId`, every message
// queued after that to `POST ai/queue-messages`. The engine reads the queue where a user turn can
// go into the reply: right after a send has stored the round's user message, and once every tool
// call of an answer has its result. It stores what it has not stored yet there, so the message is
// answered in the reply instead of after it: the `queuedMessages` of a send, and a message taken
// before that first read, right after the round's user message; a message taken later, after the
// next tool result. A message taken after the last read (the answer ends without a tool call,
// pauses for approval or is stopped) is not stored. `roundQueue.engine.test.ts` runs the real
// engine on each case.
//
// The round runs inside the request that streams it, so what a later request adds lives in
// this process's memory for as long as that request is open. A request that reaches another
// process of the service finds no round and answers 409, and the message stays the caller's.

import { createHash } from "crypto";
import type { Request, Response } from "express";
import logger from "../log.js";
import { badRequest, clientFault } from "../httpErrors.js";
import { isObject, readProp } from "../narrow.js";
import type { JsonObject } from "../narrow.js";
import { roundAttachmentRecorder } from "../requestContext.js";
import { extractAttachmentRefIds } from "../tools/httpToolsAdapter.js";
import { assertAiAccess } from "./aiAccess.js";
import { asyncHandler, attachmentLimitError, hasPromptContent } from "./_helpers.js";

/** The most messages one request may carry in `queuedMessages` or `messages`. */
export const QUEUED_MESSAGES_PER_REQUEST = 20;

/**
 * The most messages a round takes from `ai/queue-messages`, the `queuedMessages` of its own
 * request not counted: it bounds the memory one open round can hold.
 */
export const QUEUED_MESSAGES_PER_ROUND = 50;

/**
 * The most bytes of JSON a round takes from `ai/queue-messages`, counted as the messages are
 * serialized, the `queuedMessages` of its own request not counted: with
 * `QUEUED_ROUNDS_PER_CALLER` it bounds what one caller's open rounds hold, at most 4 MiB.
 */
export const QUEUED_BYTES_PER_ROUND = 512 * 1024;

/**
 * The most rounds of one caller that hold a live queue at once in this process. A further round
 * runs without one, so `ai/queue-messages` answers it 409 as for a round of another process.
 */
export const QUEUED_ROUNDS_PER_CALLER = 8;

/** A client id: of a queue, or of a queued message. */
const CLIENT_ID = /^[A-Za-z0-9_-]{1,64}$/;

interface RoundQueue {
  /** The messages taken from `ai/queue-messages`, in the order they came. */
  readonly messages: JsonObject[];
  /** The ids of the snapshot and of `messages`: a message sent twice to this round is taken once. */
  readonly ids: Set<string>;
  /** The bytes of JSON of `messages`, held against `QUEUED_BYTES_PER_ROUND`. */
  bytes: number;
}

// The open rounds of this process by caller and queue id. An entry lives as long as the
// response of its round: it is added once every check of the round's request has passed, right
// before the engine runs the round, never for a response already closed, and removed when the
// response closes, so the map holds no more entries than the process has open round requests,
// and no more than `QUEUED_ROUNDS_PER_CALLER` of one caller. The caller part of the key keeps one
// user's request away from another's round whatever queue id it names.
const rounds = new Map<string, RoundQueue>();

/** How many entries of `rounds` each caller holds; a caller with none has no entry. */
const openPerCaller = new Map<string, number>();

/** What of a request names its caller: any handler's request, whatever body it is typed with. */
type CallerRequest = Pick<Request, "headers">;

// The caller as the portal sees them: the portal's host and the credentials the request
// carries, hashed so that no credential stays in memory. Both requests of one browser carry
// the same session cookie; an API caller sends the same `Authorization` header.
function callerOf(req: CallerRequest): string {
  const authKey = readProp(readProp(req, "cookies"), "asc_auth_key");
  return createHash("sha256")
    .update(req.headers.host ?? "")
    .update("\n")
    .update(typeof authKey === "string" ? authKey : "")
    .update("\n")
    .update(req.headers.authorization ?? "")
    .digest("hex");
}

function keyOf(caller: string, queueId: string): string {
  return `${caller}:${queueId}`;
}

/**
 * Why a list of queued messages is refused, or `null`. Each message is judged as the round's
 * own `userMessage` is: it needs text or an attachment and stays within the attachment limit.
 * It needs a client id as well: the engine takes a message it has stored by that id and skips
 * a message without one.
 */
export function queuedMessagesError(value: unknown, field: string): string | null {
  if (value === undefined || value === null) {
    return null;
  }
  if (!Array.isArray(value)) {
    return `${field} must be an array`;
  }
  if (value.length > QUEUED_MESSAGES_PER_REQUEST) {
    return `${field} may carry at most ${QUEUED_MESSAGES_PER_REQUEST} messages`;
  }
  for (const [index, message] of value.entries()) {
    const id = isObject(message) ? message["id"] : undefined;
    if (typeof id !== "string" || !CLIENT_ID.test(id)) {
      return `${field}[${index}].id must be a string of 1 to 64 letters, digits, "-" or "_"`;
    }
    if (!hasPromptContent(message)) {
      return `${field}[${index}] must contain non-empty text content or an attachment`;
    }
    const limitError = attachmentLimitError(message);
    if (limitError) {
      return `${field}[${index}]: ${limitError}`;
    }
  }
  return null;
}

/** Why the `queueId` of a round's body is refused, or `null`; an absent one is not. */
export function queueIdError(body: unknown): string | null {
  const value = isObject(body) ? body["queueId"] : undefined;
  if (value === undefined || value === null) {
    return null;
  }
  return typeof value === "string" && CLIENT_ID.test(value)
    ? null
    : 'queueId must be a string of 1 to 64 letters, digits, "-" or "_"';
}

/** Why the queue fields of a round's body are refused, or `null`. */
export function roundQueueError(body: unknown): string | null {
  return (
    queueIdError(body) ??
    queuedMessagesError(isObject(body) ? body["queuedMessages"] : undefined, "queuedMessages")
  );
}

/** How many rounds of this process hold a live queue: what the tests check is let go. */
export function openRoundCount(): number {
  return rounds.size;
}

/** The size of a message as a round holds it: its JSON, in bytes. */
function sizeOf(message: JsonObject): number {
  return Buffer.byteLength(JSON.stringify(message));
}

/** Hands the engine the round's live queue in place of the snapshot its body carries. */
export type RoundQueueFeed = <T extends object>(engineBody: T) => T;

const asSent: RoundQueueFeed = (engineBody) => engineBody;

/** The engine method a round's request runs. */
export type RoundRoute = "sendWithStream" | "approveToolCall" | "denyToolCall";

// Whether the engine runs the round bare, and so reads no queue in it, decided as each engine
// method decides it: a send by `bare === true` or a `seedCall`, an approve by any truthy `bare`
// (`if (input.bare)`), a deny never (it has no bare mode). A test of its own would open a queue
// whose messages the engine never reads, or refuse one it would read.
function runsBare(route: RoundRoute, body: JsonObject): boolean {
  switch (route) {
    case "sendWithStream":
      return body["bare"] === true || body["seedCall"] !== undefined;
    case "approveToolCall":
      return Boolean(body["bare"]);
    case "denyToolCall":
      return false;
  }
}

/**
 * Opens the queue of a round whose body names a `queueId`, and returns what hands it to the
 * engine: until `res` closes, the messages `ai/queue-messages` takes for the round are read
 * after the snapshot the body carries, and the attachments of each message the engine reads join
 * the round's (`roundAttachmentRecorder`). Called once every check this service makes of the
 * round's request has passed, right before the engine runs the round, so that none of them
 * refuses a round whose queue has taken a message; the engine's own refusal of a tool-call
 * decision still comes after it, before the stream's first event, and leaves what was taken
 * unstored, as an answer without a tool call does. Throws 409 when a round of the caller
 * still holds that `queueId`: a message the caller queues for one of them could reach the other.
 * The body goes to the engine as it came when it names no `queueId`, when the engine runs the
 * round bare (`runsBare`), when the client has gone already (its `close` has been emitted then,
 * and a listener added now would never release the entry), or when the caller already holds
 * `QUEUED_ROUNDS_PER_CALLER` rounds.
 */
export function openRoundQueue(
  req: CallerRequest,
  res: Response,
  body: unknown,
  route: RoundRoute,
): RoundQueueFeed {
  if (!isObject(body) || typeof body["queueId"] !== "string") {
    return asSent;
  }
  if (runsBare(route, body)) {
    return asSent;
  }
  if (res.destroyed || res.writableEnded) {
    return asSent;
  }
  const caller = callerOf(req);
  const key = keyOf(caller, body["queueId"]);
  if (rounds.has(key)) {
    throw clientFault(409, "a reply of this queueId is already running");
  }
  const open = openPerCaller.get(caller) ?? 0;
  if (open >= QUEUED_ROUNDS_PER_CALLER) {
    logger.info(`round queue: the caller holds ${open} open rounds; this round opens no queue`);
    return asSent;
  }
  const sent = body["queuedMessages"];
  const snapshot: JsonObject[] = Array.isArray(sent) ? sent.filter(isObject) : [];
  const queue: RoundQueue = {
    messages: [],
    ids: new Set(snapshot.map((message) => String(message["id"]))),
    bytes: 0,
  };
  const recordAttachments = roundAttachmentRecorder();
  rounds.set(key, queue);
  openPerCaller.set(caller, open + 1);
  // `close` comes on a normal end, on a refusal answered before the stream and on a client that
  // goes away while the listener is on; `finish` is listened to as well, so that the entry goes
  // with the last byte even where `close` comes late.
  const release = (): void => {
    if (rounds.get(key) === queue) {
      rounds.delete(key);
      const left = (openPerCaller.get(caller) ?? 1) - 1;
      if (left > 0) {
        openPerCaller.set(caller, left);
      } else {
        openPerCaller.delete(caller);
      }
    }
  };
  res.once("finish", release);
  res.once("close", release);
  // The engine reads the queue where it stores the messages it has not stored yet
  // (`roundQueue.engine.test.ts`), so the document agent is handed the attachments of the turns
  // the round answers.
  return (engineBody) =>
    Object.assign({}, engineBody, {
      queuedMessages: (): JsonObject[] => {
        const read = [...snapshot, ...queue.messages];
        recordAttachments(read.flatMap(extractAttachmentRefIds));
        return read;
      },
    });
}

export const roundQueueController = {
  queueMessages: asyncHandler(async (req, res) => {
    // The gate comes first: a caller without AI access learns nothing of the body
    // (ts-ai-failure-paths.md §3). The scope check of a provider call is not asked here: the
    // messages reach the provider only through a round, which asked it before it called the
    // provider, and only a caller with the same credentials reaches that round (`callerOf`).
    await assertAiAccess();
    const body: unknown = req.body;
    if (!isObject(body)) {
      badRequest("the request body must be an object");
    }
    if (body["queueId"] === undefined || body["queueId"] === null) {
      badRequest("queueId is required");
    }
    const idError = queueIdError(body);
    if (idError) {
      badRequest(idError);
    }
    const messages = body["messages"];
    if (!Array.isArray(messages) || messages.length === 0) {
      badRequest("messages must be a non-empty array");
    }
    const messagesError = queuedMessagesError(messages, "messages");
    if (messagesError) {
      badRequest(messagesError);
    }
    const queue = rounds.get(keyOf(callerOf(req), String(body["queueId"])));
    if (!queue) {
      throw clientFault(409, "no reply of this queue is running in this process");
    }
    // A message whose id the round holds, or an earlier message of this call carries, is taken once.
    const fresh: JsonObject[] = [];
    for (const message of messages.filter(isObject)) {
      const id = String(message["id"]);
      if (!queue.ids.has(id) && !fresh.some((taken) => taken["id"] === id)) {
        fresh.push(message);
      }
    }
    if (queue.messages.length + fresh.length > QUEUED_MESSAGES_PER_ROUND) {
      throw clientFault(409, `a reply takes at most ${QUEUED_MESSAGES_PER_ROUND} queued messages`);
    }
    const bytes = fresh.reduce((sum, message) => sum + sizeOf(message), 0);
    if (queue.bytes + bytes > QUEUED_BYTES_PER_ROUND) {
      throw clientFault(
        409,
        `a reply takes at most ${QUEUED_BYTES_PER_ROUND / 1024} KiB of queued messages`,
      );
    }
    queue.bytes += bytes;
    for (const message of fresh) {
      queue.ids.add(String(message["id"]));
      queue.messages.push(message);
    }
    logger.info(`ai/queue-messages: took ${fresh.length} of ${messages.length} message(s)`);
    res.json({ accepted: true });
  }),
};
