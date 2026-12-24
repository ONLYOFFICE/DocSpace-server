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

namespace ASC.Files.Tests.Tests._04_Security.Sharing;

/// <summary>
/// The flags <c>shared</c>, <c>sharedForUser</c> and <c>sharedExternal</c> of a file and of a folder with several share
/// records of a kind: they are the same in the answer for the entry and in the content of its folder.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Sharing")]
public class ShareFlagsOfManyRecordsTests(AspireAppFixture fixture) : SharingTestBase(fixture)
{
    [Theory]
    [InlineData(2, null)]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(2, false)]
    [InlineData(0, null)]
    public async Task Flags_OfAFileAndAFolder_FollowTheKindsOfTheirRecords(int members, bool? internalLink)
    {
        await _filesClient.Authenticate(Owner);
        var parent = await CreateFolderInMy("Autotest Share Flags", Owner);
        var file = await CreateFile("Autotest Share Flags.docx", parent.Id);
        var folder = await CreateFolder("Autotest Share Flags Inner", parent.Id);

        for (var i = 0; i < members; i++)
        {
            var member = await InviteContact(EmployeeType.User);
            await _filesClient.Authenticate(Owner);
            await ShareFile(file.Id, member.Id, FileShare.Read);
            await ShareFolder(folder.Id, member.Id, FileShare.Read);
        }

        if (internalLink is { } onlyForMembers)
        {
            await _filesApi.SetFileExternalLinkAsync(file.Id, new FileLinkRequest(access: FileShare.Read, @internal: onlyForMembers), TestContext.Current.CancellationToken);
            await _filesApi.SetFileExternalLinkAsync(file.Id, new FileLinkRequest(access: FileShare.Read, @internal: onlyForMembers, denyDownload: true), TestContext.Current.CancellationToken);
            var link = (await _foldersApi.GetFolderPrimaryExternalLinkAsync(folder.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.SharedLink;
            await _foldersApi.SetFolderPrimaryExternalLinkAsync(folder.Id, new FolderLinkRequest(linkId: link.Id, access: FileShare.Read, @internal: onlyForMembers), TestContext.Current.CancellationToken);
        }

        var expected = (internalLink.HasValue, members > 0, internalLink == false);

        var ofFile = (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var ofFolder = (await _foldersApi.GetFolderInfoAsync(folder.Id, TestContext.Current.CancellationToken)).Response;
        var content = (await _foldersApi.GetFolderByFolderIdAsync(parent.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var listedFile = content.Files.OfType<FileDto>().Single();
        var listedFolder = content.Folders.OfType<FolderDto>().Single();

        (ofFile.Shared == true, ofFile.SharedForUser == true, ofFile.SharedExternal == true).Should().Be(expected);
        (ofFolder.Shared == true, ofFolder.SharedForUser == true, ofFolder.SharedExternal == true).Should().Be(expected);
        (listedFile.Shared == true, listedFile.SharedForUser == true, listedFile.SharedExternal == true).Should().Be(expected);
        (listedFolder.Shared == true, listedFolder.SharedForUser == true, listedFolder.SharedExternal == true).Should().Be(expected);
    }
}
