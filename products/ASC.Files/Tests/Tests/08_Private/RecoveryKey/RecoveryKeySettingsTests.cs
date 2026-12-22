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


namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// <c>getFilesSettings</c> reports the recovery key as <c>recoveryKey</c> to every signed-in caller, and to nobody
/// while the portal has none. <c>isRecoveryAdmin</c> is true for a recovery administrator and absent for anybody else.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeySettingsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task PortalWithoutAKey_HasNoField()
    {
        await _filesClient.Authenticate(Owner);

        (await RecoveryKeyInSettings()).Should().BeNull();
    }

    [Theory]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task ACreatedKey_IsReportedToEverySignedInCaller(EmployeeType employeeType)
    {
        var caller = await InviteMember(employeeType);
        var created = await CreateRecoveryKeyAsOwner();

        await _filesClient.Authenticate(caller);
        var reported = (await RecoveryKeyInSettings())!.Value;

        reported.GetProperty("id").GetGuid().Should().Be(created.GetProperty("id").GetGuid());
        reported.GetProperty("publicKey").GetString().Should().Be(created.GetProperty("publicKey").GetString());
        reported.GetProperty("state").GetString().Should().Be("active");
    }

    [Fact]
    public async Task AVisitorOfALink_WhoIsNotSignedIn_GetsNoField()
    {
        await _filesClient.Authenticate(Owner);
        var room = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest recovery key link", roomType: RoomType.PublicRoom), TestContext.Current.CancellationToken)).Response;
        var link = (await _roomsApi.GetRoomsPrimaryExternalLinkAsync(room.Id, TestContext.Current.CancellationToken)).Response;
        await CreateRecoveryKeyAsOwner();

        await _filesClient.Authenticate(null);
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, link.SharedLink.RequestToken);
        JsonElement settings;
        try
        {
            settings = await FilesSettingsJson();
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }

        settings.TryGetProperty("extsDocument", out _).Should().BeTrue("the visitor reads the settings");
        settings.TryGetProperty("recoveryKey", out _).Should().BeFalse();
    }

    [Fact]
    public async Task EveryOtherField_IsTheSameAsBeforeTheKey()
    {
        await _filesClient.Authenticate(Owner);
        var before = (await FilesSettingsJson()).ToString();

        await CreateRecoveryKeyAsOwner();
        var after = JsonNode.Parse((await FilesSettingsJson()).GetRawText())!.AsObject();
        after.Remove("recoveryKey").Should().BeTrue();

        JsonNode.DeepEquals(JsonNode.Parse(before), after).Should().BeTrue();
    }

    [Fact]
    public async Task OnlyARecoveryAdministrator_ReadsIsRecoveryAdminTrue()
    {
        var (listed, unlisted) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        var user = await InviteMember(EmployeeType.User);
        var created = await CreateRecoveryKeyAsOwner();
        (await SetAdmins(listed.Id)).Status.Should().Be(200);

        created.GetProperty("isRecoveryAdmin").GetBoolean().Should().BeTrue("the portal owner created the key");
        (await IsRecoveryAdminInSettings(Owner)).Should().BeTrue();
        (await IsRecoveryAdminInSettings(listed)).Should().BeTrue();
        (await IsRecoveryAdminInSettings(unlisted)).Should().BeNull("the field is absent for anybody else");
        (await IsRecoveryAdminInSettings(user)).Should().BeNull();
    }

    [Fact]
    public async Task ADisabledKey_IsDescribedToRecoveryAdministratorsAlone()
    {
        var (listed, unlisted) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        var user = await InviteMember(EmployeeType.User);
        var created = await CreateRecoveryKeyAsOwner();
        (await SetAdmins(listed.Id)).Status.Should().Be(200);
        var id = created.GetProperty("id").GetGuid();
        string[] described = ["disabledBy", "disabledOn", "deletesOn"];
        (await RecoveryKeyInSettings())!.Value.EnumerateObject().Select(p => p.Name).Should().NotContain(described, "the key is active");

        var (status, answer) = await SetKeyState("disable", id);
        status.Should().Be(200);

        foreach (var caller in new[] { Owner, listed })
        {
            await _filesClient.Authenticate(caller);
            var key = (await RecoveryKeyInSettings())!.Value;
            JsonNode.DeepEquals(JsonNode.Parse(key.GetRawText()), JsonNode.Parse(answer.GetRawText())).Should().BeTrue("the settings report the key as the answer did");
            key.GetProperty("disabledBy").GetGuid().Should().Be(Owner.Id);
        }

        foreach (var caller in new[] { unlisted, user })
        {
            await _filesClient.Authenticate(caller);
            var key = (await RecoveryKeyInSettings())!.Value;
            key.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("id", "publicKey", "state", "createdOn");
            key.GetProperty("id").GetGuid().Should().Be(id);
            key.GetProperty("publicKey").GetString().Should().Be(created.GetProperty("publicKey").GetString());
            key.GetProperty("state").GetString().Should().Be("disabled");
        }
    }

    /// <summary>
    /// The key was replaced while a file had a wrap: everybody signed in reads the former id with its mark, and a recovery
    /// administrator also the former key of the change that is not finished.
    /// </summary>
    [Fact]
    public async Task DuringAChange_MembersReadTheFormerId_AndRecoveryAdministratorsTheFormerKey()
    {
        var (listed, unlisted) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        var scene = await SceneWithRecoveryKey();
        (await SetAdmins(listed.Id)).Status.Should().Be(200);
        var formerPublicKey = (await RecoveryKeyInSettings())!.Value.GetProperty("publicKey").GetString();
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).Status.Should().Be(200);

        var (status, answer) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey(), phraseMayBeKnown = true });
        status.Should().Be(200, answer.ToString());

        foreach (var caller in new[] { Owner, listed })
        {
            await _filesClient.Authenticate(caller);
            var key = (await RecoveryKeyInSettings())!.Value;
            JsonNode.DeepEquals(JsonNode.Parse(key.GetRawText()), JsonNode.Parse(answer.GetRawText())).Should().BeTrue("the settings report the key as the answer did");
            FormerKeys(key).Should().Equal((scene.KeyId, true));
            key.GetProperty("deletionDelay").GetInt64().Should().Be(7 * 24 * 60 * 60);
            var former = key.GetProperty("formerKey");
            former.GetProperty("id").GetGuid().Should().Be(scene.KeyId);
            former.GetProperty("publicKey").GetString().Should().Be(formerPublicKey);
            former.GetProperty("changedOn").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        }

        foreach (var caller in new[] { unlisted, scene.Creator })
        {
            await _filesClient.Authenticate(caller);
            var key = (await RecoveryKeyInSettings())!.Value;
            key.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("id", "publicKey", "state", "createdOn", "formerKeys");
            FormerKeys(key).Should().Equal((scene.KeyId, true));
        }
    }

    [Fact]
    public async Task KeysReplacedWithoutWraps_AreNamedOldestFirst_AndNoChangeIsOpen()
    {
        var first = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        var second = (await ReplaceRecoveryKey(new { publicKey = NewPublicKey(), phraseMayBeKnown = true })).Response.GetProperty("id").GetGuid();
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);

        var key = (await RecoveryKeyInSettings())!.Value;

        FormerKeys(key).Should().Equal((first, true), (second, false));
        key.TryGetProperty("formerKey", out _).Should().BeFalse();
    }

    [Fact]
    public async Task TheTimeOfTheCreation_StaysOverChangesOfTheState_AndANewKeyHasItsOwn()
    {
        var created = await CreateRecoveryKeyAsOwner();
        var id = created.GetProperty("id").GetGuid();
        var createdOn = created.GetProperty("createdOn").GetDateTimeOffset();
        createdOn.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        created.EnumerateObject().Select(p => p.Name).Should().NotContain(["formerKeys", "formerKey"]);

        (await SetKeyState("disable", id)).Response.GetProperty("createdOn").GetDateTimeOffset().Should().Be(createdOn);
        (await SetKeyState("enable", id)).Response.GetProperty("createdOn").GetDateTimeOffset().Should().Be(createdOn);
        var (_, replaced) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });

        replaced.GetProperty("createdOn").GetDateTimeOffset().Should().BeAfter(createdOn);
    }

    [Fact]
    public async Task AListedAdministrator_ReadsTheRoleBeforeTheKey_AndNobodyElseDoes()
    {
        var (listed, unlisted) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        var user = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(listed.Id)).Status.Should().Be(200);

        (await RoleWithoutAKey(listed)).Should().BeTrue();
        (await RecoveryKeyInSettings()).Should().BeNull("the portal has no key yet");
        (await RoleWithoutAKey(Owner)).Should().BeNull("the owner knows the role from the profile");
        (await RoleWithoutAKey(unlisted)).Should().BeNull();
        (await RoleWithoutAKey(user)).Should().BeNull();

        await _filesClient.Authenticate(listed);
        RecoveryCaller = listed;
        (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(201);
        (await RoleWithoutAKey(listed)).Should().BeNull("with a key the role is in recoveryKey");
        (await IsRecoveryAdminInSettings(listed)).Should().BeTrue();
    }

    [Fact]
    public async Task APortalWithoutAList_HasNeitherField()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);

        foreach (var caller in new[] { Owner, admin })
        {
            (await RoleWithoutAKey(caller)).Should().BeNull();
            (await RecoveryKeyInSettings()).Should().BeNull();
        }
    }

    private static List<(Guid Id, bool PhraseMayBeKnown)> FormerKeys(JsonElement key) =>
        [.. key.GetProperty("formerKeys").EnumerateArray().Select(k => (k.GetProperty("id").GetGuid(), k.GetProperty("phraseMayBeKnown").GetBoolean()))];

    /// <summary>The <c>isRecoveryAdmin</c> of the settings answer itself, read as <paramref name="caller"/>; null when absent.</summary>
    private async Task<bool?> RoleWithoutAKey(User caller)
    {
        await _filesClient.Authenticate(caller);
        var settings = await FilesSettingsJson();

        return settings.TryGetProperty("isRecoveryAdmin", out var value) && value.ValueKind != JsonValueKind.Null ? value.GetBoolean() : null;
    }

    private async Task<bool?> IsRecoveryAdminInSettings(User caller)
    {
        await _filesClient.Authenticate(caller);
        var key = (await RecoveryKeyInSettings())!.Value;

        return key.TryGetProperty("isRecoveryAdmin", out var value) && value.ValueKind != JsonValueKind.Null ? value.GetBoolean() : null;
    }
}
