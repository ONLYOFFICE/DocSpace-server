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

global using System.Diagnostics;
global using System.Globalization;
global using System.IO.Compression;
global using System.Net;
global using System.Net.Http.Headers;
global using System.Net.Http.Json;
global using System.Net.Sockets;
global using System.Runtime.CompilerServices;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;

global using ASC.EventBus.Events;
global using ASC.EventBus.Serializers;
global using ASC.Tests.Common.ApiFactories;
global using ASC.Tests.Common.Data;

global using Aspire.Hosting;
global using Aspire.Hosting.ApplicationModel;
global using Aspire.Hosting.Testing;

global using Bogus;
global using Bogus.DataSets;

global using DocSpace.API.SDK.Api.People;
global using DocSpace.API.SDK.Api.Settings;
global using DocSpace.API.SDK.Client;
global using DocSpace.API.SDK.Model;

global using Microsoft.AspNetCore.Cryptography.KeyDerivation;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;

global using RabbitMQ.Client;

global using SocketIOClient;
global using SocketIOClient.Common;
global using SocketIOClient.Exceptions;

global using Xunit;
global using Xunit.Sdk;
global using Xunit.v3;

// Aliased, not imported: Api.Portal has a SettingsApi too.
global using ApiSystemPortalApi = DocSpace.API.SDK.Api.APISystem.PortalApi;
global using ApiSystemSettingsApi = DocSpace.API.SDK.Api.APISystem.SettingsApi;

// Aliased, not imported: the AppHost namespace also has a `Constants` that would collide.
global using AppHostConstants = ASC.AppHost.Configuration.Constants;
global using AppPaths = ASC.AppHost.Configuration.AppPaths;
global using ConnectionStringManager = ASC.AppHost.Configuration.ConnectionStringManager;
global using HostPorts = ASC.AppHost.Configuration.HostPorts;
global using TestArtifacts = ASC.AppHost.Configuration.TestArtifacts;
