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
/// The steps the AppHost puts before the start of the integration-test router (NginxConfiguration.OwnConfCopyCommand
/// and RouterClientCheckCommand), run on the real OpenResty image with a cut-down buildtools/config/nginx: what a good
/// folder gives, and that each failure the steps check stops the start with its reason in the log. Needs Docker, as the
/// rest of the suite does. Lives here only because no unit-test project references the AppHost.
/// </summary>
[Trait("Category", "TestHost")]
public sealed class RouterStartCommandTests : IDisposable
{
    private const string Reached = "START REACHED";
    private const string RedisHostLine = "        local redis_host = \"127.0.0.1\"";
    private const string RedisPortLine = "        local redis_port = 6379";

    private readonly DirectoryInfo _config = Directory.CreateTempSubdirectory("asc-router-start-");

    public void Dispose()
    {
        _config.Delete(recursive: true);
    }

    [Fact]
    public async Task GoodFolder_IsCopied_AndTheCspBlockNamesTheRedisGiven()
    {
        // Arrange
        await WriteConfigAsync(RedisHostLine, RedisPortLine, "5001");

        // Act
        var run = await RunAsync("redis.test", "6390",
            "cat /etc/nginx/conf.d/onlyoffice.conf && ls /etc/nginx/conf.d");

        // Assert
        run.ExitCode.Should().Be(0, run.Error);
        run.Output.Should().Contain(Reached)
            .And.Contain("local redis_host = \"redis.test\"")
            .And.Contain("local redis_port = 6390")
            .And.Contain("onlyoffice-client.conf")
            .And.NotContain("default.conf");
    }

    [Theory]
    [InlineData("", "6390")]
    [InlineData("redis.test", "")]
    public async Task EmptyRedisAddress_StopsTheStart_WithItsReason(string host, string port)
    {
        // Arrange
        await WriteConfigAsync(RedisHostLine, RedisPortLine, "5001");

        // Act
        var run = await RunAsync(host, port);

        // Assert
        ShouldStop(run, "router start: CSP_REDIS_HOST or CSP_REDIS_PORT is empty");
    }

    [Fact]
    public async Task OnlyofficeConfWithoutTheRedisHostLine_StopsTheStart_WithItsReason()
    {
        // Arrange
        await WriteConfigAsync("        local redis_host = \"10.0.0.1\"", RedisPortLine, "5001");

        // Act
        var run = await RunAsync("redis.test", "6390");

        // Assert
        ShouldStop(run, "router start: onlyoffice.conf has no line local redis_host");
    }

    [Fact]
    public async Task OnlyofficeConfWithoutTheRedisPortLine_StopsTheStart_WithItsReason()
    {
        // Arrange
        await WriteConfigAsync(RedisHostLine, "        local redis_port = 6380", "5001");

        // Act
        var run = await RunAsync("redis.test", "6390");

        // Assert
        ShouldStop(run, "router start: onlyoffice.conf has no line local redis_port");
    }

    [Fact]
    public async Task NoFolderToCopy_StopsTheStart_WithItsReason()
    {
        // Act: nothing is mounted where the copy reads
        var run = await RunAsync("redis.test", "6390", mount: false);

        // Assert
        ShouldStop(run, "router start: copying buildtools/config/nginx into conf.d failed");
    }

    [Fact]
    public async Task ClientServerOnAnotherPort_StopsTheStart_WithItsReason()
    {
        // Arrange
        await WriteConfigAsync(RedisHostLine, RedisPortLine, "5002");

        // Act
        var run = await RunAsync("redis.test", "6390");

        // Assert
        ShouldStop(run, "router start: onlyoffice-client.conf does not listen on 5001");
    }

    [Fact]
    public async Task Substitute_ReplacesTheNamesGiven_AndLeavesTheVariablesOfNginx()
    {
        // Arrange: a name that begins another one, both forms, an nginx variable and a name that was not given
        await WriteConfigAsync(RedisHostLine, RedisPortLine, "5001");
        await File.WriteAllTextAsync(Path.Combine(_config.FullName, "probe.template"),
            "a $CSP_REDIS_HOST; b ${CSP_REDIS_PORT}; c \"$CSP_REDIS_HOST\" $host; d $CSP_REDIS_HOST_API ${CSP_REDIS_HOST_API};\ne $CSP_REDIS_HOST",
            TestContext.Current.CancellationToken);
        var substitute = ASC.AppHost.Configuration.NginxConfiguration.SubstituteCommand(
            [ASC.AppHost.Configuration.NginxConfiguration.CspRedisHostVariable, ASC.AppHost.Configuration.NginxConfiguration.CspRedisPortVariable],
            "/etc/nginx/conf.d/probe.template", "/tmp/probe.conf");

        // Act
        var run = await RunAsync("http://host.docker.internal:5007", "6390", substitute + "cat /tmp/probe.conf");

        // Assert
        run.ExitCode.Should().Be(0, run.Error);
        run.Output.Should().EndWith(
            "a http://host.docker.internal:5007; b 6390; c \"http://host.docker.internal:5007\" $host; d $CSP_REDIS_HOST_API ${CSP_REDIS_HOST_API};\n"
            + "e http://host.docker.internal:5007");
    }

    private static void ShouldStop((int ExitCode, string Output, string Error) run, string reason)
    {
        run.ExitCode.Should().NotBe(0);
        run.Output.Should().NotContain(Reached);
        run.Error.Should().Contain(reason);
    }

    /// <summary>The two files of buildtools/config/nginx the steps read, cut down to the lines they look at.</summary>
    private async Task WriteConfigAsync(string redisHostLine, string redisPortLine, string clientPort)
    {
        await File.WriteAllTextAsync(Path.Combine(_config.FullName, "onlyoffice.conf"), string.Join('\n',
            "server {",
            "    access_by_lua_block {",
            redisHostLine,
            redisPortLine,
            "    }",
            "}",
            ""), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_config.FullName, "onlyoffice-client.conf"), string.Join('\n',
            "server {",
            $"\tlisten {clientPort};",
            "\troot /var/www/client;",
            "}",
            ""), TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Runs the two steps on the router image, as the AppHost's start command runs them, then <paramref name="after"/>
    /// in place of the rest of the start; the output carries <see cref="Reached"/> only when the steps let it go on.
    /// </summary>
    private async Task<(int ExitCode, string Output, string Error)> RunAsync(string host, string port, string after = "true", bool mount = true)
    {
        var start = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        string[] volume = mount ? ["-v", $"{_config.FullName}:{ASC.AppHost.Configuration.NginxConfiguration.ConfSource}:ro"] : [];

        foreach (var argument in (string[])
                 [
                     "run", "--rm", .. volume,
                     "-e", $"{ASC.AppHost.Configuration.NginxConfiguration.CspRedisHostVariable}={host}",
                     "-e", $"{ASC.AppHost.Configuration.NginxConfiguration.CspRedisPortVariable}={port}",
                     $"openresty/openresty:{ASC.AppHost.Configuration.Constants.OpenRestyVersion}-alpine",
                     "/bin/sh", "-c",
                     ASC.AppHost.Configuration.NginxConfiguration.OwnConfCopyCommand +
                     ASC.AppHost.Configuration.NginxConfiguration.RouterClientCheckCommand +
                     $"echo '{Reached}' && {after}"
                 ])
        {
            start.ArgumentList.Add(argument);
        }

        using var docker = Process.Start(start)!;
        var output = docker.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = docker.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await docker.WaitForExitAsync(TestContext.Current.CancellationToken);

        return (docker.ExitCode, await output, await error);
    }
}
