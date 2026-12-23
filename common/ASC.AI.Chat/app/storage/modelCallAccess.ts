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

import { aiService } from "./httpClient.js";

/**
 * The scope check before a request is sent to a model or search provider with
 * a key the portal keeps. The scopes of an OAuth token or an API key are
 * checked by the AI service alone, on the calls made to it, and a route that
 * only reads there before it calls the provider itself (a profile of a
 * third-party provider, a search configuration) would never be asked for the
 * write scope a chat message needs. The throwaway
 * `POST internal/ai/modelCalls` (SettingsController) is a write for the AI
 * service's route map, so its 403 for a caller without that scope propagates
 * as an `AiServiceHttpError`; the action itself checks and changes nothing,
 * and a session passes it as any other call.
 *
 * Called next to the mark of a provider call (`markForwardHeadersToProvider`
 * of requestContext.ts), and before an engine call that probes a stored
 * profile without a mark: `app/__tests__/modelCallAccess.guard.test.ts` lists
 * the places that mark or dial without asking, each with its reason.
 */
export async function assertModelCallAccess(): Promise<void> {
  await aiService.post("/modelCalls", undefined);
}
