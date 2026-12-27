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

using ASC.EventBus.InMemory;
using ASC.Monolith;

using Startup = ASC.Monolith.Startup;

Console.Title = AppName;

var options = new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null
};

var builder = WebApplication.CreateBuilder(options);

// Load ALL configuration files from all services
builder.Configuration
    .AddDefaultConfiguration(builder.Environment)
    .AddFilesConfiguration(builder.Environment)
    .AddFilesServiceConfiguration(builder.Environment)
    .AddBackupConfiguration(builder.Environment)
    .AddBackupWorkerConfiguration(builder.Environment)
    .AddNotifyConfiguration(builder.Environment)
    .AddStudioNotifyConfiguration(builder.Environment)
    .AddWebStudioConfiguration()
    .AddTelegramConfiguration(builder.Environment)
    .AddApiSystemConfiguration(builder.Environment)
    .AddAiConfiguration(builder.Environment)
    .AddAiServiceConfiguration(builder.Environment)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

var logger = LogManager.Setup()
    .SetupExtensions(s =>
    {
        s.RegisterLayoutRenderer("application-context", _ => AppName);
    })
    .LoadConfiguration(builder.Configuration, builder.Environment)
    .GetLogger("ASC.Monolith");

try
{
    logger.Info("Configuring monolith host ({applicationContext})...", AppName);

    var roles = HostRoles.Read(builder.Configuration);
    AppName = roles.Name;

    builder.Host.ConfigureDefault();

    // The largest limit of the modules of the host: 1 GB with the backup one
    var maxRequestBodySize = roles.Modules.Max(module => module.MaxRequestBodySize);

    builder.WebHost.ConfigureDefaultKestrel((_, serverOptions) =>
    {
        if (maxRequestBodySize == null)
        {
            return;
        }

        serverOptions.Limits.MaxRequestBodySize = maxRequestBodySize;
        serverOptions.Limits.MaxRequestBufferSize = 100 * 1024 * 1024;
        serverOptions.Limits.MinRequestBodyDataRate = null;
        serverOptions.Limits.MinResponseDataRate = null;
    });

    var startup = new Startup(builder.Configuration, roles);

    await startup.ConfigureServices(builder);

    builder.Host.ConfigureContainer<ContainerBuilder>(startup.ConfigureContainer);

    var app = builder.Build();

    var sp = ((IApplicationBuilder)app).ApplicationServices;

    if (roles.Runs(HostRoles.Files) || roles.Runs(HostRoles.FilesWorker))
    {
        // Initialize FileTrackerHelper (from Files service)
        sp.GetRequiredService<FileTrackerHelper>().Subscribe();
    }

    // Configure middleware pipeline
    startup.Configure(app, app.Environment);

    // Subscribe the event bus handlers of the host's services
    await Startup.SubscribeEventHandlers(sp, roles);

    if (!roles.IsWhole && sp.GetRequiredService<IEventBus>() is EventBusInMemory)
    {
        logger.Warn("The host runs a part of the services ({applicationContext}) without a message broker: the events do not reach the other hosts.", AppName);
    }

    logger.Info("Starting monolith host ({applicationContext})...", AppName);
    await app.RunWithTasksAsync();
}
catch (Exception ex)
{
    logger?.Error(ex, "Monolith terminated unexpectedly ({applicationContext})!", AppName);

    throw;
}
finally
{
    // Ensure to flush and stop internal timers/threads before application-exit (Avoid segmentation fault on Linux)
    LogManager.Shutdown();
}

public partial class Program
{
    public static string AppName { get; private set; } = "Monolith";
}
