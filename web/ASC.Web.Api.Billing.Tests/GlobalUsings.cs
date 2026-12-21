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


extern alias ASCWebApi;

global using System.Buffers.Text;
global using System.Collections.Concurrent;
global using System.Collections.Specialized;
global using System.Globalization;
global using System.Net;
global using System.Net.Http.Headers;
global using System.Reflection;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Nodes;
global using System.Text.RegularExpressions;
global using System.Web;

global using ASC.AppHost.Configuration;
global using ASC.Tests.Common.ApiFactories;
global using ASC.Tests.Common.Data;
global using ASC.Web.Api.Billing.Tests.ApiFactories;

global using DocSpace.API.SDK.Api.People;
global using DocSpace.API.SDK.Api.Settings;
global using DocSpace.API.SDK.Client;
global using DocSpace.API.SDK.Model;

global using FluentAssertions;

global using Medallion.Threading.Redis;

global using Microsoft.Extensions.Caching.StackExchangeRedis;

global using StackExchange.Redis;

global using WireMock;
global using WireMock.Matchers;
global using WireMock.RequestBuilders;
global using WireMock.ResponseBuilders;
global using WireMock.Server;
global using WireMock.Settings;
global using WireMock.Types;
global using WireMock.Util;

global using Xunit;

global using ZiggyCreatures.Caching.Fusion;
global using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

global using AuditTrailDataApi = DocSpace.API.SDK.Api.Security.AuditTrailDataApi;
global using CSPApi = DocSpace.API.SDK.Api.Security.CSPApi;
global using FileShare = DocSpace.API.SDK.Model.FileShare;
global using FilesOperationsApi = DocSpace.API.SDK.Api.Files.OperationsApi;
global using HttpMethodAttribute = Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute;
global using PaymentApi = DocSpace.API.SDK.Api.Portal.PaymentApi;
global using PaymentController = ASCWebApi::ASC.Web.Api.Controllers.PaymentController;
global using PortalQuotaApi = DocSpace.API.SDK.Api.Portal.QuotaApi;
global using PortalUsersApi = DocSpace.API.SDK.Api.Portal.UsersApi;
global using PrivacyRoomApi = DocSpace.API.SDK.Api.Rooms.PrivacyRoomApi;
global using RoomsApi = DocSpace.API.SDK.Api.Rooms.RoomsApi;
global using Task = System.Threading.Tasks.Task;
global using User = ASC.Tests.Common.Data.User;
