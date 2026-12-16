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
/// The warm-up of the singletons leaves the OpenAPI generator alone. Among the generator's singletons is the
/// document provider of the build-time document tool; resolving it runs the generator's configuration.
/// </summary>
public class WarmupServicesOpenApiTests
{
    [Fact]
    public async Task Warmup_OpenApiRegistered_DoesNotConfigureTheGenerator()
    {
        var configured = 0;
        var services = CreateServices(() => configured++);
        await using var provider = services.BuildServiceProvider();

        await new WarmupServicesStartupTask(services, provider).ExecuteAsync(TestContext.Current.CancellationToken);

        configured.Should().Be(0);
    }

    [Fact]
    public async Task Warmup_OpenApiRegistered_StillResolvesTheOtherSingletons()
    {
        var services = CreateServices(() => { });
        services.AddSingleton<WarmupProbe>();
        await using var provider = services.BuildServiceProvider();

        await new WarmupServicesStartupTask(services, provider).ExecuteAsync(TestContext.Current.CancellationToken);

        WarmupProbe.Created.Should().Be(1);
    }

    [Fact]
    public void Generator_ResolvingItsSingletons_RunsTheConfiguration()
    {
        // the behaviour of Swashbuckle the skip rests on: without it the warm-up would have nothing to leave out
        var configured = 0;
        var services = CreateServices(() => configured++);
        using var provider = services.BuildServiceProvider();

        var singletons = services
            .Where(d => d.Lifetime == ServiceLifetime.Singleton && d.ServiceType.Assembly == typeof(SwaggerGenOptions).Assembly)
            .Select(d => d.ServiceType)
            .ToList();

        singletons.Should().NotBeEmpty();
        foreach (var singleton in singletons)
        {
            provider.GetRequiredService(singleton);
        }

        configured.Should().Be(1);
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

    private sealed class WarmupProbe
    {
        public static int Created;

        public WarmupProbe()
        {
            Interlocked.Increment(ref Created);
        }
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
