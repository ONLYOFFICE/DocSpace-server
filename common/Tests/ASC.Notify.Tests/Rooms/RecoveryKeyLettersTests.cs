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

namespace ASC.Notify.Tests.Rooms;

/// <summary>
/// Who the Files notify client queues a letter about the recovery key for, on the letter host's real services
/// (<see cref="RoomLetterRecipientsTests"/>): the former owner of a room that got another owner, and the portal owner
/// about a change somebody else made. One e-mail with no subscription check; none to a disabled account or to the one
/// who made the call. A room is named by its link and never by its title.
/// </summary>
[Collection(nameof(NotifyQueueCollection))]
public class RecoveryKeyLettersTests
{
    [Fact]
    public async Task TheFormerOwner_WhoSwitchedRoomActivityOff_GetsOneEmail_WithBothNamesAndNoTitle()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var (former, owner, administrator, room) = await CastAsync(scope);
        await RoomLetterRecipientsTests.SwitchRoomsActivityOffAsync(scope, former);

        await RoomLetterRecipientsTests.Client(scope).SendRoomOwnerReplacedByOrganizationAsync(room, former.Id, owner, administrator.Id);

        var letter = (await RoomLetterRecipientsTests.DeliveredAsync(scope, room.UniqID)).Should().ContainSingle().Subject;
        letter.NotifyAction.Should().BeOfType<RoomOwnerReplacedByOrganizationNotifyAction>();
        AssertEmail(letter, former.Id);
        var displayNames = scope.Services.GetRequiredService<DisplayUserSettingsHelper>();
        var tags = letter.Arguments.ToDictionary(a => a.Tag, a => a.Value as string);
        tags.Should().Contain(NotifyConstants.TagNewOwnerName, owner.DisplayUserName(true, displayNames))
            .And.Contain(NotifyConstants.TagAdministratorName, administrator.DisplayUserName(true, displayNames));
        tags[NotifyConstants.RoomUrl].Should().Contain(room.Id.ToString(CultureInfo.InvariantCulture));
        tags.Values.Should().NotContain(room.Title);
    }

    [Fact]
    public async Task AFormerOwner_WhoIsDisabled_OrMadeTheCall_GetsNoLetter()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var (former, owner, administrator, room) = await CastAsync(scope);
        var client = RoomLetterRecipientsTests.Client(scope);

        await client.SendRoomOwnerReplacedByOrganizationAsync(room, former.Id, owner, former.Id);
        (await NotifyQueue.TakeAsync(scope.Services, room.UniqID)).Should().BeEmpty();

        former.Status = EmployeeStatus.Terminated;
        await scope.Services.GetRequiredService<UserManager>().UpdateUserInfoAsync(former, notifyWebSocket: false);
        await client.SendRoomOwnerReplacedByOrganizationAsync(room, former.Id, owner, administrator.Id);
        (await NotifyQueue.TakeAsync(scope.Services, room.UniqID)).Should().BeEmpty();
    }

    [Fact]
    public async Task ThePortalOwner_GetsOneEmailForEachChange_SomebodyElseMade()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var (_, _, administrator, room) = await CastAsync(scope);
        var client = RoomLetterRecipientsTests.Client(scope);

        await client.SendRecoveryKeyChangedAsync<RecoveryKeyCreatedNotifyAction>(administrator.Id);
        await client.SendRecoveryKeyChangedAsync<RecoveryKeyReplacedNotifyAction>(administrator.Id);
        await client.SendRecoveryKeyChangedAsync<RecoveryKeyAdminsChangedNotifyAction>(administrator.Id);
        await client.SendRecoveryKeyWrapsDeletedAsync(room, administrator.Id);

        var letters = await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject);
        letters.Select(l => l.NotifyAction.GetType()).Should().Equal(typeof(RecoveryKeyCreatedNotifyAction), typeof(RecoveryKeyReplacedNotifyAction), typeof(RecoveryKeyAdminsChangedNotifyAction));
        var deleted = (await NotifyQueue.TakeAsync(scope.Services, room.UniqID)).Should().ContainSingle().Subject;
        deleted.NotifyAction.Should().BeOfType<RecoveryKeyWrapsDeletedNotifyAction>();
        deleted.Arguments.Select(a => a.Value as string).Should().Contain(v => v != null && v.Contains(room.Id.ToString(CultureInfo.InvariantCulture))).And.NotContain(room.Title);

        var name = administrator.DisplayUserName(true, scope.Services.GetRequiredService<DisplayUserSettingsHelper>());
        letters.Append(deleted).Should().AllSatisfy(letter =>
        {
            AssertEmail(letter, scope.Tenant.OwnerId);
            letter.Arguments.Should().Contain(a => a.Tag == NotifyConstants.TagAdministratorName && (a.Value as string) == name);
        });
    }

    [Fact]
    public async Task ThePortalOwner_WhoMadeTheChange_GetsNoLetter()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var room = RoomLetterRecipientsTests.NewRoom(scope, FolderType.CustomRoom);
        var client = RoomLetterRecipientsTests.Client(scope);

        await client.SendRecoveryKeyChangedAsync<RecoveryKeyCreatedNotifyAction>(scope.Tenant.OwnerId);
        await client.SendRecoveryKeyWrapsDeletedAsync(room, scope.Tenant.OwnerId);

        (await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject)).Should().BeEmpty();
        (await NotifyQueue.TakeAsync(scope.Services, room.UniqID)).Should().BeEmpty();
    }

    private static async Task<(UserInfo Former, UserInfo Owner, UserInfo Administrator, Folder<int> Room)> CastAsync(LetterScope scope)
    {
        var room = RoomLetterRecipientsTests.NewRoom(scope, FolderType.CustomRoom);
        room.SettingsPrivate = true;

        return (await RoomLetterRecipientsTests.CreateMemberAsync(scope), await RoomLetterRecipientsTests.CreateMemberAsync(scope), await RoomLetterRecipientsTests.CreateMemberAsync(scope), room);
    }

    private static void AssertEmail(NotifyRequest letter, Guid recipientId)
    {
        letter.Recipient.ID.Should().Be(recipientId.ToString());
        letter._senderNames.Should().Equal(ConfigurationConstants.NotifyEMailSenderSysName);
        letter._isNeedCheckSubscriptions.Should().BeFalse();
    }
}
