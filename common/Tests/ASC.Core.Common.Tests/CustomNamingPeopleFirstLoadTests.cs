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


namespace ASC.Core.Common.Tests;

/// <summary>
/// The predefined naming schemas (<c>CustomNamingPeople</c>) are parsed once per process, on first use. Callers that
/// arrive while that first use is still parsing have to get the whole list: a caller that got an empty one found no
/// default schema, and <c>GET /api/2.0/settings</c> answered 500 for the requests that came in right after a start.
/// The test can fail only while nothing else in the test process has used <c>CustomNamingPeople</c> before it.
/// </summary>
public class CustomNamingPeopleFirstLoadTests
{
    private const int Callers = 64;

    [Fact]
    public async Task GetPeopleNamesAsync_CallersArriveDuringTheFirstLoad_AllFindTheDefaultSchema()
    {
        // Arrange: the callers start a quarter of a millisecond apart, so some of them arrive while the first one is
        // still loading. The 50 ms before the first one let the thread pool pick the tasks up.
        var step = Stopwatch.Frequency / 4000;
        var start = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 20;

        // Act
        var found = await Task.WhenAll(Enumerable.Range(0, Callers).Select(i => Task.Run(async () =>
        {
            var due = start + i * step;
            while (Stopwatch.GetTimestamp() < due)
            {
                Thread.SpinWait(20);
            }

            return await new CustomNamingPeople(null).GetPeopleNamesAsync(PeopleNamesItem.DefaultID);
        })));

        // Assert: a caller that read the list before it was filled got null
        found.Should().NotContainNulls();
    }
}
