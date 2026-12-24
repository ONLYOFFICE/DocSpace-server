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

namespace ASC.ApiSystem.Classes;

[Scope]
public class QuotaUsageManager(
    TenantManager tenantManager,
    CoreBaseSettings coreBaseSettings,
    CoreSettings coreSettings,
    CountPaidUserStatistic countPaidUserStatistic,
    CountUserStatistic activeUsersStatistic,
    CountRoomCheckerStatistic countRoomCheckerStatistic,
    CountAIAgentCheckerStatistic countAIAgentCheckerStatistic)
{
    public async Task<QuotaUsageDto> Get(Tenant tenant)
    {
        tenantManager.SetCurrentTenant(tenant);

        var quota = await tenantManager.GetCurrentTenantQuotaAsync();

        var usedSize = (await tenantManager.FindTenantQuotaRowsAsync(tenant.Id))
            .Where(r => !string.IsNullOrEmpty(r.Tag) && new Guid(r.Tag) != Guid.Empty)
            .Sum(r => r.Counter);

        var roomsCount = await countRoomCheckerStatistic.GetValueAsync();

        var roomAdminCount = await countPaidUserStatistic.GetValueAsync();

        var usersCount = await activeUsersStatistic.GetValueAsync();

        var aiAgentsCount = await countAIAgentCheckerStatistic.GetValueAsync();

        var result = new QuotaUsageDto
        {
            TenantId = tenant.Id,
            TenantAlias = tenant.Alias,
            TenantDomain = tenant.GetTenantDomain(coreSettings),

            StorageSize = (ulong)Math.Max(0, quota.MaxTotalSize),
            UsedSize = (ulong)Math.Max(0, usedSize),
            MaxRoomAdminsCount = quota.CountRoomAdmin,
            RoomAdminCount = roomAdminCount,
            MaxUsers = coreBaseSettings.Standalone ? -1 : quota.CountUser,
            UsersCount = usersCount,
            MaxRoomsCount = coreBaseSettings.Standalone ? -1 : quota.CountRoom,
            RoomsCount = roomsCount,
            MaxAIAgentsCount = coreBaseSettings.Standalone ? -1 : quota.CountAIAgent,
            AIAgentsCount = aiAgentsCount
        };

        return result;
    }
}


/// <summary>
/// The quota of a portal and how much of it is used.
/// </summary>
public class QuotaUsageDto
{
    /// <summary>
    /// The ID of the portal.
    /// </summary>
    /// <example>1</example>
    public int TenantId { get; set; }

    /// <summary>
    /// The short name of the portal.
    /// </summary>
    /// <example>myportal</example>
    public string TenantAlias { get; set; }

    /// <summary>
    /// The domain name of the portal: the custom domain if one is mapped to the portal.
    /// </summary>
    /// <example>myportal.example.com</example>
    public string TenantDomain { get; set; }

    /// <summary>
    /// The storage limit of the portal, in bytes. 9223372036854775807 if the plan sets no limit.
    /// </summary>
    /// <example>10737418240</example>
    public ulong StorageSize { get; set; }

    /// <summary>
    /// The storage the portal uses, in bytes.
    /// </summary>
    /// <example>1048576</example>
    public ulong UsedSize { get; set; }

    /// <summary>
    /// The largest allowed number of paid users: the owner, DocSpace admins and room admins.
    /// 2147483647 if the plan sets no limit.
    /// </summary>
    /// <example>10</example>
    public int MaxRoomAdminsCount { get; set; }

    /// <summary>
    /// The number of paid users: the owner, DocSpace admins and room admins. Disabled accounts are not counted.
    /// </summary>
    /// <example>3</example>
    public int RoomAdminCount { get; set; }

    /// <summary>
    /// The largest allowed number of guests. -1 means no limit.
    /// </summary>
    /// <example>-1</example>
    public long MaxUsers { get; set; }

    /// <summary>
    /// The number of guests. Disabled accounts are not counted, and neither are accounts of the user type.
    /// </summary>
    /// <example>12</example>
    public long UsersCount { get; set; }

    /// <summary>
    /// The largest allowed number of rooms. -1 means no limit.
    /// </summary>
    /// <example>-1</example>
    public int MaxRoomsCount { get; set; }

    /// <summary>
    /// The number of rooms, form rooms and private rooms included.
    /// Archived rooms, room templates and the rooms counted in `aiAgentsCount` are left out.
    /// </summary>
    /// <example>5</example>
    public int RoomsCount { get; set; }

    /// <summary>
    /// The largest allowed value of `aiAgentsCount`. -1 means no limit.
    /// </summary>
    /// <example>-1</example>
    public int MaxAIAgentsCount { get; set; }

    /// <summary>
    /// The number of AI projects, Knowledge rooms and Instructions rooms.
    /// The agents of the AI Agents section are not counted.
    /// </summary>
    /// <example>2</example>
    public int AIAgentsCount { get; set; }
}

/// <summary>
/// The owner of a portal.
/// </summary>
public class TenantOwnerDto
{
    /// <summary>
    /// The ID of the account of the portal owner.
    /// </summary>
    /// <example>00000000-0000-0000-0000-000000000000</example>
    public Guid Id { get; set; }

    /// <summary>
    /// The email address of the portal owner.
    /// </summary>
    /// <example>john.doe@example.com</example>
    public string Email { get; set; }

    /// <summary>
    /// The name of the portal owner, as the portal shows it.
    /// </summary>
    /// <example>John Doe</example>
    public string DisplayName { get; set; }
}