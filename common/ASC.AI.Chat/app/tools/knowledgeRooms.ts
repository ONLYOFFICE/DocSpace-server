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

// The knowledge bases a request names, as the room ids the .NET tools expect
// (`ToolContext.knowledgeRoomIds`): the chat rounds read them off
// `actionArgs.knowledgeRooms`, the editor plugin's tool routes off their own
// `knowledgeRoomIds`, and both end up in `setKnowledgeRoomIds`.

import { parseInteger } from "../narrow.js";

// The most knowledge bases one request takes, as many as it takes context folders
// (`CONTEXT_FOLDERS_LIMIT`): every id goes to the AI service with each tool list.
export const KNOWLEDGE_ROOMS_LIMIT = 20;

/**
 * Each a DocSpace room id, once, in the order given, cut at
 * {@link KNOWLEDGE_ROOMS_LIMIT}. The whole value has to be a positive integer
 * (a number or a string of digits): "9abc" names no room, it is not room 9.
 * `dropped` counts the values after the limit, for the caller to log.
 */
export function parseKnowledgeRoomIds(values: readonly unknown[]): {
  ids: number[];
  dropped: number;
} {
  const ids = new Set<number>();
  for (const [index, value] of values.entries()) {
    const parsed = parseInteger(value);
    if (parsed !== undefined && parsed > 0) {
      ids.add(parsed);
    }
    if (ids.size === KNOWLEDGE_ROOMS_LIMIT) {
      return { ids: [...ids], dropped: values.length - index - 1 };
    }
  }
  return { ids: [...ids], dropped: 0 };
}
