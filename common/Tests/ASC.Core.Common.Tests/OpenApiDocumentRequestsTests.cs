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
/// Which requests reach the OpenAPI generator. Swashbuckle's middleware takes the generator as an argument of its
/// Invoke, so a request of any path resolves it, and the first one runs the generator's configuration.
/// <c>UseOpenApi</c> sends only the paths under the prefix of the document route to that middleware.
/// </summary>
public class OpenApiDocumentRequestsTests
{
    private static readonly string _documentFolder = $"/openapi/{Assembly.GetEntryAssembly()!.GetName().Name!.ToLowerInvariant()}";

    [Fact]
    public async Task SwaggerMiddleware_RequestOfAnyPath_ConfiguresTheGenerator()
    {
        // the behaviour of Swashbuckle the branch in UseOpenApi is there for
        var configured = 0;
        await using var provider = CreateServices(() => configured++).BuildServiceProvider();

        var response = await SendAsync(provider, app => app.UseSwagger(), "/api/2.0/files");

        response.ReachedTheEnd.Should().BeTrue();
        configured.Should().Be(1);
    }

    [Fact]
    public async Task UseOpenApi_RequestOutsideTheDocumentPrefix_PassesWithoutConfiguringTheGenerator()
    {
        var configured = 0;
        await using var provider = CreateServices(() => configured++).BuildServiceProvider();

        var response = await SendAsync(provider, app => app.UseOpenApi(), "/api/2.0/files");

        response.ReachedTheEnd.Should().BeTrue();
        configured.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UseOpenApi_DocumentRequest_ReturnsTheDocument(bool upperCase)
    {
        var configured = 0;
        await using var provider = CreateServices(() => configured++).BuildServiceProvider();

        // the route template matches its literal segments without regard to case, and so does the prefix check in
        // front of it
        var path = (upperCase ? _documentFolder.ToUpperInvariant() : _documentFolder) + "/v1.json";
        var response = await SendAsync(provider, app => app.UseOpenApi(), path);

        response.ReachedTheEnd.Should().BeFalse();
        response.StatusCode.Should().Be(StatusCodes.Status200OK);
        response.Body.Should().Contain("\"openapi\"").And.Contain("\"title\": \"probe\"");
        configured.Should().Be(1);
    }

    [Fact]
    public async Task UseOpenApi_OtherPathUnderTheDocumentPrefix_PassesToTheNextMiddleware()
    {
        var configured = 0;
        await using var provider = CreateServices(() => configured++).BuildServiceProvider();

        // the webhook contract and the UI live under the same prefix and are served further down the pipeline;
        // such a request still goes through the middleware of the documents, so it configures the generator
        var response = await SendAsync(provider, app => app.UseOpenApi(), "/openapi/docspace.webhooks/1.0.yaml");

        response.ReachedTheEnd.Should().BeTrue();
        configured.Should().Be(1);
    }

    private static async Task<(bool ReachedTheEnd, int StatusCode, string Body)> SendAsync(ServiceProvider provider, Action<IApplicationBuilder> configure, string path)
    {
        var reachedTheEnd = false;
        var app = new ApplicationBuilder(provider);
        configure(app);
        app.Run(_ =>
        {
            reachedTheEnd = true;

            return Task.CompletedTask;
        });
        var pipeline = app.Build();

        await using var scope = provider.CreateAsyncScope();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Response.Body = body;

        await pipeline(context);

        return (reachedTheEnd, context.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
    }

    private static ServiceCollection CreateServices(Action onConfigure)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IWebHostEnvironment>(new ProbeEnvironment());
        services.AddMvcCore()
            .ConfigureApplicationPartManager(manager => manager.ApplicationParts.Clear())
            .AddApiExplorer();
        services.AddSwaggerGen(c =>
        {
            onConfigure();
            c.SwaggerDoc("v1", new OpenApiInfo { Title = "probe", Version = "v1" });
        });

        return services;
    }

    private sealed class ProbeEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = typeof(ProbeEnvironment).Assembly.GetName().Name!;
        public string EnvironmentName { get; set; } = "Production";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
