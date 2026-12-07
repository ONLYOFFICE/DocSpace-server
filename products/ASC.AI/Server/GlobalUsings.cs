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

global using ASC.Api.Core;
global using ASC.Api.Core.Core;
global using ASC.Api.Core.Extensions;
global using ASC.Api.Core.Middleware;
global using ASC.Api.Utils;

global using ASC.AI.Integration;
global using ASC.AI.Integration.Assignments;
global using ASC.AI.Integration.Attachments;
global using ASC.AI.Integration.DocumentAgent;
global using ASC.AI.Integration.Preferences;
global using ASC.AI.Integration.Profiles;
global using ASC.AI.Integration.Prompts;
global using ASC.AI.Integration.ToolPrefs;
global using ASC.AI.Integration.Threads;
global using ASC.AI.Models.ResponseDto;
global using ASC.AI.Models.RequestDto;
global using ASC.AI.Models.RequestDto.Agents;
global using ASC.AI.Models.RequestDto.Assignments;
global using ASC.AI.Models.RequestDto.Attachments;
global using ASC.AI.Models.RequestDto.Byok;
global using ASC.AI.Models.RequestDto.ChatContext;
global using ASC.AI.Models.RequestDto.DocumentAgent;
global using ASC.AI.Models.RequestDto.McpServers;
global using ASC.AI.Models.RequestDto.Messages;
global using ASC.AI.Models.RequestDto.Preferences;
global using ASC.AI.Models.RequestDto.Profiles;
global using ASC.AI.Models.RequestDto.PromptFolders;
global using ASC.AI.Models.RequestDto.Prompts;
global using ASC.AI.Models.RequestDto.Settings;
global using ASC.AI.Models.RequestDto.TextToDocx;
global using ASC.AI.Models.RequestDto.Threads;
global using ASC.AI.Models.RequestDto.ToolPreferences;
global using ASC.AI.Models.RequestDto.Tools;
global using ASC.AI.Models.RequestDto.Vectorization;
global using ASC.AI.Models.RequestDto.WebSearch;
global using ASC.AI.Core.MdTextToDocx;
global using ASC.AI.Core.Resources;
global using ASC.AI.Core.Settings;
global using ASC.AI.Integration.McpServers;
global using ASC.AI.Integration.Messages;
global using ASC.AI.Integration.WebSearch;
global using ASC.AI.Migration;
global using ASC.AI.Service;
global using ASC.AI.Tools.Core;
global using ASC.Core;
global using ASC.Core.Common.AI;

global using ASC.Common;
global using ASC.Common.Log;
global using ASC.Common.Threading.DistributedLock.Abstractions;
global using ASC.Common.Web;
global using ASC.Core.Billing;
global using ASC.Core.Common;
global using ASC.Core.Common.EF;
global using ASC.Core.Common.EF.Model;
global using ASC.Core.Common.EF.Model.Ai;
global using ASC.Core.Common.EF.Model.Ai.Legacy;
global using ASC.Core.Common.Settings;
global using ASC.Core.Notify.Socket;
global using ASC.Core.Tenants;
global using ASC.Core.Users;
global using ASC.Files.Core;
global using ASC.Files.Core.ExternalDatabase;
global using ASC.Files.Core.Helpers;
global using ASC.Files.Core.Text;
global using ASC.Files.Core.ApiModels;
global using ASC.Files.Core.ApiModels.RequestDto;
global using ASC.Files.Core.ApiModels.ResponseDto;
global using ASC.Files.Core.Core;
global using ASC.Files.Core.Core.AI;
global using ASC.Files.Core.EF;
global using ASC.Files.Core.VirtualRooms;
global using ASC.Files.Core.Vectorization;
global using ASC.Files.Core.Vectorization.Settings;
global using ASC.Files.Core.Resources;
global using ASC.Files.Core.Security;
global using ASC.Files.Core.Utils;
global using ASC.MessagingSystem.Core;
global using ASC.MessagingSystem.EF.Model;
global using ASC.Security.Cryptography;
global using ASC.Web.Core.Files;
global using ASC.Web.Api.Models;
global using ASC.Web.Api.Routing;
global using ASC.Web.Files.Classes;
global using ASC.Web.Files.Helpers;
global using ASC.Web.Files.Services.WCFService;
global using ASC.Web.Files.Services.WCFService.FileOperations;
global using ASC.Webhooks.Core;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.AspNetCore.Mvc.ModelBinding;
global using Microsoft.AspNetCore.RateLimiting;
global using Microsoft.Extensions.AI;

global using System.ComponentModel;
global using System.ComponentModel.DataAnnotations;
global using System.Diagnostics;
global using System.Globalization;
global using System.Net;
global using System.Net.Http.Headers;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Threading.Channels;
global using System.Security;

global using Swashbuckle.AspNetCore.Annotations;

global using Riok.Mapperly.Abstractions;

global using ZiggyCreatures.Caching.Fusion;

global using DisplayUserSettingsHelper = ASC.Web.Core.Users.DisplayUserSettingsHelper;
global using DocumentBuilderFormFiller = ASC.Files.Core.Services.DocumentBuilderService.DocumentBuilderFormFiller;
global using FileSharing = ASC.Web.Files.Utils.FileSharing;
global using FormRole = ASC.Files.Core.Core.Entries.FormRole;
global using SecurityContext = ASC.Core.SecurityContext;
