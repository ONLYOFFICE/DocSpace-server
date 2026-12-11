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
/// <c>POST files/access/own</c>: at most 200 numeric ids, a repeated id counted once; anything else is 400.
/// Malformed bodies go raw: a typed model cannot carry them.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class FileKeysBatchReadLimitsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private static int[] Ids(int count) => [.. Enumerable.Range(1, count).Select(i => int.MaxValue - i)];

    [Fact]
    public async Task TwoHundredIds_AreAnswered_OneEach()
    {
        await _filesClient.Authenticate(Owner);

        var (status, items) = await ReadBatch(Ids(200));

        status.Should().Be(200);
        items.GetArrayLength().Should().Be(200);
    }

    [Fact]
    public async Task TwoHundredAndOneIds_Are400()
    {
        await _filesClient.Authenticate(Owner);

        (await ReadBatch(Ids(201))).Status.Should().Be(400);
    }

    [Fact]
    public async Task AnEmptyList_Is200WithAnEmptyList()
    {
        await _filesClient.Authenticate(Owner);

        var (status, items) = await ReadBatch();

        status.Should().Be(200);
        items.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task AnIdNamedTwice_GetsOneItem()
    {
        var roomId = await OwnerRoom();
        var fileId = await UploadEncryptedFile(roomId, "twice.docx");

        var (status, items) = await ReadBatch(fileId, fileId);

        status.Should().Be(200);
        items.GetArrayLength().Should().Be(1);
    }

    [Theory]
    [InlineData("""{"fileIds":["not a number"]}""")]
    [InlineData("{}")]
    public async Task AnIdThatIsNotANumber_OrNoList_Is400(string body)
    {
        await _filesClient.Authenticate(Owner);

        (await SendBatch(HttpMethod.Post, "api/2.0/files/access/own", body)).Status.Should().Be(400);
    }
}
