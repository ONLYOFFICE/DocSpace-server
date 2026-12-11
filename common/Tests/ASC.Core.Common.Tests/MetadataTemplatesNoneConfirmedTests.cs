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
/// The answer "the tenant has no metadata template" for a caller that loses data on a wrong one (a copy that leaves
/// the metadata behind): the cached "none" counts only when the database confirms it.
/// </summary>
public class MetadataTemplatesNoneConfirmedTests
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    public async Task IsNoneConfirmed_CachedAnswerAndDatabase(bool cachedHasTemplates, bool existInDatabase, bool expected)
    {
        var none = await MetadataTemplatesCache.IsNoneConfirmedAsync(cachedHasTemplates, () => Task.FromResult(existInDatabase));

        none.Should().Be(expected);
    }

    [Fact]
    public async Task IsNoneConfirmed_CachedSome_DoesNotAskTheDatabase()
    {
        var asked = 0;

        await MetadataTemplatesCache.IsNoneConfirmedAsync(true, () =>
        {
            asked++;

            return Task.FromResult(false);
        });

        asked.Should().Be(0);
    }

    [Fact]
    public async Task IsNoneConfirmed_CachedNone_AsksTheDatabaseOnce()
    {
        var asked = 0;

        await MetadataTemplatesCache.IsNoneConfirmedAsync(false, () =>
        {
            asked++;

            return Task.FromResult(false);
        });

        asked.Should().Be(1);
    }
}
