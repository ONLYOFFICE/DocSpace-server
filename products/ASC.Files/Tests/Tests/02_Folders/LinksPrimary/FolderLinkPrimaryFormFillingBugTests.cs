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

namespace ASC.Files.Tests.Tests._02_Folders.LinksPrimary;

/// <summary>
/// The primary external link of a folder inside a Form filling room: revoking it (also when the request carries an expiration date)
/// must really revoke it, and the folder gets a primary link to fill out.
/// </summary>
[Trait("Category", "Folders")]
public class FolderLinkPrimaryFormFillingBugTests(
    AspireAppFixture fixture)
    : FolderLinkPrimaryTestBase(fixture)
{
    private async Task<ExternalShareStatus> StatusAnonymously(string key)
    {
        await _filesClient.Authenticate(null);

        try
        {
            return (await _sharingApi.GetExternalShareDataAsync(key, cancellationToken: TestContext.Current.CancellationToken)).Response.Status;
        }
        finally
        {
            await _filesClient.Authenticate(Owner);
        }
    }

    private async Task<(int FolderId, FileShareDto Link)> CreateLinkedFolder(string roomTitle, bool viaSet, bool withExpiration)
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateFillingFormsRoom(roomTitle);
        var folder = await CreateFolder("Autotest Linked Folder", room.Id);
        var request = new FolderLinkRequest(
            access: FileShare.FillForms,
            primary: viaSet,
            @internal: false,
            expirationDate: withExpiration ? new ApiDateTime { UtcTime = DateTime.UtcNow.AddDays(7) } : null!);

        var link = viaSet
            ? (await _foldersApi.SetFolderPrimaryExternalLinkAsync(folder.Id, request, TestContext.Current.CancellationToken)).Response
            : (await _foldersApi.CreateFolderPrimaryExternalLinkAsync(folder.Id, request, TestContext.Current.CancellationToken)).Response;

        return (folder.Id, link);
    }

    /// <summary>An update without the stored expirationDate is skipped whole: 200, and the link still works.</summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85568")]
    public async Task SetFolderPrimaryExternalLink_RevokeOfALinkWithAnExpirationDate_RevokesIt()
    {
        // Arrange
        var (folderId, created) = await CreateLinkedFolder("Autotest FFR Folder Link", viaSet: true, withExpiration: true);
        var key = created.SharedLink.RequestToken;
        (await StatusAnonymously(key)).Should().Be(ExternalShareStatus.Ok, "setup: the link works");

        // Act
        await _foldersApi.SetFolderPrimaryExternalLinkAsync(
            folderId, new FolderLinkRequest(linkId: created.SharedLink.Id, access: FileShare.None, primary: true), TestContext.Current.CancellationToken);

        // Assert
        var links = (await _foldersApi.GetFolderLinksAsync(folderId, TestContext.Current.CancellationToken)).Response;
        links.Select(l => l.SharedLink?.Id).Should().NotContain(created.SharedLink.Id);
        (await StatusAnonymously(key)).Should().NotBe(ExternalShareStatus.Ok);
    }

    /// <summary>A revoke that carries a new expirationDate is skipped whole: 200, and the link still works.</summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85568")]
    public async Task SetFolderPrimaryExternalLink_RevokeSendingANewExpirationDate_RevokesIt()
    {
        // Arrange
        var (folderId, created) = await CreateLinkedFolder("Autotest FFR Folder Link New Date Revoke", viaSet: false, withExpiration: false);
        var key = created.SharedLink.RequestToken;
        (await StatusAnonymously(key)).Should().Be(ExternalShareStatus.Ok, "setup: the link works");

        // Act
        await _foldersApi.SetFolderPrimaryExternalLinkAsync(
            folderId,
            new FolderLinkRequest(
                linkId: created.SharedLink.Id,
                access: FileShare.None,
                primary: true,
                @internal: false,
                expirationDate: new ApiDateTime { UtcTime = DateTime.UtcNow.AddDays(7) },
                title: created.SharedLink.Title,
                denyDownload: false),
            TestContext.Current.CancellationToken);

        // Assert
        var links = (await _foldersApi.GetFolderLinksAsync(folderId, TestContext.Current.CancellationToken)).Response;
        links.Select(l => l.SharedLink?.Id).Should().NotContain(created.SharedLink.Id);
        (await StatusAnonymously(key)).Should().NotBe(ExternalShareStatus.Ok);
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86068")]
    public async Task GetPrimaryLink_FolderInsideAFormFillingRoom_GetsAPrimaryLinkToFillOut()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateFillingFormsRoom("Autotest Get Folder Link FFR");
        var folder = await CreateFolder("Autotest Get Folder Link FFR Folder", room.Id);

        // Act
        var link = (await _foldersApi.GetFolderPrimaryExternalLinkAsync(folder.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        link.Access.Should().Be(FileShare.FillForms);
        link.SharedLink.Primary.Should().BeTrue();
    }
}
