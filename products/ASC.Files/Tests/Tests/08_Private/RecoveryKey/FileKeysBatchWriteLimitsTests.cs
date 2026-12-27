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
/// <c>PUT files/access</c>: from 0 to 200 items, each with a numeric file id named once; anything else is 400 for the
/// whole call, before any file is touched. An item holds from 0 to 500 keys; more refuses that item alone. More than
/// 10 000 keys in all the items are 400 for the whole call. Malformed
/// bodies go raw: a typed model cannot carry them. The single call has no limit of entries.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class FileKeysBatchWriteLimitsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    /// <summary>A file of a private room with a key the owner can write, and ids of no file to fill a batch.</summary>
    private async Task<(int FileId, List<object> Filler)> FileAndFiller(int fillerCount)
    {
        var roomId = await OwnerRoom();
        var fileId = await UploadEncryptedFile(roomId, "limited.docx");

        return (fileId, [.. Enumerable.Range(1, fillerCount).Select(i => Item(int.MaxValue - i, (Owner.Id, "filler")))]);
    }

    [Fact]
    public async Task TwoHundredItems_AreAnswered_OneEach()
    {
        var (fileId, filler) = await FileAndFiller(199);

        var (status, items) = await WriteBatch(filler.Prepend(Item(fileId, (Owner.Id, "kept"))).ToList());

        status.Should().Be(200);
        items.GetArrayLength().Should().Be(200);
        (await FileKeyValues(fileId)).Should().Equal("kept");
    }

    [Fact]
    public async Task TwoHundredAndOneItems_Are400_AndStoreNothing()
    {
        var (fileId, filler) = await FileAndFiller(200);

        var (status, _) = await WriteBatch(filler.Prepend(Item(fileId, (Owner.Id, "never"))).ToList());

        status.Should().Be(400);
        (await FileKeyValues(fileId)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnEmptyList_Is200WithAnEmptyList()
    {
        await _filesClient.Authenticate(Owner);

        var (status, items) = await WriteBatch(Array.Empty<object>());

        status.Should().Be(200);
        items.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task AFileNamedTwice_Is400_AndStoresNothing()
    {
        var (fileId, _) = await FileAndFiller(0);

        var (status, _) = await WriteBatch(new[] { Item(fileId, (Owner.Id, "first")), Item(fileId, (Owner.Id, "second")) });

        status.Should().Be(400);
        (await FileKeyValues(fileId)).Should().BeEmpty();
    }

    /// <summary>The owner's own key and recipients nobody is, to fill <c>keys</c> of one item to <paramref name="count"/>.</summary>
    private (Guid, string)[] OwnKeyAndStrangers(int count, string ownKey) =>
        [(Owner.Id, ownKey), .. Enumerable.Range(1, count - 1).Select(_ => (Guid.NewGuid(), "stranger"))];

    [Fact]
    public async Task FiveHundredKeysInAnItem_AreAnswered_AndFiveHundredAndOne_RefuseTheItemAlone()
    {
        var (atLimit, _) = await FileAndFiller(0);
        var overLimit = await UploadEncryptedFile(await OwnerRoom(), "over.docx");

        var (status, items) = await WriteBatch(new[] { Item(atLimit, OwnKeyAndStrangers(500, "kept")), Item(overLimit, OwnKeyAndStrangers(501, "never")) });

        status.Should().Be(200);
        ErrorStatus(items[0]).Should().BeNull();
        Ids(items[0], "skippedUserIds").Should().HaveCount(499);
        (await FileKeyValues(atLimit)).Should().Equal("kept");
        ErrorStatus(items[1]).Should().Be(400);
        (await FileKeyValues(overLimit)).Should().BeEmpty();
    }

    [Fact]
    public async Task TenThousandKeysInACall_AreAnswered_AndOneMore_Is400_AndStoresNothing()
    {
        var (fileId, _) = await FileAndFiller(0);
        List<object> filler = [.. Enumerable.Range(1, 19).Select(i => Item(int.MaxValue - i, OwnKeyAndStrangers(500, "filler")))];

        var over = Item(int.MaxValue - 20, (Owner.Id, "one more"));
        (await WriteBatch(filler.Prepend(Item(fileId, OwnKeyAndStrangers(500, "never"))).Append(over).ToList())).Status.Should().Be(400);
        (await FileKeyValues(fileId)).Should().BeEmpty();

        var (status, items) = await WriteBatch(filler.Prepend(Item(fileId, OwnKeyAndStrangers(500, "kept"))).ToList());

        status.Should().Be(200);
        items.GetArrayLength().Should().Be(20);
        (await FileKeyValues(fileId)).Should().Equal("kept");
    }

    /// <summary>
    /// <c>setEncryptionInfo</c> keeps its own handling of <c>keys</c>: a released client writes every recipient of a
    /// room in one call, so 501 entries are answered as any other number.
    /// </summary>
    [Fact]
    public async Task TheSingleCall_TakesFiveHundredAndOneEntries()
    {
        var (fileId, _) = await FileAndFiller(0);

        var stored = await WriteFileKeys(fileId, OwnKeyAndStrangers(501, "kept"));

        stored.Status.Should().Be(200);
        stored.Skipped.Should().HaveCount(500);
        (await FileKeyValues(fileId)).Should().Equal("kept");
    }

    /// <summary>An empty <c>keys</c> and no <c>keys</c> at all; raw JSON, since a typed item always carries the field.</summary>
    [Fact]
    public async Task AnItemWithoutKeys_IsAnsweredWithEmptyLists()
    {
        var (empty, _) = await FileAndFiller(0);
        var missing = await UploadEncryptedFile(await OwnerRoom(), "missing.docx");

        var (status, items) = await SendBatch(HttpMethod.Put, "api/2.0/files/access", $$"""[{"fileId":{{empty}},"keys":[]},{"fileId":{{missing}}}]""");

        status.Should().Be(200);
        foreach (var item in items.EnumerateArray())
        {
            ErrorStatus(item).Should().BeNull();
            Ids(item, "skippedUserIds").Should().BeEmpty();
            Ids(item, "alreadyWrittenUserIds").Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("""[{"fileId":"not a number","keys":[]}]""")]
    [InlineData("")]
    public async Task AnIdThatIsNotANumber_OrAnEmptyBody_Is400(string body)
    {
        await _filesClient.Authenticate(Owner);

        (await SendBatch(HttpMethod.Put, "api/2.0/files/access", body)).Status.Should().Be(400);
    }
}
