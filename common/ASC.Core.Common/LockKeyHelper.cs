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

namespace ASC.Core.Common;

public static class LockKeyHelper
{
    public static string GetUsersCountCheckKey(int tenantId)
    {
        return $"users_count_check_{tenantId}";
    }

    public static string GetPaidUsersCountCheckKey(int tenantId)
    {
        return $"paid_users_count_check_{tenantId}";
    }

    public static string GetRoomsCountCheckKey(int tenantId)
    {
        return $"rooms_count_check_{tenantId}";
    }

    public static string GetUsersInRoomCountCheckKey(int tenantId)
    {
        return $"users_in_room_count_check_{tenantId}";
    }

    /// <summary>The lock of a member added or an owner assigned to a private room with the recovery key.</summary>
    public static string GetRecoveryRoomOwnerKey(int tenantId, int roomId)
    {
        return $"recovery_room_owner_{tenantId}_{roomId}";
    }

    public static string GetFreeBackupsCountCheckKey(int tenantId)
    {
        return $"free_backups_count_check_{tenantId}";
    }

    public static string GetPersonalWebPluginsKey(int tenantId, Guid owner)
    {
        return $"personal_webplugins_{tenantId}_{owner}";
    }

    public static string GetPersonalCspHostsKey(int tenantId)
    {
        return $"personal_csp_hosts_{tenantId}";
    }

    public static string GetAIAgentsCountCheckKey(int tenantId)
    {
        return $"aiagents_count_check_{tenantId}";
    }

    public static string GetAiProjectRoomsKey(int tenantId, int projectId)
    {
        return $"ai_project_rooms_{tenantId}_{projectId}";
    }

    public static string GetAiAgentMigrationKey(int tenantId, int roomId)
    {
        return $"ai_agent_migration_{tenantId}_{roomId}";
    }

}