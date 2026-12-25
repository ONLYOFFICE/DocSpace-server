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
/// How the AppHost reads the settings of the meetings and the team chat and checks the buildtools checkout for their
/// routes (MeetChatConfiguration). Lives here only because no unit-test project references the AppHost.
/// </summary>
[Trait("Category", "TestHost")]
public sealed class MeetChatConfigurationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("asc-meet-chat-configuration-");

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    [InlineData("", true, true)]
    [InlineData("1", false, true)]
    [InlineData(" Yes ", false, true)]
    [InlineData("off", true, false)]
    [InlineData("0", true, false)]
    [InlineData("maybe", false, false)]
    [InlineData("maybe", true, true)]
    public void Switch_TakesTheValueOrTheDefault(string? value, bool byDefault, bool expected)
    {
        ASC.AppHost.Configuration.MeetChatConfiguration.Switch(Settings(value), "KEY", byDefault).Should().Be(expected);
    }

    [Theory]
    [InlineData("1", false, true)]
    [InlineData("true", true, false)]
    [InlineData(null, false, false)]
    public void Runs_OnlyWhenOnAndNotInATestRun(string? value, bool isIntegrationTest, bool expected)
    {
        ASC.AppHost.Configuration.MeetChatConfiguration.Runs(Settings(value), "KEY", isIntegrationTest).Should().Be(expected);
    }

    [Fact]
    public void ConfiguredPath_IsTakenFromTheGivenFolder()
    {
        ASC.AppHost.Configuration.MeetChatConfiguration.ConfiguredPath(Settings(Path.Combine("..", "meet")), "KEY", Path.Combine(_root.FullName, "host"))
            .Should().Be(Path.Combine(_root.FullName, "meet"));
        ASC.AppHost.Configuration.MeetChatConfiguration.ConfiguredPath(Settings(""), "KEY", _root.FullName).Should().BeNull();
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    public void RequireRoutes_StopsWithoutTheRoutesOrTheirInclude(bool routes, bool include, bool stops)
    {
        // Arrange
        var buildtools = Path.Combine(_root.FullName, "buildtools");
        var nginx = Directory.CreateDirectory(Path.Combine(buildtools, "config", "nginx")).FullName;
        File.WriteAllText(Path.Combine(nginx, "onlyoffice.conf"),
            include ? "    include /etc/nginx/includes/services/server-*.conf;" : "    # include /etc/nginx/includes/services/server-*.conf;");

        if (routes)
        {
            var router = Directory.CreateDirectory(Path.Combine(buildtools, "install", "docker", "config", "meet", "router")).FullName;
            File.WriteAllText(Path.Combine(router, "server-meet.conf"), "");
        }

        // Act
        var require = () => ASC.AppHost.Configuration.MeetChatConfiguration.RequireRoutes(_root.FullName, "meet");

        // Assert
        if (stops)
        {
            require.Should().Throw<InvalidOperationException>().WithMessage($"*{buildtools}*");
        }
        else
        {
            require.Should().NotThrow();
        }
    }

    private static IConfiguration Settings(string? value) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["KEY"] = value }).Build();
}
