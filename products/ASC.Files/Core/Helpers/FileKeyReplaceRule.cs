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

namespace ASC.Files.Core.Helpers;

/// <summary>
/// Whether a file key stored for one recipient of a private room may be replaced by a caller: always for the caller's
/// own key and for a caller who manages the room, otherwise only when the stored key was made for a key pair the
/// recipient no longer holds. For a link, the current set is the link's own id. A set that cannot be read (null) is
/// no empty set: the stored key is kept.
/// </summary>
public static class FileKeyReplaceRule
{
    public static bool MayReplace(Guid callerId, Guid recipientId, Guid storedPublicKeyId,
        IReadOnlyCollection<Guid> recipientKeyIds, bool callerManagesRoom)
    {
        return recipientId == callerId || callerManagesRoom || recipientKeyIds != null && !recipientKeyIds.Contains(storedPublicKeyId);
    }
}
