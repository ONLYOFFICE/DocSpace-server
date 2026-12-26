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

using ASC.Web.Files.Services.WCFService.FileOperations;

namespace ASC.Core.Common.Tests;

/// <summary>
/// The wait for a file to be packed into a downloaded archive: it ends with the packing. It used to end with an interval
/// of 100 ms, so a folder of 1000 small files took at least 100 seconds to pack.
/// </summary>
public class ArchivePackingWaitTests
{
    [Fact]
    public async Task Wait_ManyShortWorks_DoesNotAddTheIntervalToEach()
    {
        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 100; i++)
        {
            await FileDownloadOperation<int>.WaitWithProgressAsync(Task.Run(() => { }, TestContext.Current.CancellationToken), () => Task.CompletedTask);
        }

        // 100 waits of the whole interval are 10 seconds
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Wait_LongWork_PublishesTheProgress()
    {
        var published = 0;
        var work = new TaskCompletionSource();

        await FileDownloadOperation<int>.WaitWithProgressAsync(work.Task, () =>
        {
            if (++published == 2)
            {
                work.SetResult();
            }

            return Task.CompletedTask;
        });

        published.Should().Be(2);
    }

    [Fact]
    public async Task Wait_FailedWork_ThrowsItsFailure()
    {
        var wait = async () => await FileDownloadOperation<int>.WaitWithProgressAsync(Task.FromException(new IOException("broken")), () => Task.CompletedTask);

        await wait.Should().ThrowAsync<IOException>().WithMessage("broken");
    }
}
