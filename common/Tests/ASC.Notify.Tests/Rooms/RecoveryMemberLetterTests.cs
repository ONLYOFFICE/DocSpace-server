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

namespace ASC.Notify.Tests.Rooms;

/// <summary>
/// The letter the Files notify client queues for the owner of a private room after a recovery administrator added a
/// member (<c>SendRoomUserAddedByOrganizationAsync</c>), on the letter host's real services. The room is an entry in
/// memory and the people are real accounts of the stack's portal (<see cref="RoomLetterRecipientsTests"/>). One e-mail
/// goes to an acting owner, also one who switched room activity off and muted the room; none to a disabled owner or
/// to an owner who made the call.
/// </summary>
[Collection(nameof(NotifyQueueCollection))]
public class RecoveryMemberLetterTests
{
    private sealed record Cast(LetterScope Scope, UserInfo Owner, UserInfo User, UserInfo Administrator, Folder<int> Room) : IDisposable
    {
        public void Dispose() => Scope.Dispose();
    }

    private static async Task<Cast> CastAsync()
    {
        var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var owner = await RoomLetterRecipientsTests.CreateMemberAsync(scope);
        var user = await RoomLetterRecipientsTests.CreateMemberAsync(scope);
        var administrator = await RoomLetterRecipientsTests.CreateMemberAsync(scope);

        var room = RoomLetterRecipientsTests.NewRoom(scope, FolderType.CustomRoom);
        room.SettingsPrivate = true;
        room.CreateBy = owner.Id;

        return new Cast(scope, owner, user, administrator, room);
    }

    [Fact]
    public async Task AnActingOwner_WhoSwitchedRoomActivityOff_AndMutedTheRoom_GetsOneEmail()
    {
        using var cast = await CastAsync();
        await RoomLetterRecipientsTests.SwitchRoomsActivityOffAsync(cast.Scope, cast.Owner);
        await RoomLetterRecipientsTests.MuteAsync(cast.Scope, cast.Owner, cast.Room);

        await RoomLetterRecipientsTests.Client(cast.Scope).SendRoomUserAddedByOrganizationAsync(cast.Room, cast.User, cast.Administrator.Id);

        var letter = (await RoomLetterRecipientsTests.DeliveredAsync(cast.Scope, cast.Room.UniqID)).Should().ContainSingle().Subject;
        letter.NotifyAction.Should().BeOfType<RoomUserAddedByOrganizationNotifyAction>();
        letter.Recipient.ID.Should().Be(cast.Owner.Id.ToString());
        letter._senderNames.Should().Equal(ConfigurationConstants.NotifyEMailSenderSysName);
        letter._isNeedCheckSubscriptions.Should().BeFalse();

        var displayNames = cast.Scope.Services.GetRequiredService<DisplayUserSettingsHelper>();
        var tags = letter.Arguments.ToDictionary(a => a.Tag, a => a.Value as string);
        tags.Should().Contain(NotifyConstants.TagAddedUserName, cast.User.DisplayUserName(true, displayNames))
            .And.Contain(NotifyConstants.TagAdministratorName, cast.Administrator.DisplayUserName(true, displayNames));
        tags[NotifyConstants.RoomUrl].Should().Contain(cast.Room.Id.ToString(CultureInfo.InvariantCulture));
        tags.Should().NotContainKey(NotifyConstants.RoomTitle);
        tags.Values.Should().NotContain(cast.Room.Title);
    }

    [Fact]
    public async Task ADisabledOwner_GetsNoLetter()
    {
        using var cast = await CastAsync();
        var userManager = cast.Scope.Services.GetRequiredService<UserManager>();
        cast.Owner.Status = EmployeeStatus.Terminated;
        await userManager.UpdateUserInfoAsync(cast.Owner, notifyWebSocket: false);

        await RoomLetterRecipientsTests.Client(cast.Scope).SendRoomUserAddedByOrganizationAsync(cast.Room, cast.User, cast.Administrator.Id);

        (await NotifyQueue.TakeAsync(cast.Scope.Services, cast.Room.UniqID)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnOwnerWhoMadeTheCall_GetsNoLetter_AndAnotherOwnerOfTheSameCallDoes()
    {
        using var cast = await CastAsync();
        var client = RoomLetterRecipientsTests.Client(cast.Scope);

        await client.SendRoomUserAddedByOrganizationAsync(cast.Room, cast.User, cast.Owner.Id);
        (await NotifyQueue.TakeAsync(cast.Scope.Services, cast.Room.UniqID)).Should().BeEmpty();

        await client.SendRoomUserAddedByOrganizationAsync(cast.Room, cast.User, cast.Administrator.Id);
        (await NotifyQueue.TakeAsync(cast.Scope.Services, cast.Room.UniqID)).Should().ContainSingle();
    }
}
