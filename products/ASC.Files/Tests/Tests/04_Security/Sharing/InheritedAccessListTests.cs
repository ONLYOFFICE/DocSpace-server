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
/// The access list of a folder and of a file in it, <c>GET /files/{folder|file}/{id}/share</c>: the entry's own records
/// and those of the folders above it, one line per account.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Sharing")]
public class InheritedAccessListTests(AspireAppFixture fixture) : SharingTestBase(fixture)
{
    /// <summary>
    /// An account with access on several levels is listed once, with the access of the level nearest to the entry; one
    /// with access to a folder above is listed for everything inside; one with access to a neighbour is not.
    /// </summary>
    [Fact]
    public async Task GetSecurityInfo_OfANestedEntry_ListsEachAccountOnceWithTheNearestAccess()
    {
        var ofTop = await InviteContact(EmployeeType.User);
        var ofTopAndMiddle = await InviteContact(EmployeeType.User);
        var ofAll = await InviteContact(EmployeeType.User);
        var ofNeighbour = await InviteContact(EmployeeType.User);

        var top = await CreateFolderInMy("Autotest Inherited Top", Owner);
        var middle = await CreateFolder("Autotest Inherited Middle", top.Id);
        var neighbour = await CreateFolder("Autotest Inherited Neighbour", top.Id);
        var inner = await CreateFolder("Autotest Inherited Inner", middle.Id);
        var file = await CreateFile("Autotest Inherited.docx", inner.Id);

        // the nearest level last: access given to a folder replaces the records of the account inside it
        await ShareFolder(top.Id, ofTop.Id, FileShare.Read);
        await ShareFolder(top.Id, ofTopAndMiddle.Id, FileShare.Read);
        await ShareFolder(top.Id, ofAll.Id, FileShare.Read);
        await ShareFolder(neighbour.Id, ofNeighbour.Id, FileShare.Read);
        await ShareFolder(middle.Id, ofTopAndMiddle.Id, FileShare.Comment);
        await ShareFolder(middle.Id, ofAll.Id, FileShare.Comment);
        await ShareFolder(inner.Id, ofAll.Id, FileShare.Editing);

        var ofFolder = await _sharingApi.GetFolderSecurityInfoAsync(inner.Id, cancellationToken: TestContext.Current.CancellationToken);
        var ofFile = await _sharingApi.GetFileSecurityInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken);

        (Guid, FileShare)[] expected = [(ofTop.Id, FileShare.Read), (ofTopAndMiddle.Id, FileShare.Comment), (ofAll.Id, FileShare.Editing)];

        MembersOf(ofFolder).Should().BeEquivalentTo(expected);
        MembersOf(ofFile).Should().BeEquivalentTo(expected);
        ofFolder.Total.Should().Be(ofFolder.Response.Count);
        ofFile.Total.Should().Be(ofFile.Response.Count);
    }

    private static List<(Guid, FileShare)> MembersOf(FileShareArrayWrapper list)
    {
        return list.Response.Where(s => !s.IsOwner).Select(s => (s.SharedToUser.Id, s.Access!.Value)).ToList();
    }
}
