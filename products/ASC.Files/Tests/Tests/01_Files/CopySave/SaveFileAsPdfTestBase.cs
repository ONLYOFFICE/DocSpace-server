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

namespace ASC.Files.Tests.Tests._01_Files.CopySave;

/// <summary>
/// Shared setup for the <c>POST /files/file/{id}/saveaspdf</c> suites.
/// </summary>
/// <remarks>
/// <c>FileStorageService.SaveAsPdf</c> checks everything it can check before it asks the document
/// server for the conversion: the source must exist and be readable, the destination must exist and
/// allow creating files. The failure cases below all stop there, so they need no document server;
/// only the positive case in <see cref="SaveFileAsPdfTests"/> does.
/// </remarks>
public abstract class SaveFileAsPdfTestBase(
    AspireAppFixture fixture,
    SharedPortal shared)
    : BaseTest(fixture), IClassFixture<SharedPortal>
{
    protected override SharedPortal Shared => shared;

    /// <summary>The titles of the files directly inside a folder, read as the current caller.</summary>
    protected async Task<List<string>> GetFileTitles(int folderId)
    {
        var content = (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return content.Files.Select(f => f.Title).ToList();
    }
}
