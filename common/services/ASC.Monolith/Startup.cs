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

namespace ASC.Monolith;

/// <summary>
/// Combined startup that merges the DocSpace .NET services into a single process: all of them, or those of the roles in
/// <see cref="HostRoles.ConfigurationKey"/>. Inherits BaseStartup for API services and delegates module registrations to
/// shared extension methods, listed in <see cref="HostModule.All"/>.
/// </summary>
public class Startup : BaseStartup
{
    private readonly HostRoles _roles;

    public Startup(IConfiguration configuration, HostRoles roles) : base(configuration)
    {
        _roles = roles;

        if (configuration.GetSection("RabbitMQ").GetChildren().Any() &&
            string.IsNullOrEmpty(configuration["RabbitMQ:ClientProvidedName"]))
        {
            configuration["RabbitMQ:ClientProvidedName"] = roles.Name;
        }

        if (!roles.IsWhole && string.IsNullOrEmpty(configuration["core:eventBus:subscriptionClientName"]))
        {
            configuration["core:eventBus:subscriptionClientName"] = roles.DefaultQueueName;
        }
    }

    public override async Task ConfigureServices(WebApplicationBuilder builder)
    {
        var services = builder.Services;

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        services.AddMemoryCache();

        // === BaseStartup: core DI, auth, rate limiting, health checks, etc. ===
        await base.ConfigureServices(builder);

        // === Service registrations (shared with standalone services) ===
        foreach (var module in _roles.Modules)
        {
            module.AddServices(services, _configuration);
        }

        if (_roles.IsWhole)
        {
            services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = HostRoles.WholeHostRequestBodySize);
        }

        // === Controllers ===
        services.AddControllers().ConfigureApplicationPartManager(manager => SelectControllers(manager, _roles));
    }

    /// <summary>
    /// Leaves the controllers of the modules the host runs. MVC finds those of every referenced assembly by itself, so the
    /// others have to be taken away.
    /// </summary>
    public static void SelectControllers(ApplicationPartManager manager, HostRoles roles)
    {
        var assemblies = roles.Modules.Select(module => module.Startup.Assembly).Distinct().ToList();
        var others = HostModule.All.Select(module => module.Startup.Assembly).Except(assemblies)
            .Select(assembly => assembly.GetName().Name).ToHashSet();

        foreach (var part in manager.ApplicationParts.Where(part => others.Contains(part.Name)).ToList())
        {
            manager.ApplicationParts.Remove(part);
        }

        foreach (var assembly in assemblies.Where(assembly => !manager.ApplicationParts.OfType<AssemblyPart>().Any(part => part.Assembly == assembly)))
        {
            manager.ApplicationParts.Add(new AssemblyPart(assembly));
        }
    }

    public override void Configure(IApplicationBuilder app, IWebHostEnvironment env)
    {
        if (_roles.Runs(HostRoles.Socket))
        {
            // Before every other step: a socket runs here once they have all let its request through and returned.
            app.UseSocketIoSessions();
        }

        if (_roles.IsWhole)
        {
            // The controllers of ASC.ApiSystem run here too, and their published paths and the SDKs carry the prefix that
            // the router strips. A client that calls this host directly may keep it; a path without it works as before.
            // The other places that hold the prefix are listed at JoinSettings.PathPrefixes in ASC.Api.Documentation.
            app.UsePathBase("/apisystem");
        }

        base.Configure(app, env);

        foreach (var module in _roles.Modules)
        {
            module.UseMiddleware?.Invoke(app, _configuration);
        }

        // --- Endpoints ---
        app.UseEndpoints(endpoints =>
        {
            // The files of every storage module, as Web.Studio serves them; Files alone serves only its templates
            if (_roles.Runs(HostRoles.Api))
            {
                endpoints.InitializeHttpHandlers();
            }
            else if (_roles.Runs(HostRoles.Files))
            {
                endpoints.InitializeHttpHandlers("files_template");
            }

            if (_roles.Runs(HostRoles.Socket))
            {
                endpoints.MapDocSpaceSocket();
            }
        });
    }

    /// <summary>
    /// Subscribe the event bus handlers of the modules the host runs.
    /// Must be called after app.Build() since it requires IEventBus from DI.
    /// </summary>
    public static async Task SubscribeEventHandlers(IServiceProvider serviceProvider, HostRoles roles)
    {
        var eventBus = serviceProvider.GetRequiredService<IEventBus>();

        await Task.WhenAll(roles.Modules.Where(module => module.SubscribeEvents != null).Select(module => module.SubscribeEvents(eventBus)));
    }
}
