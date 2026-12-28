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
/// Who the Files notify client queues a letter about the recovery key for, on the letter host's real services
/// (<see cref="RoomLetterRecipientsTests"/>): the former owner of a room that got another owner, the portal owner
/// and the recovery administrators about a change somebody else made, and a new portal owner about the key. One e-mail with no subscription check; none to a disabled account or to the one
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
    public async Task ARecipient_GetsOneEmailForEachChange_SomebodyElseMade()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var (_, _, administrator, room) = await CastAsync(scope);
        var client = RoomLetterRecipientsTests.Client(scope);

        await client.SendRecoveryKeyChangedAsync<RecoveryKeyCreatedNotifyAction>(scope.Tenant.OwnerId, administrator.Id);
        await client.SendRecoveryKeyChangedAsync<RecoveryKeyReplacedNotifyAction>(scope.Tenant.OwnerId, administrator.Id);
        await client.SendRecoveryKeyChangedAsync<RecoveryKeyAdminsChangedNotifyAction>(scope.Tenant.OwnerId, administrator.Id);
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

        await client.SendRecoveryKeyChangedAsync<RecoveryKeyCreatedNotifyAction>(scope.Tenant.OwnerId, scope.Tenant.OwnerId);
        await client.SendRecoveryKeyWrapsDeletedAsync(room, scope.Tenant.OwnerId);

        (await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject)).Should().BeEmpty();
        (await NotifyQueue.TakeAsync(scope.Services, room.UniqID)).Should().BeEmpty();
    }

    [Fact]
    public async Task ADisabledKey_IsToldToEveryRecipientButTheCaller_WithTheDateInTheirLanguage()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var (listed, _, administrator, _) = await CastAsync(scope);
        listed.CultureName = "de";
        await scope.Services.GetRequiredService<UserManager>().UpdateUserInfoAsync(listed, notifyWebSocket: false);
        var deletesOn = new DateTime(2030, 3, 5, 14, 7, 0, DateTimeKind.Utc);

        foreach (var recipientId in new[] { scope.Tenant.OwnerId, listed.Id, administrator.Id })
        {
            await RoomLetterRecipientsTests.Client(scope).SendRecoveryKeyDisabledAsync(recipientId, deletesOn, administrator.Id);
        }

        var letters = await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject);
        letters.Should().HaveCount(2).And.AllSatisfy(l => l.NotifyAction.Should().BeOfType<RecoveryKeyDisabledNotifyAction>());
        AssertEmail(letters[0], scope.Tenant.OwnerId);
        AssertEmail(letters[1], listed.Id);
        letters[1].Arguments.Should().Contain(a => a.Tag == NotifyConstants.TagDeletesOn && (a.Value as string) == "Dienstag, 5. März 2030 14:07 UTC");
    }

    [Fact]
    public async Task ThePortalOwner_IsToldOnce_ThatTheDeletionIsNear()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var manager = scope.Services.GetRequiredService<RecoveryKeyManager>();
        var settings = scope.Services.GetRequiredService<SettingsManager>();
        await settings.SaveAsync(new RecoveryKeySettings { Id = Guid.NewGuid(), PublicKey = "public-key-of-the-portal", State = RecoveryKeyState.Disabled, DeletesOn = DateTime.UtcNow.AddHours(23) });
        try
        {
            await manager.RunDeletionPassAsync();
            await manager.RunDeletionPassAsync();
        }
        finally
        {
            await settings.SaveAsync(new RecoveryKeySettings());
        }

        var letter = (await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject)).Should().ContainSingle().Subject;
        letter.NotifyAction.Should().BeOfType<RecoveryKeyDeletionNearNotifyAction>();
        AssertEmail(letter, scope.Tenant.OwnerId);
    }

    [Fact]
    public async Task ANoticeThatCannotBeQueued_IsQueuedByTheNextPass()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var settings = scope.Services.GetRequiredService<SettingsManager>();
        await settings.SaveAsync(new RecoveryKeySettings { Id = Guid.NewGuid(), PublicKey = "public-key-of-the-portal", State = RecoveryKeyState.Disabled, DeletesOn = DateTime.UtcNow.AddHours(23) });
        try
        {
            try
            {
                await ManagerWithoutTheFirstLetter(scope).RunDeletionPassAsync();
            }
            catch (InvalidOperationException)
            {
                // the background service logs the failure of a portal and goes on
            }

            (await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject)).Should().BeEmpty();

            await scope.Services.GetRequiredService<RecoveryKeyManager>().RunDeletionPassAsync();
        }
        finally
        {
            await settings.SaveAsync(new RecoveryKeySettings());
        }

        (await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject)).Should().ContainSingle()
            .Which.NotifyAction.Should().BeOfType<RecoveryKeyDeletionNearNotifyAction>();
    }

    [Fact]
    public async Task EachChangeOfAnAdministrator_TellsThePortalOwnerAndTheOtherListedAdministrators()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var manager = scope.Services.GetRequiredService<RecoveryKeyManager>();
        await WithListedAdministratorsAsync(scope, async (caller, other) =>
        {
            var created = await manager.CreateAsync(PublicKey(), Password);
            var key = await manager.ReplaceAsync(created.Id, PublicKey(), Password, phraseMayBeKnown: false);
            await manager.SetAdminsAsync([caller.Id], Password);
            await manager.SetAdminsAsync([caller.Id, other.Id], Password);
            await manager.DisableAsync(key.Id, Password);

            var letters = await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject);
            letters.Select(l => (l.NotifyAction.GetType(), l.Recipient.ID)).Should().Equal(
                (typeof(RecoveryKeyCreatedNotifyAction), $"{scope.Tenant.OwnerId}"),
                (typeof(RecoveryKeyCreatedNotifyAction), $"{other.Id}"),
                (typeof(RecoveryKeyReplacedNotifyAction), $"{scope.Tenant.OwnerId}"),
                (typeof(RecoveryKeyReplacedNotifyAction), $"{other.Id}"),
                (typeof(RecoveryKeyAdminsChangedNotifyAction), $"{scope.Tenant.OwnerId}"),
                (typeof(RecoveryKeyAdminsChangedNotifyAction), $"{scope.Tenant.OwnerId}"),
                (typeof(RecoveryKeyAdminsChangedNotifyAction), $"{other.Id}"),
                (typeof(RecoveryKeyDisabledNotifyAction), $"{scope.Tenant.OwnerId}"),
                (typeof(RecoveryKeyDisabledNotifyAction), $"{other.Id}"));
        });
    }

    [Fact]
    public async Task EachChangeOfThePortalOwner_TellsTheListedAdministrators_AndNotTheOneWhoLeftTheList()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var manager = scope.Services.GetRequiredService<RecoveryKeyManager>();
        var settings = scope.Services.GetRequiredService<SettingsManager>();
        await WithListedAdministratorsAsync(scope, async (first, second) =>
        {
            var security = scope.Services.GetRequiredService<SecurityContext>();
            await security.SetUserPasswordHashAsync(scope.Tenant.OwnerId, Password);
            await security.AuthenticateMeWithoutCookieAsync(scope.Tenant.Id, scope.Tenant.OwnerId);

            var publicKey = PublicKey();
            var created = await manager.CreateAsync(PublicKey(), Password);
            await manager.ReplaceAsync(created.Id, publicKey, Password, phraseMayBeKnown: false);
            // The same key and the same list again change nothing, so they tell nobody.
            await manager.ReplaceAsync(created.Id, publicKey, Password, phraseMayBeKnown: false);
            await manager.SetAdminsAsync([first.Id, second.Id], Password);
            await settings.SaveAsync(new RecoveryKeyAdminsSettings { UserIds = [first.Id] });
            await manager.SetAdminsAsync([second.Id], Password);

            var letters = await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject);
            letters.Select(l => (l.NotifyAction.GetType(), l.Recipient.ID)).Should().Equal(
                (typeof(RecoveryKeyCreatedNotifyAction), $"{first.Id}"),
                (typeof(RecoveryKeyCreatedNotifyAction), $"{second.Id}"),
                (typeof(RecoveryKeyReplacedNotifyAction), $"{first.Id}"),
                (typeof(RecoveryKeyReplacedNotifyAction), $"{second.Id}"),
                (typeof(RecoveryKeyAdminsChangedNotifyAction), $"{second.Id}"));
        });
    }

    [Fact]
    public async Task ALetterThatCannotBeQueued_DoesNotStopTheOtherLetters_NorTheChange()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        await WithListedAdministratorsAsync(scope, async (_, other) =>
        {
            var key = await scope.Services.GetRequiredService<RecoveryKeyManager>().CreateAsync(PublicKey(), Password);
            await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject);

            (await ManagerWithoutTheFirstLetter(scope).DisableAsync(key.Id, Password)).State.Should().Be(RecoveryKeyState.Disabled);

            (await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject)).Should().ContainSingle()
                .Which.Recipient.ID.Should().Be($"{other.Id}", "the owner's letter is the first one");
        });
    }

    [Fact]
    public async Task ALetterAboutTheListThatCannotBeQueued_DoesNotStopTheOtherLetters_NorTheChange()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        await WithListedAdministratorsAsync(scope, async (caller, other) =>
        {
            await scope.Services.GetRequiredService<SettingsManager>().SaveAsync(new RecoveryKeyAdminsSettings { UserIds = [caller.Id] });

            (await ManagerWithoutTheFirstLetter(scope).SetAdminsAsync([caller.Id, other.Id], Password)).UserIds.Should().BeEquivalentTo([caller.Id, other.Id]);

            (await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject)).Should().ContainSingle()
                .Which.Recipient.ID.Should().Be($"{other.Id}", "the owner's letter is the first one");
        });
    }

    [Fact]
    public async Task ANewPortalOwner_IsToldAboutTheKey_OnlyWhenThePortalHasOne()
    {
        using var scope = await RoomLetterRecipientsTests.OpenScopeAsync();
        var ownerId = scope.Tenant.OwnerId;
        var member = await RoomLetterRecipientsTests.CreateMemberAsync(scope);
        var manager = scope.Services.GetRequiredService<RecoveryKeyManager>();
        var settings = scope.Services.GetRequiredService<SettingsManager>();

        await manager.TellNewOwnerAsync(ownerId);
        (await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject)).Should().BeEmpty();

        var key = new RecoveryKeySettings { Id = Guid.NewGuid(), PublicKey = "public-key-of-the-portal" };
        await settings.SaveAsync(key);
        try
        {
            await manager.TellNewOwnerAsync(ownerId);
            await settings.SaveAsync(key with { State = RecoveryKeyState.Disabled, DeletesOn = new DateTime(2030, 3, 5, 14, 7, 0, DateTimeKind.Utc) });
            await manager.TellNewOwnerAsync(ownerId);

            // The portal was handed over again before the change was handled: this user does not own it any more.
            await manager.TellNewOwnerAsync(member.Id);

            // From its date on the key is about to be gone, and nobody can enable it.
            await settings.SaveAsync(key with { State = RecoveryKeyState.Disabled, DeletesOn = DateTime.UtcNow.AddSeconds(-1) });
            await manager.TellNewOwnerAsync(ownerId);
        }
        finally
        {
            await settings.SaveAsync(new RecoveryKeySettings());
        }

        var letters = await NotifyQueue.TakeAsync(scope.Services, FilesNotifyClient.RecoveryKeyObject);
        letters.Should().HaveCount(2).And.AllSatisfy(letter =>
        {
            letter.NotifyAction.Should().BeOfType<RecoveryKeyExistsNotifyAction>();
            AssertEmail(letter, ownerId);
            letter.Arguments.Select(a => a.Value as string).Should().NotContain(v => v != null && v.Contains(key.PublicKey));
        });
        letters[0].Arguments.Should().Contain(a => a.Tag == NotifyConstants.TagDeletesOn && (a.Value as string) == "");
        letters[1].Arguments.Should().Contain(a => a.Tag == NotifyConstants.TagDeletesOn && ((string)a.Value).Contains("2030"));
    }

    private const string Password = "password-hash-of-the-caller";

    private static string PublicKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// Runs <paramref name="act"/> signed in as the first of two DocSpace admins the portal lists as recovery
    /// administrators; the portal has no key before it and none after it.
    /// </summary>
    private static async Task WithListedAdministratorsAsync(LetterScope scope, Func<UserInfo, UserInfo, Task> act)
    {
        var users = scope.Services.GetRequiredService<UserManager>();
        var security = scope.Services.GetRequiredService<SecurityContext>();
        var settings = scope.Services.GetRequiredService<SettingsManager>();
        var (caller, other) = (await RoomLetterRecipientsTests.CreateMemberAsync(scope), await RoomLetterRecipientsTests.CreateMemberAsync(scope));
        await users.AddUserIntoGroupAsync(caller.Id, Constants.GroupAdmin.ID, notifyWebSocket: false);
        await users.AddUserIntoGroupAsync(other.Id, Constants.GroupAdmin.ID, notifyWebSocket: false);
        await security.SetUserPasswordHashAsync(caller.Id, Password);
        await settings.SaveAsync(new RecoveryKeyAdminsSettings { UserIds = [caller.Id, other.Id] });
        try
        {
            await security.AuthenticateMeWithoutCookieAsync(scope.Tenant.Id, caller.Id);
            await act(caller, other);
        }
        finally
        {
            await settings.SaveAsync(new RecoveryKeyAdminsSettings());
            await settings.SaveAsync(new RecoveryKeySettings());
        }
    }

    /// <summary>The manager of the scope with a notify client that fails to make its first letter.</summary>
    private static RecoveryKeyManager ManagerWithoutTheFirstLetter(LetterScope scope) =>
        ActivatorUtilities.CreateInstance<RecoveryKeyManager>(scope.Services,
            ActivatorUtilities.CreateInstance<FilesNotifyClient>(scope.Services, new FirstLetterFails(scope.Services)));

    private sealed class FirstLetterFails(IServiceProvider services) : IServiceProvider
    {
        private bool _failed;

        public object? GetService(Type serviceType)
        {
            if (_failed || !serviceType.IsAssignableTo(typeof(NotifyAction)))
            {
                return services.GetService(serviceType);
            }

            _failed = true;

            throw new InvalidOperationException("the letter cannot be made");
        }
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
