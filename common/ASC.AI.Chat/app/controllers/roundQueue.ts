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
// The round runs in one instance of this service and what is queued for it may reach another, so
// the queue is kept by the AI service (storage/messageQueueStorage.ts): this process holds none of
// it. It exists while the round's request is open; a message for a queue that is not there
// answers 409 and stays the caller's.

import { AsyncResource } from "async_hooks";
import type { Response } from "express";
import logger from "../log.js";
import { badRequest, clientFault } from "../httpErrors.js";
import { isObject } from "../narrow.js";
import type { JsonObject } from "../narrow.js";
import { roundAttachmentRecorder } from "../requestContext.js";
import { messageQueueStorage } from "../storage/messageQueueStorage.js";
import { extractAttachmentRefIds } from "../tools/httpToolsAdapter.js";
import { assertAiAccess } from "./aiAccess.js";
import { asyncHandler, attachmentLimitError, hasPromptContent } from "./_helpers.js";

/** The most messages one request may carry in `queuedMessages` or `messages`. */
export const QUEUED_MESSAGES_PER_REQUEST = 20;

/**
 * The most messages a round takes from `ai/queue-messages`, the `queuedMessages` of its own
 * request not counted. The AI service holds the queue to it (`QueuedMessagesStorage.MaxMessages`).
 */
const QUEUED_MESSAGES_PER_ROUND = 50;

/**
 * The most KiB of JSON a round takes from `ai/queue-messages`, the `queuedMessages` of its own
 * request not counted. The AI service holds the queue to it (`QueuedMessagesStorage.MaxBytes`).
 */
const QUEUED_KIB_PER_ROUND = 512;

/** A client id: of a queue, or of a queued message. */
const CLIENT_ID = /^[A-Za-z0-9_-]{1,64}$/;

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

/** The queue of one round, as its request uses it. */
export interface RoundQueue {
  /** Hands the engine the round's queue in place of the snapshot its body carries. */
  feed: <T extends object>(engineBody: T) => T;
  /** The events of `stream`; the queue is closed before they end, so before the response does. */
  closeAfter: <T>(stream: AsyncIterable<T>) => AsyncIterable<T>;
}

/** A round that reads no queued message: the engine gets its body as it is. */
const NO_QUEUE: RoundQueue = {
  feed: (engineBody) => engineBody,
  closeAfter: (stream) => stream,
};

// What hands the engine the messages of `snapshot`, then those `readLater` answers. The engine
// reads where it stores the messages it has not stored yet (`roundQueue.engine.test.ts`), so the
// attachments of a queued message join the round's only then: a tool approved by this request, which
// runs before that read, is not handed the files of a message the thread may never hold.
function feedOf(
  snapshot: readonly JsonObject[],
  readLater: () => Promise<JsonObject[]>,
): RoundQueue["feed"] {
  const sentIds = new Set(snapshot.map((message) => message["id"]));
  const recordAttachments = roundAttachmentRecorder();
  return (engineBody) =>
    Object.assign({}, engineBody, {
      queuedMessages: async (): Promise<JsonObject[]> => {
        const later = await readLater();
        const read = [...snapshot, ...later.filter((message) => !sentIds.has(message["id"]))];
        recordAttachments(read.flatMap(extractAttachmentRefIds));
        return read;
      },
    });
}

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
 * engine: until the round's stream ends or `res` closes, the messages `ai/queue-messages` takes
 * for the round are read after the snapshot the body carries, and the attachments of each message
 * the engine reads join the round's (`feedOf`). Called once every check this
 * service makes of the round's request has passed, right before the engine runs the round, so that
 * none of them refuses a round whose queue has taken a message; the engine's own refusal of a
 * tool-call decision still comes after it, before the stream's first event, and leaves what was
 * taken unstored, as an answer without a tool call does. Throws 409 when a round of the caller
 * still holds that `queueId`: a message the caller queues for one of them could reach the other.
 * The round goes on with the snapshot alone when its body names no `queueId`, when the client has
 * gone already, or when the AI service did not open a queue, and with none of it when the engine
 * runs it bare (`runsBare`).
 */
export async function openRoundQueue(
  res: Response,
  body: unknown,
  route: RoundRoute,
): Promise<RoundQueue> {
  if (!isObject(body) || runsBare(route, body)) {
    return NO_QUEUE;
  }
  const sent = body["queuedMessages"];
  const snapshot: JsonObject[] = Array.isArray(sent) ? sent.filter(isObject) : [];
  const snapshotOnly: RoundQueue =
    snapshot.length === 0
      ? NO_QUEUE
      : { feed: feedOf(snapshot, () => Promise.resolve([])), closeAfter: NO_QUEUE.closeAfter };
  const isGone = (): boolean => res.destroyed || res.writableEnded;
  if (typeof body["queueId"] !== "string" || isGone()) {
    return snapshotOnly;
  }
  const queueId = body["queueId"];
  let closing: Promise<void> | undefined;
  // Bound to the request: `close` of the response is emitted outside its context, and the call
  // to the AI service is made with the caller's credentials.
  const close = AsyncResource.bind((): Promise<void> => (closing ??= closeQueue(queueId)));
  let opened: boolean;
  try {
    opened = await messageQueueStorage.open(queueId);
  } catch (err) {
    // The queue is an extra of the round: without one the client sends what is queued after the
    // reply. An unknown answer may have opened it, so it is closed.
    logger.warn(`round queue: not opened, the round runs without one: ${String(err)}`);
    void close();
    return snapshotOnly;
  }
  if (!opened) {
    throw clientFault(409, "a reply of this queueId is already running");
  }
  if (isGone()) {
    await close();
    return snapshotOnly;
  }
  // For a client that goes away and for a refusal answered before the stream was read.
  res.once("close", () => void close());

  return {
    feed: feedOf(snapshot, () => readQueue(queueId)),
    closeAfter: async function* (stream) {
      try {
        yield* stream;
      } finally {
        await close();
      }
    },
  };
}

// A read that failed leaves the messages in the queue for the round's next read; one that never
// comes leaves them to the client, which sends again what the reply has not stored. The reply
// itself does not fail for it.
async function readQueue(queueId: string): Promise<JsonObject[]> {
  try {
    return await messageQueueStorage.read(queueId);
  } catch (err) {
    logger.warn(`round queue: not read, the round goes on: ${String(err)}`);
    return [];
  }
}

// A queue that was not closed takes messages nobody reads until the AI service drops it; the
// client sends again those the reply has not stored.
async function closeQueue(queueId: string): Promise<void> {
  try {
    await messageQueueStorage.close(queueId);
  } catch (err) {
    logger.warn(`round queue: not closed, it goes when it expires: ${String(err)}`);
  }
}

export const roundQueueController = {
  queueMessages: asyncHandler(async (req, res) => {
    // The gate comes first: a caller without AI access learns nothing of the body
    // (ts-ai-failure-paths.md §3). The scope check of a provider call is not asked here: the
    // messages reach the provider only through a round, which asked it before it called the
    // provider, and the AI service keeps a queue per user, so only theirs reaches that round.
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
    const result = await messageQueueStorage.append(
      String(body["queueId"]),
      messages.filter(isObject),
    );
    switch (result) {
      case "notOpen":
        throw clientFault(409, "no reply of this queue is running");
      case "tooMany":
        throw clientFault(
          409,
          `a reply takes at most ${QUEUED_MESSAGES_PER_ROUND} queued messages`,
        );
      case "tooLarge":
        throw clientFault(
          409,
          `a reply takes at most ${QUEUED_KIB_PER_ROUND} KiB of queued messages`,
        );
      case "taken":
        break;
    }
    res.json({ accepted: true });
  }),
};
