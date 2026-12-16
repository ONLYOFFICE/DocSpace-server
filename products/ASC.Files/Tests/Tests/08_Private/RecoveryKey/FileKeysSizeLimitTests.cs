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
/// <c>privateKeyEnc</c> of an entry of <c>PUT files/{fileId}/access</c> and of an item of <c>PUT files/access</c> holds
/// from 1 to 4096 characters; anything else refuses the call, or the item, and stores nothing for any recipient.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class FileKeysSizeLimitTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int Limit = 4096;

    private async Task<int> OwnerFile(string title) => await UploadEncryptedFile(await OwnerRoom(), title);

    [Fact]
    public async Task AKeyAtTheLimit_IsStored_AndOneOverIt_Is400_AndKeepsIt()
    {
        var fileId = await OwnerFile("limit.docx");
        var atLimit = new string('a', Limit);

        (await WriteFileKeys(fileId, (Owner.Id, atLimit))).Status.Should().Be(200);
        var (status, _, _, _) = await WriteFileKeys(fileId, (Owner.Id, new string('b', Limit + 1)));

        status.Should().Be(400);
        (await FileKeyValues(fileId)).Should().Equal(atLimit);
    }

    /// <summary>
    /// An empty value and a missing one for a recipient, next to the caller's own valid key, which is not stored either. Raw JSON:
    /// the helper always sends the field.
    /// </summary>
    [Theory]
    [InlineData(",\"privateKeyEnc\":\"\"")]
    [InlineData("")]
    public async Task AnEmptyOrMissingKey_Is400_AndStoresNothing(string privateKeyEnc)
    {
        var fileId = await OwnerFile("empty.docx");
        var stranger = Guid.NewGuid();
        var body = $$"""[{"userId":"{{stranger}}","publicKeyId":"{{stranger}}"{{privateKeyEnc}}},{"userId":"{{Owner.Id}}","publicKeyId":"{{Owner.Id}}","privateKeyEnc":"valid"}]""";

        var (status, _) = await SendBatch(HttpMethod.Put, $"api/2.0/files/{fileId}/access", body);

        status.Should().Be(400);
        (await FileKeyValues(fileId)).Should().BeEmpty();
    }

    [Fact]
    public async Task InABatch_TheItemOverTheLimit_Is400_AndTheOtherIsStored()
    {
        var atLimit = await OwnerFile("kept.docx");
        var overLimit = await OwnerFile("over.docx");
        var key = new string('a', Limit);

        var (status, items) = await WriteBatch(new[] { Item(atLimit, (Owner.Id, key)), Item(overLimit, (Owner.Id, key + "a")) });

        status.Should().Be(200);
        ErrorStatus(items[0]).Should().BeNull();
        (await FileKeyValues(atLimit)).Should().Equal(key);
        ErrorStatus(items[1]).Should().Be(400);
        (await FileKeyValues(overLimit)).Should().BeEmpty();
    }
}
