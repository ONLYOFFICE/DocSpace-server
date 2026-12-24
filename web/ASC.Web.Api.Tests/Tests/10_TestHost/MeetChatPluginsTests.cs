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

namespace ASC.Web.Api.Tests.Tests._10_TestHost;

/// <summary>
/// How the AppHost puts the plugins `meet` and `chat` among the system plugins of a development stack and takes them
/// away again (MeetChatPlugins, MeetChatConfiguration.RemovePlugins), on a temporary folder. Lives here only because no
/// unit-test project references the AppHost.
/// </summary>
[Trait("Category", "TestHost")]
public sealed class MeetChatPluginsTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("asc-meet-chat-plugins-");

    private string WebPlugins => Path.Combine(_root.FullName, "Data", "Studio", "webplugins");

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Fact]
    public void Install_NewPlugin_IsUnpackedAndSwitchedOn()
    {
        // Act
        var error = Install("meet", Archive("""{"name":"meet","version":"2"}"""));

        // Assert
        error.Should().BeNull();
        Manifest("meet").Should().Contain("\"enabled\": true").And.Contain("\"version\": \"2\"");
    }

    [Fact]
    public void Install_OverAnEarlierCopy_LeavesNoFileOfIt()
    {
        // Arrange
        Install("meet", Archive("""{"version":"1"}""", "old.js")).Should().BeNull();

        // Act
        var error = Install("meet", Archive("""{"version":"2"}"""));

        // Assert
        error.Should().BeNull();
        Manifest("meet").Should().Contain("\"version\": \"2\"");
        File.Exists(Path.Combine(WebPlugins, "meet", "old.js")).Should().BeFalse();
        Directory.GetDirectories(_root.FullName, "staging*").Should().BeEmpty();
    }

    [Theory]
    [InlineData("not an archive")]
    [InlineData("no manifest")]
    [InlineData("broken manifest")]
    [InlineData("manifest is not an object")]
    [InlineData("manifest with a key twice")]
    public void Install_BrokenArchive_SaysWhyAndKeepsTheEarlierCopy(string kind)
    {
        // Arrange
        Install("meet", Archive("""{"version":"1"}""")).Should().BeNull();
        var broken = kind switch
        {
            "not an archive" => NotAnArchive(),
            "no manifest" => Archive(null),
            "broken manifest" => Archive("{"),
            "manifest with a key twice" => Archive("""{"version":"2","version":"3"}"""),
            _ => Archive("[]")
        };

        // Act
        var error = Install("meet", broken);

        // Assert
        error.Should().NotBeNullOrEmpty();
        Manifest("meet").Should().Contain("\"version\": \"1\"").And.Contain("\"enabled\": true");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void RemovePlugins_RemovesOnlyThoseOfTheServicesThatAreOff(bool meet, bool chat)
    {
        // Arrange
        Install("meet", Archive("{}")).Should().BeNull();
        Install("chat", Archive("{}")).Should().BeNull();

        // Act
        ASC.AppHost.Configuration.MeetChatConfiguration.RemovePlugins(_root.FullName, meet, chat);

        // Assert
        Directory.Exists(Path.Combine(WebPlugins, "meet")).Should().Be(meet);
        Directory.Exists(Path.Combine(WebPlugins, "chat")).Should().Be(chat);
    }

    [Fact]
    public void RemovePlugins_PluginTheAppHostHasNotInstalled_Stays()
    {
        // Arrange
        var folder = Directory.CreateDirectory(Path.Combine(WebPlugins, "meet")).FullName;
        File.WriteAllText(Path.Combine(folder, "config.json"), "{}");

        // Act
        ASC.AppHost.Configuration.MeetChatConfiguration.RemovePlugins(_root.FullName, meet: false, chat: false);

        // Assert
        File.Exists(Path.Combine(folder, "config.json")).Should().BeTrue();
    }

    [Fact]
    public void RemovePlugins_NothingInstalled_DoesNothing()
    {
        // Act
        var remove = () => ASC.AppHost.Configuration.MeetChatConfiguration.RemovePlugins(_root.FullName, meet: false, chat: false);

        // Assert
        remove.Should().NotThrow();
    }

    private string? Install(string name, string archive) =>
        ASC.AppHost.Configuration.MeetChatPlugins.Install(archive, WebPlugins, name, Path.Combine(_root.FullName, "staging"));

    private string Manifest(string name) => File.ReadAllText(Path.Combine(WebPlugins, name, "config.json"));

    private string NotAnArchive()
    {
        var path = Path.Combine(_root.FullName, "broken.zip");
        File.WriteAllText(path, "<html>502</html>");

        return path;
    }

    private string Archive(string? manifest, string script = "plugin.js")
    {
        var path = Path.Combine(_root.FullName, Guid.NewGuid() + ".zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        Write(script, "");

        if (manifest is not null)
        {
            Write("config.json", manifest);
        }

        return path;

        void Write(string name, string text)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(text);
        }
    }
}
