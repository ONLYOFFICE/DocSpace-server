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
/// <c>getRecoveryUserKeys</c> gives a recovery administrator the key pairs the user holds now, without their private
/// halves.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryUserKeysTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task AUserWithANewPair_IsReadWithItAlone_WithoutPrivateKeyEnc()
    {
        var scene = await RecoveryRoomOfAnother(withRecoveryKey: true);

        await _filesClient.Authenticate(scene.Member);
        await _privacyRoomApi.DeleteKeysAsync(scene.MemberKeyId, TestContext.Current.CancellationToken);

        var pair = await SetFakeKeys(Guid.NewGuid(), "member-new");

        await _filesClient.Authenticate(Owner);
        var (status, answer) = await RecoveryRoute($"users/{scene.Member.Id}/keys");

        status.Should().Be(200);
        var key = answer.EnumerateArray().Should().ContainSingle().Subject;
        key.GetProperty("id").GetGuid().Should().Be(pair.Id);
        key.GetProperty("publicKey").GetString().Should().Be(pair.PublicKey);
        key.TryGetProperty("privateKeyEnc", out _).Should().BeFalse();
    }

    [Fact]
    public async Task EachPair_CarriesTheDateTheUserReads()
    {
        var scene = await RecoveryRoomOfAnother(withRecoveryKey: true);

        await _filesClient.Authenticate(scene.Member);
        await SetFakeKeys(Guid.NewGuid(), "member-second");
        var own = (await _privacyRoomApi.GetUserKeysAsync(TestContext.Current.CancellationToken)).Response.ToDictionary(k => k.Id, k => k.Date);
        own.Values.Distinct().Should().HaveCount(2, "the two pairs were written at different times");

        await _filesClient.Authenticate(Owner);
        var (status, answer) = await RecoveryRoute($"users/{scene.Member.Id}/keys");

        status.Should().Be(200);
        answer.EnumerateArray().ToDictionary(k => k.GetProperty("id").GetGuid(), k => k.GetProperty("date").GetDateTime()).Should().BeEquivalentTo(own);
    }

    [Fact]
    public async Task AUserWithoutAKeyPair_IsAnEmptyList()
    {
        var user = await InviteContact(EmployeeType.User);
        await CreateRecoveryKeyAsOwner();

        await _filesClient.Authenticate(Owner);
        var (status, answer) = await RecoveryRoute($"users/{user.Id}/keys");

        status.Should().Be(200);
        answer.EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task Anonymous_Gets401()
    {
        var scene = await RecoveryRoomOfAnother();
        await _filesClient.Authenticate(null);

        (await RecoveryRoute($"users/{scene.Member.Id}/keys")).Status.Should().Be(401);
    }
}
