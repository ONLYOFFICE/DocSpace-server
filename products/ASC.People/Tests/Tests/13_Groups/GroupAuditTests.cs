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

namespace ASC.People.Tests.Tests._13_Groups;

/// <summary>
/// Creating, renaming and deleting a group are audited with the group as their target. The events reach the trail
/// after the request has returned, so they are polled.
/// </summary>
public class GroupAuditTests(AspireAppFixture fixture) : GroupPermissionTestBase(fixture)
{
    [Fact]
    public async Task AddGroup_Owner_RecordsAGroupCreatedEvent()
    {
        // Act
        var group = await CreateGroupAsync(RandomGroupName(), Owner.Id);

        // Assert
        var events = await PollAuditAsync(MessageAction.GroupCreated, group.Id);
        events.Should().NotBeEmpty();
    }

    [Fact]
    public async Task UpdateGroup_Rename_RecordsAGroupUpdatedEvent()
    {
        // Arrange
        var group = await CreateGroupAsync(RandomGroupName(), Owner.Id);

        // Act
        await _groupApi.UpdateGroupAsync(group.Id, new UpdateGroupRequest(groupName: RandomGroupName()), TestContext.Current.CancellationToken);

        // Assert
        var events = await PollAuditAsync(MessageAction.GroupUpdated, group.Id);
        events.Should().NotBeEmpty();
    }

    [Fact]
    public async Task DeleteGroup_Owner_RecordsAGroupDeletedEvent()
    {
        // Arrange
        var group = await CreateGroupAsync(RandomGroupName(), Owner.Id);

        // Act
        await _groupApi.DeleteGroupAsync(group.Id, TestContext.Current.CancellationToken);

        // Assert
        var events = await PollAuditAsync(MessageAction.GroupDeleted, group.Id);
        events.Should().NotBeEmpty();
    }
}
