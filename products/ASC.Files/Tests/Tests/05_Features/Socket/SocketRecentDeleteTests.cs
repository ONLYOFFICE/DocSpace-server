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

namespace ASC.Files.Tests.Tests._05_Features.Socket;

/// <summary>
/// <c>DELETE /api/2.0/files/recent</c> and the socket: Recent holds files only, so a folder id in the request
/// changes nothing and clients must not be told that a folder was deleted.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "Recent")]
public class SocketRecentDeleteTests(AspireAppFixture fixture) : SocketTestBase(fixture)
{
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86021")]
    public async Task DeleteRecent_FolderId_SendsNoDeleteEventOfTheFolder()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var myId = await GetUserFolderIdAsync(Owner);
        var folder = await CreateFolderInMy("Autotest folder not in Recent", Owner);
        await using var socket = await ConnectAndWatch(Owner, myId);

        // Act
        await _filesApi.DeleteRecentAsync(new BaseBatchRequestDto { FolderIds = [new(folder.Id)] }, TestContext.Current.CancellationToken);

        // When the sentinel arrives, the earlier events have been sent.
        var sentinel = await CreateFile("Autotest socket sentinel.docx", myId);
        await WaitForModified(socket, "create", "file", sentinel.Id);

        // Assert
        var deleted = await socket.ArrivesWithinAsync(ModifyFolder, Modified("delete", "folder", folder.Id), TimeSpan.Zero, TestContext.Current.CancellationToken);
        deleted.Should().BeFalse("the folder was not deleted");
    }
}
