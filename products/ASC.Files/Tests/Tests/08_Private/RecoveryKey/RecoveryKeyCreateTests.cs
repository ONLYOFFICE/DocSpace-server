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
/// <c>POST privacyroom/recoveryKey</c> (createRecoveryKey): the portal owner or a listed recovery administrator creates the key, once per portal.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyCreateTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task Owner_CreatesTheKey_WithAnIdTheServerIssued()
    {
        var publicKey = NewPublicKey();

        var key = await CreateRecoveryKeyAsOwner(publicKey);

        key.GetProperty("id").GetGuid().Should().NotBe(Guid.Empty);
        key.GetProperty("publicKey").GetString().Should().Be(publicKey);
        key.GetProperty("state").GetString().Should().Be("active");
    }

    [Theory]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.User)]
    [InlineData(EmployeeType.Guest)]
    public async Task SomebodyElse_IsRefused_AndNoKeyIsCreated(EmployeeType employeeType)
    {
        var caller = await InviteMember(employeeType);
        await _filesClient.Authenticate(caller);
        RecoveryCaller = caller;

        var (status, answer) = await CreateRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(403);
        answer.GetRawText().Should().NotContain("RecoveryKeyPassword", "the role is refused, not the password");
        (await RecoveryKeyInSettings()).Should().BeNull();
    }

    [Fact]
    public async Task SecondKey_Is409_AndTheFirstIsKept()
    {
        var first = await CreateRecoveryKeyAsOwner();

        var (status, _) = await CreateRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(409);
        var reported = (await RecoveryKeyInSettings())!.Value;
        reported.GetProperty("id").GetGuid().Should().Be(first.GetProperty("id").GetGuid());
        reported.GetProperty("publicKey").GetString().Should().Be(first.GetProperty("publicKey").GetString());
    }

    [Fact]
    public async Task TwoCreationsAtOnce_GiveOneKey_AndOne409()
    {
        await _filesClient.Authenticate(Owner);

        var both = await Task.WhenAll(
            CreateRecoveryKey(new { publicKey = NewPublicKey() }),
            CreateRecoveryKey(new { publicKey = NewPublicKey() }));

        both.Select(r => r.Status).Should().BeEquivalentTo([201, 409]);
        var created = both.Single(r => r.Status == 201).Response;
        (await RecoveryKeyInSettings())!.Value.GetProperty("id").GetGuid().Should().Be(created.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        await _filesClient.Authenticate(null);

        var (status, _) = await CreateRecoveryKey(new { publicKey = NewPublicKey() });

        status.Should().Be(401);
    }
}
