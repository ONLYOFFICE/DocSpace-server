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
/// The name check of an installation-wide upload over the portals of the installation
/// (<c>WebPluginManager.ClashesWithAnyAsync</c>, bug 86347). A portal whose plugins cannot be read, a timed-out read
/// included, is reported and skipped, so one unreadable portal does not fail every installation-wide upload, and the
/// other portals are still compared. A package that keeps the <c>name</c> and <c>pluginName</c> of an installed
/// installation-wide plugin (<c>WebPluginManager.KeepsInstalledNames</c>) replaces it and is not compared, so a portal
/// plugin that already shares its name does not block its update.
/// </summary>
[Trait("Bug", "86347")]
public class WebPluginPortalClashTests
{
    private static readonly WebPlugin _uploaded = new() { Name = "clash-check", PluginName = "ClashCheck" };

    public static TheoryData<WebPlugin> Clashing =>
    [
        new WebPlugin { Name = "CLASH-CHECK", PluginName = "Other" },
        new WebPlugin { Name = "other", PluginName = "ClashCheck" }
    ];

    [Theory]
    [MemberData(nameof(Clashing))]
    public async Task ClashesWithAny_APortalHoldsTheNameOrPluginName_IsTrue(WebPlugin held)
    {
        // Arrange
        var plugins = new Dictionary<int, List<WebPlugin>> { [1] = [], [2] = [held] };

        // Act
        var result = await WebPluginManager.ClashesWithAnyAsync(_uploaded, [1, 2], id => Task.FromResult(plugins[id]), (_, _) => Task.CompletedTask);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task ClashesWithAny_NoPortalHoldsIt_IsFalse()
    {
        // Act
        var result = await WebPluginManager.ClashesWithAnyAsync(_uploaded, [1, 2],
            _ => Task.FromResult(new List<WebPlugin> { new() { Name = "other", PluginName = "Other" } }), (_, _) => Task.CompletedTask);

        // Assert
        result.Should().BeFalse();
    }

    public static TheoryData<Exception> ReadFailures =>
    [
        new IOException("The storage of the portal is unreachable"),
        new TaskCanceledException("The listing of the storage timed out")
    ];

    [Theory]
    [MemberData(nameof(ReadFailures))]
    public async Task ClashesWithAny_AnUnreadablePortal_IsReportedAndSkipped(Exception failure)
    {
        // Arrange
        var notRead = new List<(int TenantId, Exception Exception)>();

        // Act
        var result = await WebPluginManager.ClashesWithAnyAsync(_uploaded, [1, 2],
            id => id == 1 ? Task.FromException<List<WebPlugin>>(failure) : Task.FromResult(new List<WebPlugin>()),
            (id, e) =>
            {
                notRead.Add((id, e));
                return Task.CompletedTask;
            });

        // Assert
        result.Should().BeFalse();
        notRead.Should().ContainSingle().Which.Should().Be((1, failure));
    }

    [Fact]
    public async Task ClashesWithAny_AnUnreadablePortalBeforeAClash_StillFindsTheClash()
    {
        // Arrange
        var notRead = new List<int>();

        // Act
        var result = await WebPluginManager.ClashesWithAnyAsync(_uploaded, [1, 2],
            id => id == 1
                ? Task.FromException<List<WebPlugin>>(new IOException("The storage of the portal is unreachable"))
                : Task.FromResult(new List<WebPlugin> { new() { Name = "clash-check", PluginName = "Other" } }),
            (id, _) =>
            {
                notRead.Add(id);
                return Task.CompletedTask;
            });

        // Assert
        result.Should().BeTrue();
        notRead.Should().Equal(1);
    }

    [Theory]
    [InlineData("CLASH-CHECK", "ClashCheck", true)]
    [InlineData("clash-check", "Renamed", false)]
    [InlineData("other", "ClashCheck", false)]
    public void KeepsInstalledNames_ComparesNameAndPluginName(string installedName, string installedPluginName, bool expected)
    {
        // Arrange
        var installed = new List<WebPlugin> { new() { Name = installedName, PluginName = installedPluginName } };

        // Act
        var result = WebPluginManager.KeepsInstalledNames(_uploaded, installed);

        // Assert
        result.Should().Be(expected);
    }
}
