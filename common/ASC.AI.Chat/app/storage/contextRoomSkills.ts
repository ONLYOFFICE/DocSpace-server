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

// The skills of the Instructions rooms a user picked in the composer
// (`actionArgs.contextRooms`), read again for every round. The widget sends
// the list it read when the room was connected; the server reads the
// rooms' catalogue afresh (`getRoomsSkills`, the Files API), so a skill
// added, renamed or edited since applies to the next round without
// reconnecting the room. The catalogue is the only source of a round's
// skills, as it is for an AI project: a room it does not list (deleted, or
// no longer readable by the caller) runs without skills, and a catalogue
// that cannot be read fails the round, which the caller can send again
// [ts-ai-failure-paths.md §1].

import { CONTEXT_CLOUD, getRoomsSkills } from "./roomSkills.js";
import { getEntityId, getObjectArray, isObject } from "../narrow.js";
import type { JsonObject } from "../narrow.js";

// The ids the Files service takes for a room; it answers 400 to a batch that holds any other.
const ROOM_ID = /^[1-9]\d*$/;

/** The id of a DocSpace room of `actionArgs.contextRooms`; `undefined` for a room of another cloud or without an id. */
function docspaceRoomId(room: JsonObject): string | undefined {
  return (room["cloud"] ?? CONTEXT_CLOUD) === CONTEXT_CLOUD ? getEntityId(room, "id") : undefined;
}

/**
 * Replaces the skills of every DocSpace room in `actionArgs.contextRooms`
 * with the room's current skills; a room the catalogue does not list gets
 * none. Rooms of another cloud, and entries without an id, are left as
 * sent. A body without context rooms is left alone. Throws what the read of
 * the catalogue throws.
 */
export async function refreshContextRoomSkills(body: unknown): Promise<void> {
  if (!isObject(body) || !isObject(body["actionArgs"])) {
    return;
  }
  const rooms = getObjectArray(body["actionArgs"], "contextRooms");
  if (!rooms || rooms.length === 0) {
    return;
  }
  const ids = rooms.map(docspaceRoomId).filter((id): id is string => id !== undefined);
  if (ids.length === 0) {
    return;
  }
  const catalog = await getRoomsSkills(ids.filter((id) => ROOM_ID.test(id)));
  (body["actionArgs"] as JsonObject)["contextRooms"] = rooms.map((room): JsonObject => {
    const id = docspaceRoomId(room);
    if (id === undefined) {
      return room;
    }
    return {
      ...room,
      id,
      skills: (catalog.get(id) ?? []).map(({ id: skillId, name, description }) => ({
        id: skillId,
        name,
        description,
      })),
    };
  });
}
