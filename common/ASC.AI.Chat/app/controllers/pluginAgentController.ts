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
// source code, which remains licensed under the GNU AGPL version 3.
//
// SPDX-License-Identifier: AGPL-3.0-only

// GET plugin-agent: whether the caller can have a plugin built in the chat, which is what a
// client asks before it offers that (the button on the Plugin SDK page of the Developer Tools).
// The answer is the offer of the chat's plugin tools itself (`pluginAgentAvailable`): a sandbox
// named by the installation, the plugin skill, plugins and their upload switched on, and a caller
// who is the owner or a DocSpace admin, who installs for the portal, or any other member but a
// Guest where the installation switches personal plugins on too and the portal does not limit the
// developer tools to admins, who installs for themselves. It names no reason: an installation
// without a plugin agent and a caller who may not use one answer alike.

import { asyncHandler } from "./_helpers.js";
import { assertAiAccess } from "./aiAccess.js";
import { pluginAgentAvailable } from "../pluginAgent/pluginAgentTools.js";

export const pluginAgentController = {
  get: asyncHandler(async (_req, res) => {
    await assertAiAccess();
    res.json({ available: await pluginAgentAvailable() });
  }),
};
