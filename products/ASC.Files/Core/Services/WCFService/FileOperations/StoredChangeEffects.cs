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

namespace ASC.Web.Files.Services.WCFService.FileOperations;

/// <summary>
/// What follows a change that a bulk operation has already stored for an entry: the audit record, then the
/// notifications (a socket event, a webhook).
/// </summary>
internal static class StoredChangeEffects
{
    /// <summary>
    /// Writes the audit record first and then sends each notification, every one of them on its own: a failure is
    /// passed to <paramref name="failed"/> and the ones after it still run, since the change is stored whatever
    /// happens to them. The failure of the audit record is returned as well, for the operation to report it as the
    /// path of a single entry does. The effects take no cancellation token, so a cancellation one of them throws is
    /// its own failure and is treated like any other. The delete operation looks at its own token between the parts of
    /// its files (before each hand-over to the trash and before each part it deletes for good), not after this call.
    /// </summary>
    /// <param name="audit">Writes the audit record, or null when the operation writes none.</param>
    /// <param name="bestEffort">The notifications, in the order to send them.</param>
    /// <param name="failed">Reports a failure, usually to the log.</param>
    public static async Task<Exception> RunAsync(Func<Task> audit, IReadOnlyList<Func<Task>> bestEffort, Action<Exception> failed)
    {
        Exception auditFailure = null;

        if (audit != null)
        {
            try
            {
                await audit();
            }
            catch (Exception e)
            {
                auditFailure = e;
                failed(e);
            }
        }

        foreach (var effect in bestEffort)
        {
            try
            {
                await effect();
            }
            catch (Exception e)
            {
                failed(e);
            }
        }

        return auditFailure;
    }
}
