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

namespace ASC.Files.Tests.Tests._06_Operations.BulkDownload;

/// <summary>
/// Shared setup for the <c>bulkdownload</c> suite: waiting for the download operation to finish.
/// </summary>
public abstract class BulkDownloadTestBase(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    /// <summary>
    /// Waits for the bulk-download operation to finish, following the same "empty array on a fast
    /// response" allowance as every other batch endpoint in this suite: <c>BulkDownloadAsync</c>
    /// returns whatever <c>GetOperationResults()</c> holds at that instant, so an operation that
    /// already finished before the response was built can come back pruned.
    /// </summary>
    protected async Task<FileOperationDto> WaitForBulkDownload(List<FileOperationDto> results)
    {
        if (results.Count == 0 || results.Any(r => !r.Finished))
        {
            results = await WaitLongOperation(StartedOperation(results)?.Id) ?? [];
        }

        var operation = results.LastOrDefault(r => r.Operation == FileOperationType.Download) ?? StartedOperation(results);

        operation.Should().NotBeNull("a bulk download operation must be reported within the poll deadline");

        return operation!;
    }
}
