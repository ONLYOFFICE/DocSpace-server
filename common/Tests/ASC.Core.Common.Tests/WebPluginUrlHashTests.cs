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
/// The <c>hash</c> query of a plugin's script address (<c>WebPluginManager.GetUrlHash</c>): the upload time and the
/// manifest <c>version</c>, so every upload, and every new version placed in storage, gets an address no browser has
/// cached; the <c>version</c> alone for a plugin whose manifest carries no upload time.
/// </summary>
public class WebPluginUrlHashTests
{
    [Fact]
    public void GetUrlHash_UploadedPlugin_TakesTheUploadTimeAndTheVersion()
    {
        // Arrange
        var createOn = new DateTime(2026, 12, 1, 10, 15, 30, DateTimeKind.Utc);
        var webPlugin = new WebPlugin { Name = "hash-upload", Version = "1.0.0", CreateOn = createOn };

        // Act
        var hash = WebPluginManager.GetUrlHash(webPlugin);

        // Assert
        hash.Should().Be($"?hash={createOn.Ticks}-1.0.0");
    }

    [Fact]
    public void GetUrlHash_SameVersionUploadedTwice_Differs()
    {
        // Arrange
        var first = new WebPlugin { Name = "hash-again", Version = "1.0.0", CreateOn = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc) };
        var second = new WebPlugin { Name = "hash-again", Version = "1.0.0", CreateOn = first.CreateOn.AddSeconds(1) };

        // Act + Assert
        WebPluginManager.GetUrlHash(second).Should().NotBe(WebPluginManager.GetUrlHash(first));
    }

    [Fact]
    public void GetUrlHash_NewVersionUnderTheSameUploadTime_Differs()
    {
        // Arrange
        var createOn = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var first = new WebPlugin { Name = "hash-refresh", Version = "1.0.0", CreateOn = createOn };
        var second = new WebPlugin { Name = "hash-refresh", Version = "1.1.0", CreateOn = createOn };

        // Act + Assert
        WebPluginManager.GetUrlHash(second).Should().NotBe(WebPluginManager.GetUrlHash(first));
    }

    [Fact]
    public void GetUrlHash_VersionWithAReservedCharacter_IsEscaped()
    {
        // Arrange
        var webPlugin = new WebPlugin { Name = "hash-escaped", Version = "1.0.0+build&x" };

        // Act
        var hash = WebPluginManager.GetUrlHash(webPlugin);

        // Assert
        hash.Should().Be("?hash=1.0.0%2Bbuild%26x");
    }

    [Theory]
    [InlineData("1.2.0", "?hash=1.2.0")]
    [InlineData(null, "")]
    [InlineData("", "")]
    public void GetUrlHash_PluginWithoutUploadTime_TakesTheVersion(string? version, string expected)
    {
        // Arrange
        var webPlugin = new WebPlugin { Name = "hash-stored", Version = version };

        // Act
        var hash = WebPluginManager.GetUrlHash(webPlugin);

        // Assert
        hash.Should().Be(expected);
    }
}
