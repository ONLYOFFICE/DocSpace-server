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
/// The router serves ASC.ApiSystem under `/apisystem` and strips the prefix, and the published paths carry it. The
/// service itself has to answer both forms of a path, for a client that calls it directly. The first step of its real
/// <c>Startup.Configure</c> runs here in front of the real routing.
/// </summary>
public class ApiSystemPathBaseTests
{
    [Theory]
    [InlineData("/apisystem/portal/get", "/apisystem")]
    [InlineData("/ApiSystem/portal/get", "/ApiSystem")]
    [InlineData("/portal/get", "")]
    public async Task Configure_PathWithOrWithoutThePrefix_ReachesTheSameEndpoint(string path, string pathBase)
    {
        var response = await SendAsync(path);

        response.StatusCode.Should().Be(StatusCodes.Status200OK);
        response.Body.Should().Be($"{pathBase}|/portal/get");
    }

    [Theory]
    [InlineData("/apisystems/portal/get")]
    [InlineData("/apisystem/apisystem/portal/get")]
    public async Task Configure_AnotherPrefix_IsNotStripped(string path)
    {
        var response = await SendAsync(path);

        response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }

    private static async Task<(int StatusCode, string Body)> SendAsync(string path)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRouting();
        services.AddSingleton(new DiagnosticListener(nameof(ApiSystemPathBaseTests)));
        await using var provider = services.BuildServiceProvider();

        var app = new ApplicationBuilder(provider);
        app.Use(FirstStepOfTheService(provider));
        app.UseRouting();
        app.UseEndpoints(endpoints => endpoints.MapGet("/portal/get", context =>
            context.Response.WriteAsync($"{context.Request.PathBase}|{context.Request.Path}")));
        var pipeline = app.Build();

        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Response.Body = body;

        await pipeline(context);

        return (context.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()));
    }

    /// <summary>
    /// The later steps need the services of the whole host, so <c>Configure</c> is stopped at the second one.
    /// </summary>
    private static Func<RequestDelegate, RequestDelegate> FirstStepOfTheService(IServiceProvider provider)
    {
        var builder = new FirstStepBuilder(provider);
        var startup = new ApiSystemStartup(new ConfigurationBuilder().Build(), null);

        var configure = () => startup.Configure(builder, null);

        configure.Should().Throw<SecondStepException>();

        return builder.First!;
    }

    private sealed class SecondStepException : Exception;

    private sealed class FirstStepBuilder(IServiceProvider provider) : IApplicationBuilder
    {
        public Func<RequestDelegate, RequestDelegate>? First { get; private set; }

        public IServiceProvider ApplicationServices { get; set; } = provider;

        public IFeatureCollection ServerFeatures { get; } = new FeatureCollection();

        public IDictionary<string, object?> Properties { get; } = new Dictionary<string, object?>();

        public IApplicationBuilder Use(Func<RequestDelegate, RequestDelegate> middleware)
        {
            if (First != null)
            {
                throw new SecondStepException();
            }

            First = middleware;

            return this;
        }

        public IApplicationBuilder New() => throw new NotSupportedException();

        public RequestDelegate Build() => throw new NotSupportedException();
    }
}
