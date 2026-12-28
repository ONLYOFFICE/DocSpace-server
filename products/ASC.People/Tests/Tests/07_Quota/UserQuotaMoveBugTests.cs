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

namespace ASC.People.Tests.Tests._07_Quota;

/// <summary>
/// A user quota is the user's own: another user's move into a folder the user shared must not change it.
/// </summary>
/// <remarks>
/// The owner shares a folder of My documents with a room administrator. With a 1-byte user quota the owner has no room
/// for anything, so the administrator's move into that folder has to be refused. Instead the move goes through and the
/// owner's limit grows by the file size: the rule written for data reassignment also fires on an ordinary move.
/// </remarks>
public class UserQuotaMoveBugTests(AspireAppFixture fixture) : QuotaTestBase(fixture)
{
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85917")]
    public async Task MoveBatchItems_FileIntoAnotherUsersSharedFolder_DoesNotRaiseThatUsersQuota()
    {
        // Arrange
        var admin = await InviteContact(EmployeeType.RoomAdmin);

        await _filesClient.Authenticate(Owner);
        var ownerMy = await _foldersApi.GetMyFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
        var folder = (await _foldersApi.CreateFolderAsync(
            ownerMy.Response.Current.Id, new CreateFolderRequest("Autotest shared with room admin"), TestContext.Current.CancellationToken)).Response;
        await _sharingApi.SetFolderSecurityInfoAsync(
            folder.Id,
            new SecurityInfoSimpleRequestDto([new FileShareParams(admin.Id, FileShare.ReadWrite)], notify: false),
            TestContext.Current.CancellationToken);

        await _filesClient.Authenticate(admin);
        var adminMy = await _foldersApi.GetMyFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
        var file = (await _filesApi.CreateFileAsync(
            adminMy.Response.Current.Id, new CreateFileRequest("Autotest room admin file.docx"), TestContext.Current.CancellationToken)).Response;

        await EnableUserQuotaAsync(1);
        await _peopleClient.Authenticate(Owner);
        (await _profilesApi.GetSelfProfileAsync(TestContext.Current.CancellationToken)).Response.QuotaLimit
            .Should().Be(1, "setup: the owner's limit is 1 byte");

        // Act
        await _filesOperationsApi.MoveBatchItemsAsync(
            new BatchRequestDto
            {
                ConflictResolveType = FileConflictResolveType.Skip,
                DeleteAfter = false,
                DestFolderId = new BatchRequestDtoAllOfDestFolderId(folder.Id),
                FileIds = [new BatchRequestDtoAllOfFileIds(file.Id)],
                FolderIds = []
            },
            TestContext.Current.CancellationToken);
        await WaitForOperationsAsync();

        // Assert
        (await _profilesApi.GetSelfProfileAsync(TestContext.Current.CancellationToken)).Response.QuotaLimit
            .Should().Be(1, "the owner's limit after another user's move");
    }

    // The operation is started by the administrator; its statuses are read with the files client as the same user.
    private async Task WaitForOperationsAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var statuses = (await _filesOperationsApi.GetOperationStatusesAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

            if (statuses.TrueForAll(s => s.Finished) || DateTime.UtcNow >= deadline)
            {
                return;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
