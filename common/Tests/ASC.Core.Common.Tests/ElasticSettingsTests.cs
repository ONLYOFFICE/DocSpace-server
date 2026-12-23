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
/// The size limits of the indexer (<c>ASC.ElasticSearch.Service.Settings</c>, section elastic) when the configuration sets
/// none, and when it sets one.
/// </summary>
public class ElasticSettingsTests
{
    private const long Mb = 1024 * 1024;

    [Fact]
    public void MaxContentLength_DefaultsTo30Mb()
    {
        Read([]).MaxContentLength.Should().Be(30 * Mb);
    }

    [Fact]
    public void MaxFileSize_DefaultsTo10Mb()
    {
        Read([]).MaxFileSize.Should().Be(10 * Mb);
    }

    [Fact]
    public void DefaultPortion_HoldsTheBase64OfTheLargestIndexedFile()
    {
        var settings = Read([]);
        var base64OfLargestFile = (settings.MaxFileSize!.Value + 2) / 3 * 4;

        (settings.MaxContentLength!.Value / 2).Should().BeGreaterThanOrEqualTo(base64OfLargestFile);
    }

    [Fact]
    public void MaxContentLength_KeepsAConfiguredValue()
    {
        Read(new() { ["elastic:MaxContentLength"] = (16 * Mb).ToString(CultureInfo.InvariantCulture) })
            .MaxContentLength.Should().Be(16 * Mb);
    }

    private static ElasticSettings Read(Dictionary<string, string?> values)
    {
        values["ConnectionStrings:0:name"] = "default";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        return new ElasticSettings(new ConfigurationExtension(configuration));
    }
}
