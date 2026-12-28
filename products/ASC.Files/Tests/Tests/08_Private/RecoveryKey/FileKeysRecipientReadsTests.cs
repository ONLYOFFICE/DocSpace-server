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
/// The read check of the recipients of a key write: each recipient is decided by an access of their own, whoever is
/// checked before them, and a further recipient does not cost a read of the store of their own.
/// </summary>
[Trait("Feature", "PrivacyRoom")]
public class FileKeysRecipientReadsTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task EachRecipient_IsDecidedByTheirOwnAccess_InAnyOrder()
    {
        var member = await KeyedMember(EmployeeType.User);
        var outsider = await KeyedMember(EmployeeType.User);
        var roomId = await OwnerRoom();
        await InviteToRoom(roomId, member, FileShare.ContentCreator);
        var first = await UploadEncryptedFile(roomId, "first.docx");
        var second = await UploadEncryptedFile(roomId, "second.docx");
        var noAccount = Guid.NewGuid();

        // Written by the member: the caller's own share on the room must not pass for a recipient's.
        await _filesClient.Authenticate(member);
        var (status, items) = await WriteBatch(new[]
        {
            Item(first, (member.Id, "wrap"), (outsider.Id, "wrap"), (noAccount, "wrap")),
            Item(second, (noAccount, "wrap"), (outsider.Id, "wrap"), (member.Id, "wrap"))
        });

        status.Should().Be(200);
        items.EnumerateArray().Should().AllSatisfy(item => Ids(item, "skippedUserIds").Should().BeEquivalentTo([outsider.Id, noAccount]));
        foreach (var fileId in new[] { first, second })
        {
            (await StoredKeys(fileId, member.Id)).Should().Equal("wrap");
            (await StoredKeys(fileId, outsider.Id)).Should().BeEmpty();
        }
    }

    [Fact]
    public async Task MoreRecipientsWithoutAccess_DoNotCostAReadEach()
    {
        const int fileCount = 6;
        var roomId = await OwnerRoom();
        var files = new List<int>();
        for (var i = 0; i < fileCount; i++)
        {
            files.Add(await UploadEncryptedFile(roomId, $"counted-{i}.docx"));
        }

        var outsiders = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            outsiders.Add((await KeylessMember(EmployeeType.User)).Id);
        }

        await _filesClient.Authenticate(Owner);

        var forOne = await CountStatements(roomId, files, outsiders[..1]);
        var forAll = await CountStatements(roomId, files, outsiders);

        (forAll - forOne).Should().BeLessThan(outsiders.Count - 1, "a further recipient costs no statement of their own");
    }

    /// <summary>
    /// The folders above the files and the right to write in a room are read for all rooms of the call at once; the read
    /// check of a file in a further folder stays, two statements. With a key of another recipient stored, the call also
    /// asks whether the caller manages each room.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FilesOfMoreRooms_DoNotCostAReadPerRoom(bool anotherKeyIsStored)
    {
        const int roomCount = 6;
        var creator = await KeyedMember(EmployeeType.User);
        var outsider = (await KeylessMember(EmployeeType.User)).Id;
        var rooms = new List<int>();
        for (var i = 0; i < roomCount; i++)
        {
            var roomId = await OwnerRoom();
            await InviteToRoom(roomId, creator, FileShare.ContentCreator);
            rooms.Add(roomId);
        }

        var ofOneRoom = new List<int>();
        var ofEachRoom = new List<int>();
        foreach (var roomId in rooms)
        {
            ofOneRoom.Add(await UploadEncryptedFile(rooms[0], $"same-{roomId}.docx"));
            ofEachRoom.Add(await UploadEncryptedFile(roomId, $"own-{roomId}.docx"));
        }

        List<Guid> recipients = [outsider];
        if (anotherKeyIsStored)
        {
            recipients.Add(Owner.Id);
            foreach (var fileId in ofOneRoom.Concat(ofEachRoom))
            {
                (await WriteFileKeys(fileId, (Owner.Id, "owner-key"))).Status.Should().Be(200);
            }
        }

        await _filesClient.Authenticate(creator);
        var forOneRoom = await CountStatements(rooms[0], ofOneRoom, recipients, [outsider]);
        var forEachRoom = await CountStatements(rooms[0], ofEachRoom, recipients, [outsider]);

        (forEachRoom - forOneRoom).Should().BeLessThanOrEqualTo(2 * (roomCount - 1), "a further room costs the read check of its file only");

        var ownOfOneRoom = await CountStatements(rooms[0], () => ReadOwnKeys(ofOneRoom));
        var ownOfEachRoom = await CountStatements(rooms[0], () => ReadOwnKeys(ofEachRoom));

        (ownOfEachRoom - ownOfOneRoom).Should().BeLessThanOrEqualTo(2 * (roomCount - 1), "the same holds for the read of the caller's own keys");
    }

    private async Task ReadOwnKeys(List<int> files) => (await ReadBatch([.. files])).Status.Should().Be(200);

    /// <summary>The statements the service sent to the database for one batch write of these files to these recipients.</summary>
    private Task<int> CountStatements(int roomId, List<int> files, List<Guid> recipients, List<Guid>? skipped = null) => CountStatements(roomId, async () =>
    {
        var (status, items) = await WriteBatch(files.Select(f => Item(f, [.. recipients.Select(id => (id, "wrap"))])).ToList());
        status.Should().Be(200);
        items.EnumerateArray().Should().AllSatisfy(item => Ids(item, "skippedUserIds").Should().BeEquivalentTo(skipped ?? recipients));
    });

    /// <summary>
    /// The statements the service sends to the database for <paramref name="call"/>, the least of two equal calls: the first
    /// fills what the service keeps about the accounts and the rooms, and an entry that expires meanwhile is read again in
    /// one of them only.
    /// </summary>
    private async Task<int> CountStatements(int roomId, Func<Task> call) =>
        Math.Min(await CountStatementsOnce(roomId, call), await CountStatementsOnce(roomId, call));

    /// <summary>The statements of one <paramref name="call"/>; a folder made in the room marks its end.</summary>
    private async Task<int> CountStatementsOnce(int roomId, Func<Task> call)
    {
        var since = DateTime.Now;
        var traceId = ActivityTraceId.CreateRandom().ToHexString();
        _filesClient.DefaultRequestHeaders.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom().ToHexString()}-01");
        try
        {
            await call();
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove("traceparent");
        }

        // Written after the call: once it is on disk, so are the lines of the call.
        var marker = $"Log marker {Guid.NewGuid():N}";
        await CreateSubfolder(roomId, marker);

        var statements = await ServiceLogs.CountAfterAsync("files", since, marker, traceId);
        statements.Should().BePositive("the trace id of the call is in the SQL log");

        return statements;
    }
}
