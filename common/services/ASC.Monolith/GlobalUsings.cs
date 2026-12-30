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

global using System.Text;

global using ASC.AI.Extensions;
global using ASC.AI.Worker.Extensions;
global using ASC.Api.Core;
global using ASC.Api.Core.Extensions;
global using ASC.ApiSystem.Extensions;
global using ASC.ClearEvents.Extensions;
global using ASC.Data.Backup.Extension;
global using ASC.Data.Backup.Extensions;
global using ASC.Data.Backup.Worker.Extension;
global using ASC.Data.Backup.Worker.Extensions;
global using ASC.Data.Storage;
global using ASC.EventBus.Abstractions;
global using ASC.EventBus.InMemory;
global using ASC.Files.Extension;
global using ASC.Files.Extensions;
global using ASC.Files.Worker.Extension;
global using ASC.Files.Worker.Extensions;
global using ASC.Identity.Extensions;
global using ASC.Monolith;
global using ASC.Notify.Extension;
global using ASC.Notify.Extensions;
global using ASC.People.Extensions;
global using ASC.Socket.Server;
global using ASC.Studio.Notify.Extensions;
global using ASC.TelegramService.Extension;
global using ASC.TelegramService.Extensions;
global using ASC.Web.Api.Extensions;
global using ASC.Web.Files.Utils;
global using ASC.Web.Studio.Extensions;
global using ASC.Webhooks.Extension;

global using Autofac;

global using Microsoft.AspNetCore.Http.Features;
global using Microsoft.AspNetCore.Mvc.ApplicationParts;
global using Microsoft.Extensions.Configuration.Json;
global using Microsoft.Extensions.Hosting.WindowsServices;

global using NLog;

global using Startup = ASC.Monolith.Startup;
