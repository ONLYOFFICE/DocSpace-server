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
/// How the development router behaves with the text <see cref="ASC.AppHost.Configuration.RouterKeepAlive"/> appends to
/// its upstream map: that the appended maps win over the earlier ones the router has already rendered, and that the
/// connection to a service is then kept and reused. Run on the real OpenResty image the AppHost starts
/// (<c>Constants.OpenRestyVersion</c>), with a configuration cut down to the two maps and a stand-in service that
/// answers with its connection's request count. Needs Docker, as the rest of the suite does. Lives here only because
/// the AppHost project, which no unit-test project references, is where the text is built.
/// </summary>
[Trait("Category", "TestHost")]
public sealed class RouterKeepAliveTests : IDisposable
{
    private const int ServicePort = 9001;

    private readonly DirectoryInfo _config = Directory.CreateTempSubdirectory("asc-router-");

    public void Dispose()
    {
        _config.Delete(recursive: true);
    }

    [Fact]
    public async Task AppendedText_OverridesTheRenderedMap_AndReusesTheConnection()
    {
        // Act
        var answers = await ThreeRequestsThroughTheRouterAsync(AppendedText());

        // Assert: one connection carries all three requests
        answers.Should().Equal("1", "2", "3");
    }

    [Fact]
    public async Task TheUpstreamAlone_WithTheRenderedClose_OpensAConnectionPerRequest()
    {
        // Arrange: the appended upstream and service map, without its $proxy_connection
        var text = AppendedText();
        var upstreamOnly = text[..text.IndexOf("map $http_upgrade", StringComparison.Ordinal)];

        // Act
        var answers = await ThreeRequestsThroughTheRouterAsync(upstreamOnly);

        // Assert
        answers.Should().Equal("1", "1", "1");
    }

    [Fact]
    public async Task TheHeaderAlone_WithoutTheUpstream_OpensAConnectionPerRequest()
    {
        // Arrange: the appended $proxy_connection, with the service still on the rendered address
        var text = AppendedText();
        var headerOnly = text[text.IndexOf("map $http_upgrade", StringComparison.Ordinal)..];

        // Act
        var answers = await ThreeRequestsThroughTheRouterAsync(headerOnly);

        // Assert
        answers.Should().Equal("1", "1", "1");
    }

    [Fact]
    public async Task OnThisImage_TheUpstreamIsReused_EvenWithoutTheKeepAliveDirective()
    {
        // Arrange: what the "keepalive 32" line adds is not the reuse itself; this pins that, so an image that changes it
        // shows up here
        var withoutDirective = AppendedText().Replace("    keepalive 32;\n", string.Empty, StringComparison.Ordinal);

        withoutDirective.Should().NotContain("keepalive 32");

        // Act
        var answers = await ThreeRequestsThroughTheRouterAsync(withoutDirective);

        // Assert
        answers.Should().Equal("1", "2", "3");
    }

    /// <summary>The text the AppHost appends for a service on the stand-in's port, with the host address put in.</summary>
    private static string AppendedText()
    {
        var text = ASC.AppHost.Configuration.RouterKeepAlive.Upstreams(new Dictionary<string, string>
        {
            ["SERVICE_FILES"] = $"http://{ASC.AppHost.Configuration.Constants.HostDockerInternal}:{ServicePort}"
        });

        text.Should().NotBeNull();

        return text!.Replace(ASC.AppHost.Configuration.RouterKeepAlive.HostAddressToken, "127.0.0.1", StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutTheAppendedText_EveryRequestOpensItsOwnConnection()
    {
        // Act: the rendered map alone, as the router ran before
        var answers = await ThreeRequestsThroughTheRouterAsync(appended: string.Empty);

        // Assert
        answers.Should().Equal("1", "1", "1");
    }

    [Fact]
    public void ServicesOnOnePort_ShareOneUpstream()
    {
        // Arrange: the preview profile, where every service is the monolith
        var monolith = $"http://{ASC.AppHost.Configuration.Constants.HostDockerInternal}:5051";

        // Act
        var text = ASC.AppHost.Configuration.RouterKeepAlive.Upstreams(new Dictionary<string, string>
        {
            ["SERVICE_FILES"] = monolith,
            ["SERVICE_PEOPLE_SERVER"] = monolith,
            ["SERVICE_API"] = monolith
        });

        // Assert
        text.Should().NotBeNull();
        CountOf(text!, "upstream ").Should().Be(1);
        CountOf(text!, "\"http://keepalive_5051\"").Should().Be(3);
    }

    [Theory]
    [InlineData(5003, 0)]
    [InlineData(5000, 1)]
    public void Sockets_GetAMapOfTheirOwn_OnlyOnAHostOtherThanWebStudios(int studioPort, int maps)
    {
        // Arrange: in the cluster stack the api role answers for Web.Studio and the socket role serves the hub
        var host = $"http://{ASC.AppHost.Configuration.Constants.HostDockerInternal}";

        // Act
        var text = ASC.AppHost.Configuration.RouterKeepAlive.Upstreams(new Dictionary<string, string>
        {
            ["SERVICE_STUDIO"] = $"{host}:{studioPort}",
            ["SERVICE_SOCKET"] = $"{host}:5003"
        });

        // Assert
        CountOf(text!, "$socket_io_url {\n    default \"http://keepalive_5003\"").Should().Be(maps);
        CountOf(text!, $"$webstudio_service_url {{\n    default \"http://keepalive_{studioPort}\"").Should().Be(1);
    }

    [Fact]
    public void ServicesNotOnTheHost_GetNoText()
    {
        // Act: the docker mode, where the services are containers on the router's network
        var text = ASC.AppHost.Configuration.RouterKeepAlive.Upstreams(new Dictionary<string, string>
        {
            ["SERVICE_FILES"] = "http://asc-files:5007"
        });

        // Assert
        text.Should().BeNull();
    }

    private static int CountOf(string text, string part)
    {
        return text.Split(part).Length - 1;
    }

    /// <summary>
    /// Starts the router image with the rendered map (the template's map of $files_service_url onto the stand-in, and
    /// its $proxy_connection that sends "close"), then <paramref name="appended"/>, as the AppHost's start command
    /// appends it; sends three requests through the router and returns the stand-in's answers, the number of the
    /// request on its connection.
    /// </summary>
    private async Task<string[]> ThreeRequestsThroughTheRouterAsync(string appended)
    {
        await File.WriteAllTextAsync(Path.Combine(_config.FullName, "appended.conf"), appended, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_config.FullName, "nginx.conf"), string.Join('\n',
            "worker_processes 1;",
            "events {}",
            "http {",
            // the image logs requests to stdout, where the answers are read
            "    access_log off;",
            $"    map $scheme $files_service_url {{ default \"http://127.0.0.1:{ServicePort}\"; }}",
            "    map $http_upgrade $proxy_connection { default upgrade; '' close; }",
            "    include /router/appended.conf;",
            "    server {",
            $"        listen {ServicePort};",
            "        location / { return 200 \"$connection_requests\"; }",
            "    }",
            "    server {",
            "        listen 8080;",
            "        location / {",
            "            proxy_http_version 1.1;",
            "            proxy_set_header Connection $proxy_connection;",
            "            proxy_pass $files_service_url;",
            "        }",
            "    }",
            "}",
            ""), TestContext.Current.CancellationToken);

        var start = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (var argument in new[]
                 {
                     "run", "--rm", "-v", $"{_config.FullName}:/router:ro",
                     $"openresty/openresty:{ASC.AppHost.Configuration.Constants.OpenRestyVersion}-alpine",
                     "sh", "-c",
                     "/usr/local/openresty/bin/openresty -c /router/nginx.conf && sleep 1 && " +
                     "for i in 1 2 3; do wget -qO- http://127.0.0.1:8080/; echo; done"
                 })
        {
            start.ArgumentList.Add(argument);
        }

        using var docker = Process.Start(start)!;
        var output = docker.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = docker.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await docker.WaitForExitAsync(TestContext.Current.CancellationToken);

        docker.ExitCode.Should().Be(0, await error);

        return (await output).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
