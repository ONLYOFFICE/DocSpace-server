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
/// The recovery key is created and replaced by the portal owner or a recovery administrator of the stored list, each with
/// their own password; the wrong attempts of one caller do not block another.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyManagersTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string RefusedType = "ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException";
    private const string BlockedType = "ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException";

    [Fact]
    public async Task AListedAdministrator_CreatesAndReplacesTheKey()
    {
        await ListedAdministrator();

        var (created, first) = await CreateRecoveryKey(new { publicKey = NewPublicKey() });
        created.Should().Be(201, first.ToString());
        var publicKey = NewPublicKey();
        var (replaced, second) = await ReplaceRecoveryKey(new { publicKey });

        replaced.Should().Be(200, second.ToString());
        second.GetProperty("id").GetGuid().Should().NotBe(first.GetProperty("id").GetGuid());
        (await RecoveryKeyInSettings())!.Value.GetProperty("publicKey").GetString().Should().Be(publicKey);
    }

    [Fact]
    public async Task AnAdministratorWithTheOwnersPassword_Is403()
    {
        await ListedAdministrator();

        var (status, answer) = await CreateRecoveryKey(new { publicKey = NewPublicKey(), passwordHash = Initializer.GetClientPassword(Owner.Password) });

        status.Should().Be(403);
        ErrorType(answer).Should().Be(RefusedType);
        (await RecoveryKeyInSettings()).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAdministratorOffTheList_Is403_AndChangesNothing(bool replace)
    {
        var listed = await InviteMember(EmployeeType.DocSpaceAdmin);
        var other = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(listed.Id)).Status.Should().Be(200);
        var former = replace ? (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid() : (Guid?)null;
        await _filesClient.Authenticate(other);
        RecoveryCaller = other;

        var body = new { publicKey = NewPublicKey() };
        var (status, answer) = replace ? await ReplaceRecoveryKey(body) : await CreateRecoveryKey(body);

        status.Should().Be(403);
        ErrorType(answer).Should().NotBe(RefusedType);
        var stored = await RecoveryKeyInSettings();
        (stored.HasValue ? stored.Value.GetProperty("id").GetGuid() : (Guid?)null).Should().Be(former);
    }

    [Fact]
    public async Task TheAttemptsOfOneCaller_DoNotBlockAnother()
    {
        var admin = await ListedAdministrator();
        var wrong = Initializer.GetClientPassword("not the administrator's password");
        var attempts = await AttemptCount();
        await _filesClient.Authenticate(admin);
        for (var i = 0; i < attempts; i++)
        {
            (await CreateRecoveryKey(new { publicKey = NewPublicKey(), passwordHash = wrong })).Status.Should().Be(403);
        }

        ErrorType((await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Response).Should().Be(BlockedType);

        RecoveryCaller = null;
        await _filesClient.Authenticate(Owner);
        var (status, response) = await CreateRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(201, response.ToString());
    }

    /// <summary>A DocSpace admin stored as the only recovery administrator, signed in as the caller of the routes.</summary>
    private async Task<User> ListedAdministrator()
    {
        var admin = await InviteMember(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);
        await _filesClient.Authenticate(admin);
        RecoveryCaller = admin;

        return admin;
    }
}
