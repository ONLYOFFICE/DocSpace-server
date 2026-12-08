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

/// <summary>Not run in parallel: xUnit runs it after the parallel collections, so no other thread uses the selector regexes then.</summary>
[CollectionDefinition(nameof(SelectorsAllocationCollection), DisableParallelization = true)]
public class SelectorsAllocationCollection;

/// <summary>
/// A generated regex keeps one cached runner; a call made while another thread holds it builds a new runner and allocates.
/// So the test runs with no other test in parallel, and what it pins is a warmed-up call with no concurrent caller.
/// </summary>
[Collection(nameof(SelectorsAllocationCollection))]
public class SelectorsAllocationTests
{
    [Fact]
    public void IsProviderId_AllocatesNothingWithoutAConcurrentCaller()
    {
        const string id = "box-12-folder|file.docx";
        var matched = Selectors.IsProviderId(Selectors.Box.Id, id);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            matched &= Selectors.IsProviderId(Selectors.Box.Id, id);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        matched.Should().BeTrue();
        allocated.Should().Be(0);
    }
}
