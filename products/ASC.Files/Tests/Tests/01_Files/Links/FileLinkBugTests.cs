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

namespace ASC.Files.Tests.Tests._01_Files.Links;

/// <summary>
/// PUT /files/file/{id}/links - defects open against the primary link and the link limit of a file.
/// </summary>
[Trait("Category", "Links")]
[Trait("Feature", "Links")]
public class FileLinkBugTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    /// <summary>One primary link per entity: a second <c>primary: true</c> request must not add another primary link.</summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85571")]
    public async Task SetFileExternalLink_SecondPrimaryTrueRequest_DoesNotAddASecondPrimaryLink()
    {
        // Arrange
        var file = await CreateFileInMy("Autotest Primary Link.docx", Owner);

        // Act
        await _filesApi.SetFileExternalLinkAsync(file.Id, new FileLinkRequest(access: FileShare.Read, primary: true), TestContext.Current.CancellationToken);
        await _filesApi.SetFileExternalLinkAsync(file.Id, new FileLinkRequest(access: FileShare.Read, primary: true), TestContext.Current.CancellationToken);

        // Assert
        var links = (await _filesApi.GetFileLinksAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        links.Count(l => l.SharedLink is { Primary: true }).Should().Be(1);
    }

    /// <summary>The primary link and five additional ones make six: the next additional link is refused.</summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85842")]
    public async Task SetFileExternalLink_FileWithPrimaryLink_AcceptsNoMoreThanFiveAdditionalLinks()
    {
        // Arrange
        var file = await CreateFileInMy("Autotest Link Limit.docx", Owner);
        await _filesApi.CreateFilePrimaryExternalLinkAsync(file.Id, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken);

        for (var i = 1; i <= 5; i++)
        {
            await _filesApi.SetFileExternalLinkAsync(
                file.Id, new FileLinkRequest(access: FileShare.Read, title: $"Additional {i}"), TestContext.Current.CancellationToken);
        }

        // Act
        var seventh = await Record.ExceptionAsync(
            async () => await _filesApi.SetFileExternalLinkAsync(
                file.Id, new FileLinkRequest(access: FileShare.Read, title: "Additional 6"), TestContext.Current.CancellationToken));

        // Assert
        seventh.Should().BeOfType<ApiException>("the seventh link is refused");
        ((ApiException)seventh!).ErrorCode.Should().Be(403);
        var links = (await _filesApi.GetFileLinksAsync(file.Id, count: 50, cancellationToken: TestContext.Current.CancellationToken)).Response;
        links.Should().HaveCount(6);
    }

    /// <summary>Revoking the link of a VDR file without <c>internal</c> answers 200 and must really revoke it.</summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85851")]
    public async Task SetFileExternalLink_RevokeOfVdrFileLinkWithoutInternal_RevokesIt()
    {
        // Arrange
        var room = await CreateVDRRoom("Autotest Revoke VDR File Link Room");
        var file = await CreateFile("Autotest Revoke VDR File Link.docx", room.Id);
        var created = (await _filesApi.CreateFilePrimaryExternalLinkAsync(file.Id, new FileLinkRequest(access: FileShare.Read), TestContext.Current.CancellationToken)).Response;

        // Act
        await _filesApi.SetFileExternalLinkAsync(
            file.Id, new FileLinkRequest(linkId: created.SharedLink.Id, access: FileShare.None), TestContext.Current.CancellationToken);

        // Assert
        var links = (await _filesApi.GetFileLinksAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;
        links.Should().BeEmpty("the link is revoked");
    }
}
