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

using ASC.Data.Backup.Extensions;
using ASC.Data.Backup.Worker.Extensions;
using ASC.Files.Extensions;
using ASC.Files.Worker.Extensions;
using ASC.Identity.Extensions;
using ASC.Notify.Extensions;
using ASC.People.Extensions;
using ASC.Studio.Notify.Extensions;
using ASC.TelegramService.Extensions;
using ASC.Web.Api.Extensions;
using ASC.Web.Studio.Extensions;

namespace ASC.Monolith;

/// <summary>One DocSpace service, or a part of one, that this host can run, and the role it belongs to.</summary>
/// <param name="Role">The role of <see cref="HostRoles"/> that runs it; null for a module only the whole Monolith runs.</param>
/// <param name="Startup">A type of the assembly with the controllers of the module.</param>
public sealed record HostModule(string Role, Type Startup, Action<IServiceCollection, IConfiguration> AddServices)
{
    public Action<IApplicationBuilder, IConfiguration> UseMiddleware { get; private init; }

    public Func<IEventBus, Task> SubscribeEvents { get; private init; }

    /// <summary>In bytes; null leaves the limit of Kestrel.</summary>
    public long? MaxRequestBodySize { get; private init; }

    /// <summary>In the order they are registered.</summary>
    public static readonly IReadOnlyList<HostModule> All =
    [
        new(HostRoles.Api, typeof(ASC.Web.Api.Startup), (services, configuration) => services.AddWebApiServices(configuration))
        {
            UseMiddleware = (app, _) => app.UseWebApiMiddleware()
        },
        new(HostRoles.Api, typeof(ASC.Web.Studio.Startup), (services, _) => services.AddWebStudioHttpServices())
        {
            UseMiddleware = (app, configuration) => app.UseWebStudioMiddleware(configuration)
        },
        new(HostRoles.Worker, typeof(ASC.Web.Studio.Startup), (services, configuration) => services.AddWebStudioBackgroundServices(configuration))
        {
            SubscribeEvents = eventBus => eventBus.SubscribeWebStudioEvents()
        },
        new(HostRoles.Socket, typeof(ASC.Web.Studio.Startup), (services, _) => services.AddWebStudioSocketServices()),
        new(HostRoles.Files, typeof(ASC.Files.Startup), (services, configuration) => services.AddFilesServerServices(configuration))
        {
            UseMiddleware = (app, _) => app.UseFilesServerMiddleware(),
            MaxRequestBodySize = 100 * 1024 * 1024
        },
        new(HostRoles.FilesWorker, typeof(ASC.Files.Worker.Startup), (services, configuration) => services.AddFilesWorkerServices(configuration))
        {
            SubscribeEvents = eventBus => eventBus.SubscribeFilesWorkerEvents()
        },
        new(HostRoles.Api, typeof(ASC.People.Startup), (services, configuration) => services.AddPeopleServices(configuration)),
        new(HostRoles.Api, typeof(ASC.AI.Startup), (services, _) => services.AddAiServerServices()),
        new(HostRoles.FilesWorker, typeof(ASC.AI.Worker.Startup), (services, configuration) => services.AddAiWorkerServices(configuration))
        {
            SubscribeEvents = eventBus => eventBus.SubscribeAiWorkerEvents()
        },
        new(HostRoles.Api, typeof(ASC.Data.Backup.Startup), (services, _) => services.AddBackupServices())
        {
            UseMiddleware = (app, _) => app.UseBackupMiddleware(),
            MaxRequestBodySize = 1024 * 1024 * 1024
        },
        new(HostRoles.BackupWorker, typeof(ASC.Data.Backup.Worker.Startup), (services, configuration) => services.AddBackupWorkerServices(configuration))
        {
            SubscribeEvents = eventBus => eventBus.SubscribeBackupWorkerEvents()
        },
        new(HostRoles.Worker, typeof(ASC.Notify.Startup), (services, configuration) => services.AddNotifyServices(configuration))
        {
            SubscribeEvents = eventBus => eventBus.SubscribeNotifyEvents()
        },
        new(HostRoles.Worker, typeof(ASC.Studio.Notify.Startup), (services, configuration) => services.AddStudioNotifyServices(configuration))
        {
            SubscribeEvents = eventBus => eventBus.SubscribeStudioNotifyEvents()
        },
        new(HostRoles.Worker, typeof(ASC.TelegramService.Startup), (services, configuration) => services.AddTelegramServices(configuration)),
        new(HostRoles.Worker, typeof(ASC.ClearEvents.Startup), (services, configuration) => services.AddClearEventsServices(configuration)),
        // No role: a cluster runs the ASC.ApiSystem service itself, whose Startup has its own filters, CORS and JSON options.
        new(null, typeof(ASC.ApiSystem.Startup), (services, _) => services.AddApiSystemAuthServices()),
        new(HostRoles.Identity, typeof(ASC.Identity.Startup), (services, configuration) => services.AddIdentityServices(configuration))
    ];
}
