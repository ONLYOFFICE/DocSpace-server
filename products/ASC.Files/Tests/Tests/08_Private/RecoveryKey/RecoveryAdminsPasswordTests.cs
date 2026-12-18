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
/// The caller's password of <c>PUT privacyroom/recoveryKey/admins</c>: a wrong one 403, a missing or empty one 400, the
/// right one changes the list. A list refused for its shape is answered 400 before the password and is not counted, an id
/// that is no active DocSpace admin after it.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryAdminsPasswordTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private static string WrongPassword => Initializer.GetClientPassword("not the owner's password");

    private string RightPassword => Initializer.GetClientPassword(Owner.Password);

    [Fact]
    public async Task AWrongPassword_Is403_AndTheListStays()
    {
        var (listed, other) = await Arrange();

        (await Send(new { userIds = new[] { other }, passwordHash = WrongPassword })).Status.Should().Be(403);

        (await StoredAdmins()).Should().Equal(listed);
        // The SDK throws on 401, so this read fails if the wrong password ended the owner's session.
        await _foldersApi.GetMyFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("empty")]
    [InlineData("null")]
    public async Task AMissingOrEmptyPassword_Is400_AndTheListStays(string passwordHash)
    {
        var (listed, other) = await Arrange();
        var value = passwordHash switch { "absent" => "", "empty" => ",\"passwordHash\":\"\"", _ => ",\"passwordHash\":null" };

        (await SendAdmins($$"""{"userIds":["{{other}}"]{{value}}}""")).Status.Should().Be(400);

        (await StoredAdmins()).Should().Equal(listed);
    }

    [Fact]
    public async Task ARightPassword_ChangesTheList()
    {
        var (_, other) = await Arrange();

        var stored = await Send(new { userIds = new[] { other }, passwordHash = RightPassword });

        stored.Status.Should().Be(200);
        (await StoredAdmins()).Should().Equal(other);
    }

    /// <summary>
    /// Five ids are refused with a wrong password as 400 and not counted, so one wrong attempt less than the limit still
    /// leaves room for the right password; an id that is no active DocSpace admin is 403 with a wrong password and 400
    /// with the right one.
    /// </summary>
    [Fact]
    public async Task AListRefusedForItsShape_Is400BeforeThePassword_AndAnInactiveIdAfterIt()
    {
        var (listed, other) = await Arrange();
        var five = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var user = (await InviteMember(EmployeeType.User)).Id;
        await _filesClient.Authenticate(Owner);

        (await Send(new { userIds = five, passwordHash = WrongPassword })).Status.Should().Be(400);
        (await Send(new { userIds = new[] { user }, passwordHash = WrongPassword })).Status.Should().Be(403);
        var attempts = await AttemptCount();
        await _filesClient.Authenticate(Owner);
        for (var i = 0; i < attempts - 2; i++)
        {
            (await Send(new { userIds = new[] { other }, passwordHash = WrongPassword })).Status.Should().Be(403);
        }

        (await Send(new { userIds = new[] { user }, passwordHash = RightPassword })).Status.Should().Be(400);
        (await StoredAdmins()).Should().Equal(listed);
        (await Send(new { userIds = new[] { other }, passwordHash = RightPassword })).Status.Should().Be(200);
    }

    /// <summary>Two DocSpace admins, the first stored as the list by the owner, who stays signed in.</summary>
    private async Task<(Guid Listed, Guid Other)> Arrange()
    {
        var (listed, other) = ((await InviteMember(EmployeeType.DocSpaceAdmin)).Id, (await InviteMember(EmployeeType.DocSpaceAdmin)).Id);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(listed)).Status.Should().Be(200);

        return (listed, other);
    }

    private Task<Admins> Send(object body) => SendAdmins(JsonSerializer.Serialize(body));
}
