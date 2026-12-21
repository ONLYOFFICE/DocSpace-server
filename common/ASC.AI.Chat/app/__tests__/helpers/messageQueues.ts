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

import type { RequestHandler } from "msw";
import { docspace, docspaceError, http, HttpResponse } from "./upstream.js";

type Stored = { id: string; contents: string };

/** The AI service's queues of running rounds, for `useUpstream().use(...queues.handlers)`. */
export interface FakeMessageQueues {
  handlers: RequestHandler[];
  /** How many queues are open. */
  openCount: () => number;
}

/**
 * `QueuedMessagesStorageController` in memory: a queue per caller and id, a message once per id.
 * The caller is the credentials a request carries, as the portal resolves a user from them, so a
 * call made without the caller's credentials finds no queue. The limits of a queue are the
 * service's own (`QueuedMessagesStorageTests`) and are not kept here.
 */
export function fakeMessageQueues(): FakeMessageQueues {
  const queues = new Map<string, Stored[]>();
  const keyOf = (request: Request, queueId: unknown): string =>
    [
      request.headers.get("authorization") ?? "",
      request.headers.get("cookie") ?? "",
      String(queueId),
    ].join("|");
  const done = (): Response => new HttpResponse(null, { status: 204 });
  const queue = "*/internal/ai/message-queues/:queueId";
  return {
    openCount: () => queues.size,
    handlers: [
      http.post(queue, ({ request, params }) => {
        const key = keyOf(request, params["queueId"]);
        if (queues.has(key)) {
          return docspaceError(409);
        }
        queues.set(key, []);
        return done();
      }),
      http.post(`${queue}/messages`, async ({ request, params }) => {
        const held = queues.get(keyOf(request, params["queueId"]));
        if (!held) {
          return docspaceError(404);
        }
        const { messages } = (await request.json()) as { messages: Stored[] };
        for (const message of messages) {
          if (!held.some((taken) => taken.id === message.id)) {
            held.push(message);
          }
        }
        return done();
      }),
      http.get(`${queue}/messages`, ({ request, params }) =>
        docspace([...(queues.get(keyOf(request, params["queueId"])) ?? [])]),
      ),
      http.delete(queue, ({ request, params }) => {
        queues.delete(keyOf(request, params["queueId"]));
        return done();
      }),
    ],
  };
}
