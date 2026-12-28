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

extern alias ASCAi;

global using System.Collections.Concurrent;
global using System.Diagnostics;
global using System.Globalization;
global using System.Net;
global using System.Net.Http.Json;
global using System.Text;
global using System.Text.Json;

global using ASC.AI.Integration.Profiles;
global using ASC.AI.Integration.ToolPrefs;
global using ASC.AI.Tests.ApiFactories;
global using ASC.Core.Common.EF.Model.Ai.Legacy;
global using ASC.ElasticSearch.VectorData;
global using ASC.Tests.Common.ApiFactories;
global using ASC.Tests.Common.Data;
global using ASC.Tests.Common.Ordering;

global using DocSpace.API.SDK.Api.People;
global using DocSpace.API.SDK.Client;
global using DocSpace.API.SDK.Model;

global using FluentAssertions;

global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.Logging.Abstractions;

global using WireMock;
global using WireMock.Matchers;
global using WireMock.RequestBuilders;
global using WireMock.ResponseBuilders;
global using WireMock.Server;
global using WireMock.Types;
global using WireMock.Util;

global using Xunit;

global using AgentsMigrationDto = ASCAi::ASC.AI.Models.ResponseDto.AgentsMigrationDto;
// The public AI surface (/api/2.0/ai, the Node chat service). Aliased: several names clash with other SDK areas.
global using AiAssignmentsApi = DocSpace.API.SDK.Api.AI.AssignmentsApi;
global using AiChatApi = DocSpace.API.SDK.Api.AI.AIApi;
global using AiContextApi = DocSpace.API.SDK.Api.AI.ContextApi;
global using AiExportApi = DocSpace.API.SDK.Api.AI.ExportApi;
global using AIFunctionArguments = Microsoft.Extensions.AI.AIFunctionArguments;
global using AIFunctionFactory = Microsoft.Extensions.AI.AIFunctionFactory;
global using AIFunctionFactoryOptions = Microsoft.Extensions.AI.AIFunctionFactoryOptions;
global using AiMessageContent = DocSpace.API.SDK.Model.AiThreadMessageLikeContent;
global using AiMessageContentBlock = DocSpace.API.SDK.Model.AiThreadMessageLikeContentAnyOfInner;
global using AiPreferencesApi = DocSpace.API.SDK.Api.AI.PreferencesApi;
global using AiProfilesApi = DocSpace.API.SDK.Api.AI.ProfilesApi;
global using AiPromptsApi = DocSpace.API.SDK.Api.AI.PromptsApi;
global using AiSettingsApi = DocSpace.API.SDK.Api.AI.SettingsApi;
global using AiThreadsApi = DocSpace.API.SDK.Api.AI.ThreadsApi;
global using AiToolsApi = DocSpace.API.SDK.Api.AI.ToolsApi;
global using AppHostConstants = ASC.AppHost.Configuration.Constants;
global using ChatContextDto = ASCAi::ASC.AI.Models.ResponseDto.ChatContextDto;
global using Chunk = ASC.Files.Core.Vectorization.Data.Chunk;
global using CommonSettingsApi = DocSpace.API.SDK.Api.Settings.CommonSettingsApi;
global using ConfigurationExtension = ASC.Common.Utils.ConfigurationExtension;
global using CreateProfileRequestDto = ASCAi::ASC.AI.Models.RequestDto.Profiles.CreateProfileRequestDto;
global using CreateProfilesRequestDto = ASCAi::ASC.AI.Models.RequestDto.Profiles.CreateProfilesRequestDto;
global using CreateRoomRequestDto = DocSpace.API.SDK.Model.CreateRoomRequestDto;
global using DocumentAgentReasoning = ASC.AI.Integration.DocumentAgent.DocumentAgentReasoning;
global using DocumentAgentSettingsDto = ASCAi::ASC.AI.Models.ResponseDto.DocumentAgentSettingsDto;
global using ElasticClient = ASC.ElasticSearch.Client;
global using ElasticSettings = ASC.ElasticSearch.Service.Settings;
// The SDK enum, not ASC.Core.Users: invites go through the typed SDK client (Invitations helper).
global using EmployeeType = DocSpace.API.SDK.Model.EmployeeType;
global using FileIndexAction = ASC.Files.Core.IntegrationEvents.Events.FileIndexAction;
global using FileIndexIntegrationEvent = ASC.Files.Core.IntegrationEvents.Events.FileIndexIntegrationEvent;
global using FilesApi = DocSpace.API.SDK.Api.Files.FilesApi;
global using FileShare = DocSpace.API.SDK.Model.FileShare;
global using FilesQuotaApi = DocSpace.API.SDK.Api.Files.QuotaApi;
global using FolderIndexAction = ASC.Files.Core.IntegrationEvents.Events.FolderIndexAction;
global using FolderIndexIntegrationEvent = ASC.Files.Core.IntegrationEvents.Events.FolderIndexIntegrationEvent;
global using FoldersApi = DocSpace.API.SDK.Api.Files.FoldersApi;
global using FormSchemaFormatter = ASCAi::ASC.AI.Tools.Core.FormSchemaFormatter;
global using HostPorts = ASC.AppHost.Configuration.HostPorts;
global using KnowledgeChunk = ASC.Files.Core.Vectorization.KnowledgeChunk;
global using KnowledgeSearchResult = ASC.AI.Core.Knowledge.KnowledgeSearchResult;
global using LegacyProviderMapper = ASC.AI.Migration.LegacyProviderMapper;
global using McpServerDto = ASCAi::ASC.AI.Models.ResponseDto.McpServerDto;
global using MessageDto = ASCAi::ASC.AI.Models.ResponseDto.MessageDto;
global using MessagesPageDto = ASCAi::ASC.AI.Models.ResponseDto.MessagesPageDto;
global using OpenSearchClient = OpenSearch.Client.OpenSearchClient;
global using OperationsApi = DocSpace.API.SDK.Api.Files.OperationsApi;
global using PreferencesDto = ASCAi::ASC.AI.Models.ResponseDto.PreferencesDto;
global using ProfileDto = ASCAi::ASC.AI.Models.ResponseDto.ProfileDto;
global using PromptDto = ASCAi::ASC.AI.Models.ResponseDto.PromptDto;
global using PromptFolderDto = ASCAi::ASC.AI.Models.ResponseDto.PromptFolderDto;
global using RoomsApi = DocSpace.API.SDK.Api.Rooms.RoomsApi;
global using RoomType = DocSpace.API.SDK.Model.RoomType;
global using SettingsQuotaApi = DocSpace.API.SDK.Api.Settings.QuotaApi;
global using SharingApi = DocSpace.API.SDK.Api.Files.SharingApi;
global using Task = System.Threading.Tasks.Task;
global using ThreadDto = ASCAi::ASC.AI.Models.ResponseDto.ThreadDto;
global using ThreadsPageDto = ASCAi::ASC.AI.Models.ResponseDto.ThreadsPageDto;
global using UpdateDocumentAgentSettingsRequestDto = ASCAi::ASC.AI.Models.RequestDto.DocumentAgent.UpdateDocumentAgentSettingsRequestDto;
global using UpdateProfileBody = ASCAi::ASC.AI.Models.RequestDto.Profiles.UpdateProfileBody;
global using User = ASC.Tests.Common.Data.User;
global using WebsiteChunk = ASC.Files.Core.Vectorization.WebsiteChunk;
