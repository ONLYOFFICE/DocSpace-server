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

namespace ASC.Files.Tests.Tests._08_Privacy;

/// <summary>
/// <c>PUT /files/{fileId}/access</c>: bodies of the file key request that must be refused with 400 and leave the stored keys
/// as they were. No bug number is known for any of them yet.
/// </summary>
[Trait("Category", "Bug")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomFileKeyPayloadTests(AspireAppFixture fixture) : PrivateRoomContentTestBase(fixture)
{
    private async Task<int> FileInPrivateRoom()
    {
        var room = await OwnerRoom();

        return (await UploadBytes(room)).Id;
    }

    [Fact]
    public async Task ABlankPrivateKeyEnc_IsRefusedWith400_AndKeepsTheExistingKey()
    {
        var file = await FileInPrivateRoom();
        await IssueFileKey(file, Owner.Id, "real-key");
        (await FileKeyValues(file)).Should().Equal("real-key");

        var status = await IssueFileKeyStatus(file, Owner.Id, string.Empty);
        var stored = await FileKeyValues(file);

        stored.Should().Equal("real-key");
        status.Should().Be(400);
    }

    [Fact]
    public async Task AMissingPrivateKeyEnc_IsRefusedWith400()
    {
        var file = await FileInPrivateRoom();
        (await FileKeyValues(file)).Should().BeEmpty("setup: no keys");

        var status = await StatusOf(() => _filesApi.SetEncryptionInfoWithHttpInfoAsync(
            file, [new AccessRequestKeyDto(Owner.Id, Guid.Empty)], TestContext.Current.CancellationToken));
        var stored = await FileKeyValues(file);

        stored.Should().BeEmpty();
        status.Should().Be(400);
    }

    [Fact]
    public async Task TheSameAccountTwiceInOneRequest_IsRefusedWith400()
    {
        var file = await FileInPrivateRoom();
        (await FileKeyValues(file)).Should().BeEmpty("setup: no keys");

        var exception = await Assert.ThrowsAsync<ApiException>(() => _filesApi.SetEncryptionInfoAsync(
            file,
            [new AccessRequestKeyDto(Owner.Id, Guid.Empty, "d1"), new AccessRequestKeyDto(Owner.Id, Guid.Empty, "d2")],
            TestContext.Current.CancellationToken));
        var stored = await FileKeyValues(file);

        stored.Should().BeEmpty();
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().NotContain("DbFileKeys");
    }

    [Fact]
    public async Task APublicKeyIdOfAKeyTheAccountDoesNotOwn_IsRefusedWith400()
    {
        var file = await FileInPrivateRoom();
        (await FileKeyValues(file)).Should().BeEmpty("setup: no keys");

        var status = await StatusOf(() => _filesApi.SetEncryptionInfoWithHttpInfoAsync(
            file, [new AccessRequestKeyDto(Owner.Id, Guid.Parse("22222222-2222-2222-2222-222222222222"), "k")], TestContext.Current.CancellationToken));
        var stored = await FileKeyValues(file);

        stored.Should().BeEmpty();
        status.Should().Be(400);
    }
}
