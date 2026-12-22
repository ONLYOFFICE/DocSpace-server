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

// The queues of the running rounds, kept by the AI service (`QueuedMessagesStorageController`) per
// user and queue id, so that any instance of this service reaches the queue of a round another
// one runs.

import { aiService, AiServiceHttpError } from "./httpClient.js";
import { getString, isObject } from "../narrow.js";
import type { JsonObject } from "../narrow.js";
import { listAnswer } from "./upstreamShape.js";

const QUEUES_PATH = "/message-queues";

/**
 * How long the round waits for its queue to open, to be read or to close. Short of the general
 * upstream timeout: the reply stands still meanwhile, and goes on without the queue after it.
 */
const ROUND_CALL_TIMEOUT_MS = 5_000;

/** What became of messages handed to a queue; none of them is taken unless it is `taken`. */
export type AppendResult = "taken" | "notOpen" | "tooMany" | "tooLarge";

// The refusals `QueuedMessagesStorageService.AppendAsync` answers, by status.
const APPEND_REFUSALS: Readonly<Record<number, AppendResult>> = {
  404: "notOpen",
  409: "tooMany",
  413: "tooLarge",
};

function queuePath(queueId: string): string {
  return `${QUEUES_PATH}/${encodeURIComponent(queueId)}`;
}

function parseMessage(raw: unknown): JsonObject[] {
  const contents = isObject(raw) ? getString(raw, "contents") : undefined;
  if (contents === undefined) {
    return [];
  }
  const message: unknown = JSON.parse(contents);
  return isObject(message) ? [message] : [];
}

export const messageQueueStorage = {
  /** Opens an empty queue; `false` when the user already has one of this id. */
  async open(queueId: string): Promise<boolean> {
    try {
      await aiService.post(queuePath(queueId), undefined, {
        signal: AbortSignal.timeout(ROUND_CALL_TIMEOUT_MS),
      });
      return true;
    } catch (err) {
      if (err instanceof AiServiceHttpError && err.status === 409) {
        return false;
      }
      throw err;
    }
  },

  /** Adds the messages whose `id` the queue does not hold yet: all of them, or none. */
  async append(queueId: string, messages: readonly JsonObject[]): Promise<AppendResult> {
    try {
      await aiService.post(`${queuePath(queueId)}/messages`, {
        messages: messages.map((message) => ({
          id: message["id"],
          contents: JSON.stringify(message),
        })),
      });
      return "taken";
    } catch (err) {
      const refusal = err instanceof AiServiceHttpError ? APPEND_REFUSALS[err.status] : undefined;
      if (refusal === undefined) {
        throw err;
      }
      return refusal;
    }
  },

  /** The messages of the queue, oldest first; none when it is not open. */
  async read(queueId: string): Promise<JsonObject[]> {
    const raw = await aiService.get(`${queuePath(queueId)}/messages`, {
      signal: AbortSignal.timeout(ROUND_CALL_TIMEOUT_MS),
    });
    return listAnswer(raw, "GET message-queues/{id}/messages").flatMap(parseMessage);
  },

  /** Drops the queue with whatever it holds. */
  async close(queueId: string): Promise<void> {
    await aiService.delete(queuePath(queueId), {
      signal: AbortSignal.timeout(ROUND_CALL_TIMEOUT_MS),
    });
  },
};
