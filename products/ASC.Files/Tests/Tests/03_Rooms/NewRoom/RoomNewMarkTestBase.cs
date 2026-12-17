// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY; without even the implied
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

namespace ASC.Files.Tests.Tests._03_Rooms.NewRoom;

/// <summary>
/// Shared helpers for the new-room mark: the <c>newRoom</c> field of a room in the room list.
/// </summary>
public abstract class RoomNewMarkTestBase(
    AspireAppFixture fixture)
    : RoomsPermissionsTestBase(fixture)
{
    /// <summary>
    /// The <c>newRoom</c> field of the room as the room list of the authenticated user reports it, or null when the
    /// room is not in that list. The generated SDK predates the field, so it is read from the raw JSON of
    /// <c>GET /files/rooms</c>; every other call goes through the SDK.
    /// </summary>
    protected async Task<bool?> NewRoomInListAsync(int roomId, string searchArea = "Active")
    {
        var raw = new RawApiClient(_filesClient);

        using var response = await raw.GetAsync($"api/2.0/files/rooms?searchArea={searchArea}&count=100", TestContext.Current.CancellationToken);
        var content = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        foreach (var folder in content.GetProperty("folders").EnumerateArray())
        {
            if (folder.GetProperty("id").GetInt32() == roomId)
            {
                return folder.GetProperty("newRoom").GetBoolean();
            }
        }

        return null;
    }

    /// <summary>A portal group of the given members, managed by the owner of the portal.</summary>
    protected async Task<Guid> CreateGroupOf(params User[] members)
    {
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto([.. members.Select(m => m.Id)], Owner.Id, $"Autotest New Room Group {Guid.NewGuid():N}"),
            TestContext.Current.CancellationToken)).Response;

        return group.Id;
    }

    /// <summary>Invites a portal group into a room with the given access level.</summary>
    protected async Task InviteGroupToRoom(int roomId, Guid groupId, FileShare access)
    {
        await _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest
            {
                Invitations = [new RoomInvitation { Id = groupId, Access = access }],
                Notify = false
            },
            TestContext.Current.CancellationToken);
    }
}
