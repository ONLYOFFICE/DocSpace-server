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

namespace ASC.ActiveDirectory.Log;

internal static partial class LdapNotifyServiceLogger
{
    [LoggerMessage(LogLevel.Error, "Can't read the LDAP synchronization schedules; the known ones are kept until the next pass.")]
    public static partial void ErrorLoadSchedules(this ILogger<LdapNotifyService> logger, Exception exception);

    [LoggerMessage(LogLevel.Error, "Can't read the LDAP settings of tenant {tenantId}; the synchronization schedule known before is kept.")]
    public static partial void ErrorReadSchedule(this ILogger<LdapNotifyService> logger, int tenantId, Exception exception);

    [LoggerMessage(LogLevel.Error, "Can't schedule the LDAP synchronization of tenant {tenantId} by the expression '{cron}'.")]
    public static partial void ErrorRegisterSchedule(this ILogger<LdapNotifyService> logger, int tenantId, string cron, Exception exception);
}
