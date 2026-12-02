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
/// The members an administrator's list of personal plugins reads (<c>WebPluginManager.GetPersonalPluginOwners</c>):
/// the first segment of every <c>&lt;userId&gt;/&lt;name&gt;/config.json</c> the storage lists. Object storage has no
/// folders, so the owners come from the listed files, whichever separator the storage uses.
/// </summary>
public class PersonalWebPluginOwnersTests
{
    [Fact]
    public void GetPersonalPluginOwners_ListedConfigFiles_GivesEachOwnerOnce()
    {
        // Arrange
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var withoutPlugins = Guid.NewGuid();
        string[] configFiles =
        [
            $"{first}/notes/config.json",
            $"{first}/clock/config.json",
            $"{second}\\notes\\config.json",
            "notes/config.json",
            "not-a-user/notes/config.json",
            $"{first}/notes/assets/config.json",
            $"{withoutPlugins}/notes/assets/config.json"
        ];

        // Act
        var owners = WebPluginManager.GetPersonalPluginOwners(configFiles);

        // Assert
        owners.Should().Equal(first, second);
    }

    [Fact]
    public void PrepareStoredPlugin_ManifestNamingAnotherUser_TakesTheFolderOwner()
    {
        // Arrange: a restore moved the folder to the member's new id and left the old id in the manifest
        var folderOwner = Guid.NewGuid();
        var webPlugin = new WebPlugin { Name = "restored", CreateBy = Guid.NewGuid() };

        // Act
        WebPluginManager.PrepareStoredPlugin(webPlugin, false, folderOwner);

        // Assert
        webPlugin.CreateBy.Should().Be(folderOwner);
        webPlugin.Personal.Should().BeTrue();
    }

    [Fact]
    public void PrepareStoredPlugin_PortalPlugin_KeepsTheUploaderOfTheManifest()
    {
        // Arrange
        var uploader = Guid.NewGuid();
        var webPlugin = new WebPlugin { Name = "portal", CreateBy = uploader };

        // Act
        WebPluginManager.PrepareStoredPlugin(webPlugin, false, null);

        // Assert
        webPlugin.CreateBy.Should().Be(uploader);
        webPlugin.Personal.Should().BeFalse();
    }

    [Fact]
    public void CopyForChange_CopyChanged_LeavesTheLoadedSettingsAsTheyWere()
    {
        // Arrange
        var loaded = new WebPluginSettings
        {
            EnabledPlugins = new Dictionary<string, WebPluginState> { ["kept"] = new(true, "settings") }
        };

        // Act
        var copy = WebPluginManager.CopyForChange(loaded);
        copy.EnabledPlugins.Remove("kept");
        copy.EnabledPlugins["added"] = new WebPluginState(true, null);

        // Assert
        loaded.EnabledPlugins.Keys.Should().Equal("kept");
        copy.EnabledPlugins.Keys.Should().Equal("added");
    }

    [Fact]
    public void PageMemberWebPlugins_OwnersListedInReverse_OrdersByNameThenMemberIdAndCutsThePage()
    {
        // Arrange
        var lower = new Guid("00000000-0000-0000-0000-000000000001");
        var higher = new Guid("00000000-0000-0000-0000-000000000002");
        WebPlugin[] listed =
        [
            new() { Name = "c", CreateBy = higher },
            new() { Name = "b", CreateBy = higher },
            new() { Name = "a", CreateBy = higher },
            new() { Name = "b", CreateBy = lower }
        ];

        // Act
        var page = WebPluginManager.PageMemberWebPlugins(listed, 1, 2);

        // Assert
        page.Select(x => (x.Name, x.CreateBy)).Should().Equal(("b", lower), ("b", higher));
    }

    [Fact]
    public void CopyForChange_NothingLoaded_GivesSettingsWithoutStates()
    {
        // Act
        var copy = WebPluginManager.CopyForChange(null);

        // Assert
        copy.Should().NotBeNull();
        copy.EnabledPlugins.Should().BeNull();
    }
}
