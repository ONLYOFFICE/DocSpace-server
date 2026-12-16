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
/// <c>GET</c> and <c>PUT privacyroom/recoveryKey/admins</c>: the portal owner keeps the list of recovery administrators,
/// which the owner and the listed users read. Raw HTTP: the SDK has no method for the routes yet, and a few cases send
/// bodies a typed model cannot carry.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryAdminsListTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string AdminsPath = "api/2.0/privacyroom/recoveryKey/admins";

    [Fact]
    public async Task TheOwner_SetsTheList_AndReadsItBack()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();

        var stored = await SetAdmins(first.Id, second.Id);

        stored.Status.Should().Be(200);
        stored.OwnerId.Should().Be(Owner.Id);
        stored.UserIds.Should().BeEquivalentTo([first.Id, second.Id]);
        (await ReadAdmins()).Should().BeEquivalentTo(stored);
    }

    [Fact]
    public async Task AListedAdministrator_ReadsTheList()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(first.Id, second.Id)).Status.Should().Be(200);

        await _filesClient.Authenticate(first);
        var read = await ReadAdmins();

        read.Status.Should().Be(200);
        read.OwnerId.Should().Be(Owner.Id);
        read.UserIds.Should().BeEquivalentTo([first.Id, second.Id]);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("guest")]
    [InlineData("disabled admin")]
    [InlineData("nobody")]
    public async Task SomebodyWhoIsNoActiveAdmin_Is400_AndTheListStays(string who)
    {
        var listed = await InviteMember(EmployeeType.DocSpaceAdmin);
        var id = await IdOf(who);
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(listed.Id)).Status.Should().Be(200);

        (await SetAdmins(listed.Id, id)).Status.Should().Be(400);

        (await ReadAdmins()).UserIds.Should().Equal(listed.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task SomebodyElse_CannotChangeTheList(EmployeeType? type)
    {
        var listed = await InviteMember(EmployeeType.DocSpaceAdmin);
        var caller = type is { } t ? await InviteMember(t) : listed;
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(listed.Id)).Status.Should().Be(200);

        await _filesClient.Authenticate(caller);
        (await SetAdmins()).Status.Should().Be(403);

        await _filesClient.Authenticate(Owner);
        (await ReadAdmins()).UserIds.Should().Equal(listed.Id);
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task SomebodyOutsideTheList_CannotReadIt(EmployeeType type)
    {
        var caller = await InviteMember(type);
        await CreateRecoveryKeyAsOwner();

        await _filesClient.Authenticate(caller);

        (await ReadAdmins()).Status.Should().Be(403);
    }

    [Fact]
    public async Task WithoutAKey_BothRoutesAre404_AndWithoutSigningIn401()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);

        (await SetAdmins(admin.Id)).Status.Should().Be(404);
        (await ReadAdmins()).Status.Should().Be(404);

        await _filesClient.Authenticate(null);
        (await SetAdmins(admin.Id)).Status.Should().Be(401);
        (await ReadAdmins()).Status.Should().Be(401);
    }

    [Fact]
    public async Task AHundredIdsAreTaken_AndAHundredAndOneAreRefused()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await CreateRecoveryKeyAsOwner();

        // The limit counts the ids as sent, so one active admin named many times tests it alone.
        (await SetAdmins(Enumerable.Repeat(admin.Id, 100).ToArray())).UserIds.Should().Equal(admin.Id);
        (await SetAdmins()).Status.Should().Be(200);

        (await SetAdmins(Enumerable.Repeat(admin.Id, 101).ToArray())).Status.Should().Be(400);
        (await ReadAdmins()).UserIds.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEmptyList_LeavesTheOwnerAlone()
    {
        var (first, second) = (await InviteMember(EmployeeType.DocSpaceAdmin), await InviteMember(EmployeeType.DocSpaceAdmin));
        await CreateRecoveryKeyAsOwner();
        (await SetAdmins(first.Id, second.Id)).Status.Should().Be(200);

        var emptied = await SetAdmins();

        emptied.Status.Should().Be(200);
        emptied.UserIds.Should().BeEmpty();
        await _filesClient.Authenticate(first);
        (await ReadAdmins()).Status.Should().Be(403);
    }

    [Fact]
    public async Task AnIdSentTwice_IsStoredOnce_AndTheOwnerIsLeftOut()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await CreateRecoveryKeyAsOwner();

        var stored = await SetAdmins(admin.Id, admin.Id, Owner.Id);

        stored.Status.Should().Be(200);
        stored.UserIds.Should().Equal(admin.Id);
    }

    [Theory]
    [InlineData("""{"userIds":["not-a-guid"]}""")]
    [InlineData("{}")]
    public async Task AnIdThatIsNoGuid_OrNoList_Is400(string body)
    {
        await CreateRecoveryKeyAsOwner();

        (await SendAdmins(body)).Status.Should().Be(400);
    }

    private sealed record Admins(int Status, Guid? OwnerId, List<Guid> UserIds);

    private async Task<Guid> IdOf(string who)
    {
        switch (who)
        {
            case "user":
                return (await InviteMember(EmployeeType.User)).Id;
            case "guest":
                return (await InviteMember(EmployeeType.Guest)).Id;
            case "disabled admin":
                var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
                await _peopleClient.Authenticate(Owner);
                await _userStatusApi.UpdateUserStatusAsync(
                    EmployeeStatus.Terminated,
                    new UpdateMembersRequestDto([admin.Id], resendAll: false),
                    TestContext.Current.CancellationToken);

                return admin.Id;
            default:
                return Guid.NewGuid();
        }
    }

    private Task<Admins> SetAdmins(params Guid[] userIds) => SendAdmins(JsonSerializer.Serialize(new { userIds }));

    private async Task<Admins> SendAdmins(string json)
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.PutRawAsync(AdminsPath, json, TestContext.Current.CancellationToken);

        return await Answer(raw, response);
    }

    private async Task<Admins> ReadAdmins()
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync(AdminsPath, TestContext.Current.CancellationToken);

        return await Answer(raw, response);
    }

    private static async Task<Admins> Answer(RawApiClient raw, HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            return new Admins((int)response.StatusCode, null, []);
        }

        var json = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);

        return new Admins(200, json.GetProperty("ownerId").GetGuid(), [.. json.GetProperty("userIds").EnumerateArray().Select(e => e.GetGuid())]);
    }
}
