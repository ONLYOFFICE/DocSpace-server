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
/// The seven routes whose remarks say "An encrypted file of a private room returns 403 for every caller": the room's
/// owner gets 403 on each of them for an encrypted file, while the same route on a file of an ordinary room is not
/// refused, so the 403 is the encrypted file's rule and not a route the caller cannot reach.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomEncryptedFileRoutesTests(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    public static TheoryData<string> Routes =>
    [
        "restoreVersion", "editDiff", "editHistory", "versionHistory", "lock", "customFilter", "rename"
    ];

    private Task Call(string route, int fileId) => route switch
    {
        "restoreVersion" => _filesApi.ChangeVersionHistoryAsync(fileId, new ChangeHistoryRequest(version: 1, continueVersion: true), TestContext.Current.CancellationToken),
        "editDiff" => _filesApi.GetEditDiffUrlAsync(fileId, cancellationToken: TestContext.Current.CancellationToken),
        "editHistory" => _filesApi.GetEditHistoryAsync(fileId, TestContext.Current.CancellationToken),
        "versionHistory" => _filesApi.GetFileVersionInfoAsync(fileId, TestContext.Current.CancellationToken),
        "lock" => _filesApi.LockFileAsync(fileId, new LockFileRequest(lockFile: true), TestContext.Current.CancellationToken),
        "customFilter" => _filesApi.SetCustomFilterTagAsync(fileId, new CustomFilterRequest(enabled: true), TestContext.Current.CancellationToken),
        "rename" => _filesApi.UpdateFileAsync(fileId, new UpdateFileRequest(title: "renamed.docx"), TestContext.Current.CancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(route))
    };

    private async Task<int?> StatusOf(string route, int fileId)
    {
        try
        {
            await Call(route, fileId);

            return null;
        }
        catch (ApiException exception)
        {
            return exception.ErrorCode;
        }
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task EncryptedFile_IsRefusedToTheOwner(string route)
    {
        await _filesClient.Authenticate(Owner);
        var ordinaryRoom = await CreateCustomRoom("Autotest Ordinary " + Guid.NewGuid().ToString("N")[..6]);
        // A custom filter exists for spreadsheets only; every other route takes a document.
        var extension = route == "customFilter" ? ".xlsx" : ".docx";
        var ordinary = await CreateFile("ordinary" + extension, ordinaryRoom.Id);
        (await StatusOf(route, ordinary.Id)).Should().NotBe(403, "the route is open to the owner for an ordinary file");

        var room = await CreatePrivateRoom("Autotest Privacy Room", RoomType.CustomRoom);
        var fileId = await UploadEncryptedFile(room.Id, "encrypted" + extension);

        (await StatusOf(route, fileId)).Should().Be(403);
    }
}
