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
/// The data migration <c>MigrationContext_Upgrade114</c> takes guests made before guests were kept out of private rooms
/// out of them: their access records on a private room and on its items, their file keys and their key pair. A guest
/// can no longer get any of them through the API, so the test plants them in the database, as such a guest left them,
/// and runs the migration's own statements. They act on the whole installation, which is what the migration does;
/// no other test leaves a guest with access to a private room, so they find nothing else to delete. A member who is
/// not a guest keeps everything.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomGuestCleanupMigrationTests(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    private async Task<long> AccessRows(Guid userId, int roomId, int fileId)
    {
        await using var db = await Fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken);

        return await db.Security.LongCountAsync(
            record => record.TenantId == TenantId && record.Subject == userId
                      && ((record.EntryType == CoreFileEntryType.Folder && record.InternalEntryId == roomId)
                          || (record.EntryType == CoreFileEntryType.File && record.InternalEntryId == fileId)),
            TestContext.Current.CancellationToken);
    }

    private async Task<long> FileKeyRows(Guid userId)
    {
        await using var db = await Fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken);

        return await db.DbFileKeys.LongCountAsync(key => key.TenantId == TenantId && key.UserId == userId, TestContext.Current.CancellationToken);
    }

    private async Task<long> KeyPairRows(Guid userId)
    {
        var id = userId.ToString();
        await using var db = await Fixture.CreateDbContextAsync<AccountLinkContext>(TestContext.Current.CancellationToken);

        return await db.AccountLinks.LongCountAsync(link => link.Id == id && link.Provider == "e2e", TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// What a guest of the earlier release held: the member's records on the room, copied for the guest, a record on the
    /// file made from them, and copies of the member's file keys and key pair.
    /// </summary>
    private async Task PlantWhatAGuestHeld(Guid memberId, Guid guestId, int roomId, int fileId)
    {
        await using (var db = await Fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken))
        {
            var records = await db.Security.AsNoTracking()
                .Where(record => record.TenantId == TenantId && record.Subject == memberId && record.EntryType == CoreFileEntryType.Folder && record.InternalEntryId == roomId)
                .ToListAsync(TestContext.Current.CancellationToken);

            foreach (var record in records)
            {
                db.Security.Add(CopyOf(record, guestId, record.EntryId, record.InternalEntryId, record.EntryType));
                db.Security.Add(CopyOf(record, guestId, fileId.ToString(CultureInfo.InvariantCulture), fileId, CoreFileEntryType.File));
            }

            var keys = await db.DbFileKeys.AsNoTracking()
                .Where(key => key.TenantId == TenantId && key.UserId == memberId)
                .ToListAsync(TestContext.Current.CancellationToken);

            foreach (var key in keys)
            {
                db.DbFileKeys.Add(new DbFileKeys
                {
                    FileId = key.FileId,
                    TenantId = key.TenantId,
                    UserId = guestId,
                    CreateOn = key.CreateOn,
                    PrivateKeyEnc = key.PrivateKeyEnc,
                    PublicKeyId = key.PublicKeyId
                });
            }

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var db = await Fixture.CreateDbContextAsync<AccountLinkContext>(TestContext.Current.CancellationToken))
        {
            var member = memberId.ToString();
            var links = await db.AccountLinks.AsNoTracking()
                .Where(link => link.Id == member && link.Provider == "e2e")
                .ToListAsync(TestContext.Current.CancellationToken);

            foreach (var link in links)
            {
                db.AccountLinks.Add(new AccountLinks { Id = guestId.ToString(), UId = link.UId, Provider = link.Provider, Profile = link.Profile, Linked = link.Linked });
            }

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
    }

    private static DbFilesSecurity CopyOf(DbFilesSecurity record, Guid subject, string entryId, int internalEntryId, CoreFileEntryType entryType)
    {
        return new DbFilesSecurity
        {
            TenantId = record.TenantId,
            EntryId = entryId,
            InternalEntryId = internalEntryId,
            EntryType = entryType,
            Subject = subject,
            Owner = record.Owner,
            Share = record.Share,
            TimeStamp = record.TimeStamp,
            SubjectType = record.SubjectType,
            Options = record.Options
        };
    }

    [Fact]
    public async Task AGuestMadeBefore_LeavesThePrivateRoomWithNoKeys_AndAMemberKeepsBoth()
    {
        // The migration is one of the MySQL migrations; the PostgreSQL ones (migrations/postgre) have no counterpart of
        // it, so on a PostgreSQL stack there is nothing to run.
        Assert.SkipWhen(Fixture.MainDatabaseOnPostgreSql, "MigrationContext_Upgrade114 is a MySQL migration with no PostgreSQL counterpart.");

        var member = await InviteWithKeys(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        await SetFakeKeys(publicKeyPrefix: "owner");
        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        var fileId = await UploadEncryptedFile(room.Id, "Encrypted.docx");
        await InviteToRoom(room.Id, member, FileShare.Read);
        (await WriteKeys(fileId, member.Id)).Should().BeEmpty();

        var guest = await InviteGuest();
        await PlantWhatAGuestHeld(member.Id, guest.Id, room.Id, fileId);

        (await AccessRows(guest.Id, room.Id, fileId)).Should().Be(2);
        (await FileKeyRows(guest.Id)).Should().Be(1);
        (await KeyPairRows(guest.Id)).Should().Be(1);

        // The migration's own statements, as written for MySQL: they are what the test checks.
        await using (var db = await Fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken))
        {
            foreach (var statement in new ASC.Migrations.MySql.SaaS.Migrations.MigrationContext_Upgrade114().UpOperations.OfType<SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(statement.Sql, TestContext.Current.CancellationToken);
            }
        }

        (await AccessRows(guest.Id, room.Id, fileId)).Should().Be(0);
        (await FileKeyRows(guest.Id)).Should().Be(0);
        (await KeyPairRows(guest.Id)).Should().Be(0);

        (await AccessRows(member.Id, room.Id, fileId)).Should().Be(1);
        (await FileKeyRows(member.Id)).Should().Be(1);
        (await KeyPairRows(member.Id)).Should().Be(1);
    }
}
