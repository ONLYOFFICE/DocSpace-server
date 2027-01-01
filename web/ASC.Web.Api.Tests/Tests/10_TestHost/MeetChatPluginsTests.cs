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

    private string Work => Path.Combine(_root.FullName, "Data", "apphost", "meet-chat", "plugins");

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
        Directory.GetDirectories(Work).Should().BeEmpty();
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
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    public void RemovePlugins_RemovesOnlyThoseOfTheServicesThatAreOff(bool meet, bool chat, bool mail)
    {
        // Arrange
        Install("meet", Archive("{}")).Should().BeNull();
        Install("chat", Archive("{}")).Should().BeNull();
        Install("mail", Archive("{}")).Should().BeNull();
        string[] running = [.. new[] { ("meet", meet), ("chat", chat), ("mail", mail) }.Where(service => service.Item2).Select(service => service.Item1)];

        // Act
        ASC.AppHost.Configuration.MeetChatConfiguration.RemovePlugins(_root.FullName, running);

        // Assert
        Directory.Exists(Path.Combine(WebPlugins, "meet")).Should().Be(meet);
        Directory.Exists(Path.Combine(WebPlugins, "chat")).Should().Be(chat);
        Directory.Exists(Path.Combine(WebPlugins, "mail")).Should().Be(mail);
    }

    [Fact]
    public void RemovePlugins_StopsOnAServiceThePortalsDoNotHave()
    {
        // Arrange
        Install("meet", Archive("{}")).Should().BeNull();

        // Act
        var remove = () => ASC.AppHost.Configuration.MeetChatConfiguration.RemovePlugins(_root.FullName, ["meet", "wiki"]);

        // Assert
        remove.Should().Throw<ArgumentException>().WithMessage("*wiki*");
        Directory.Exists(Path.Combine(WebPlugins, "meet")).Should().BeTrue();
    }

    [Fact]
    public void PluginTheAppHostHasNotInstalled_IsNeitherReplacedNorRemoved()
    {
        // Arrange
        var folder = Directory.CreateDirectory(Path.Combine(WebPlugins, "meet")).FullName;
        File.WriteAllText(Path.Combine(folder, "config.json"), """{"version":"own"}""");

        // Act
        var error = Install("meet", Archive("""{"version":"2"}"""));
        var removed = ASC.AppHost.Configuration.MeetChatPlugins.Remove(WebPlugins, Work, "meet");

        // Assert
        error.Should().NotBeNullOrEmpty();
        removed.Should().BeFalse();
        Manifest("meet").Should().Be("""{"version":"own"}""");
    }

    [Fact]
    public void Remove_NothingInstalled_SaysSo()
    {
        // Act
        var removed = ASC.AppHost.Configuration.MeetChatPlugins.Remove(WebPlugins, Work, "meet");

        // Assert
        removed.Should().BeFalse();
    }

    [Fact]
    public void Remove_LeavesNothingBehind()
    {
        // Arrange
        Install("meet", Archive("{}")).Should().BeNull();

        // Act
        var removed = ASC.AppHost.Configuration.MeetChatPlugins.Remove(WebPlugins, Work, "meet");

        // Assert
        removed.Should().BeTrue();
        Directory.GetDirectories(WebPlugins).Should().BeEmpty();
        Directory.GetDirectories(Work).Should().BeEmpty();
    }

    [Fact]
    public void Install_AfterAStartStoppedBetweenTheTwoRenames_BrokenArchiveStillKeepsTheEarlierCopy()
    {
        // Arrange
        Install("meet", Archive("""{"version":"1"}""")).Should().BeNull();
        Directory.Move(Path.Combine(WebPlugins, "meet"), Path.Combine(Work, "meet.new.previous"));

        // Act
        var error = Install("meet", NotAnArchive());

        // Assert
        error.Should().NotBeNullOrEmpty();
        Manifest("meet").Should().Contain("\"version\": \"1\"");
    }

    [Fact]
    public void Recover_NewCopyInPlace_DeletesWhatIsLeft()
    {
        // Arrange
        Install("meet", Archive("""{"version":"2"}""")).Should().BeNull();
        Directory.CreateDirectory(Path.Combine(Work, "meet.new.previous"));
        Directory.CreateDirectory(Path.Combine(Work, "meet.removed-1"));

        // Act
        ASC.AppHost.Configuration.MeetChatPlugins.Recover(WebPlugins, Work, "meet");

        // Assert
        Manifest("meet").Should().Contain("\"version\": \"2\"");
        Directory.GetDirectories(Work).Should().BeEmpty();
    }

    [Theory]
    [InlineData("NoPlugin", "Built", "Built", "second")]
    [InlineData("Built", "Built", "Built", "first")]
    [InlineData("Failed", "Built", "Failed", "first")]
    [InlineData("NoPlugin", "NoPlugin", "NoPlugin", "first, second")]
    public void BuildFirst_GoesOnOnlyWhenTheRefHasNoPlugin(string first, string second, string outcome, string reference)
    {
        // Act
        var result = ASC.AppHost.Configuration.MeetChatPlugins.BuildFirst(["first", "second"],
            name => Enum.Parse<ASC.AppHost.Configuration.MeetChatPlugins.BuildOutcome>(name == "first" ? first : second));

        // Assert
        result.Outcome.ToString().Should().Be(outcome);
        result.Reference.Should().Be(reference);
    }

    [Fact]
    public void Run_CommandThatHangs_IsStoppedAtTheLimit()
    {
        // Arrange
        var hangs = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("ping", "-n 60 127.0.0.1")
            : new ProcessStartInfo("sleep", "60");
        var watch = Stopwatch.StartNew();

        // Act
        var exitCode = ASC.AppHost.Configuration.MeetChatPlugins.Run(hangs, TimeSpan.FromMilliseconds(200));

        // Assert
        exitCode.Should().BeNull();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30));
    }

    private string? Install(string name, string archive) =>
        ASC.AppHost.Configuration.MeetChatPlugins.Install(archive, WebPlugins, Work, name);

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
