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

extern alias ASCFiles;
extern alias ASCFilesService;
extern alias ASCPeople;
extern alias ASCWebApi;

global using System.Data.Common;
global using System.Diagnostics;
global using System.Formats.Tar;
global using System.Globalization;
global using System.IO.Compression;
global using System.Net;
global using System.Net.Http.Headers;
global using System.Net.Http.Json;
global using System.Security.Cryptography;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using System.Text.RegularExpressions;
global using System.Web;

global using ASC.Files.Core.Text;
global using ASC.Files.Tests.ApiFactories;
global using ASC.Files.Tests.Data;
global using ASC.Files.Tests.Tests._03_Rooms;
global using ASC.Files.Tests.Tests._06_Operations.Statuses;
global using ASC.Tests.Common.ApiFactories;
global using ASC.Tests.Common.Data;
global using ASC.Tests.Common.Ordering;

global using DocSpace.API.SDK.Api.Authentication;
global using DocSpace.API.SDK.Api.Files;
global using DocSpace.API.SDK.Api.People;
global using DocSpace.API.SDK.Api.Portal;
global using DocSpace.API.SDK.Api.Rooms;
global using DocSpace.API.SDK.Api.Settings;
global using DocSpace.API.SDK.Client;
global using DocSpace.API.SDK.Model;

global using FluentAssertions;
global using FluentAssertions.Execution;

global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Migrations.Operations;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging.Abstractions;

global using SocketIOClient.Exceptions;

global using Xunit;

global using AccountLinkContext = ASC.Core.Common.EF.Context.AccountLinkContext;
global using AccountLinks = ASC.Core.Common.EF.Model.AccountLinks;
global using AiIntegrationContext = ASC.AI.Integration.Database.AiIntegrationContext;
global using ApiDateTime = DocSpace.API.SDK.Model.ApiDateTime;
global using BuiltinFormsDbOptions = ASC.Files.Core.ExternalDatabase.BuiltinFormsDbOptions;
global using CoreConstants = ASC.Core.Users.Constants;
global using CoreEmployeeStatus = ASC.Core.Users.EmployeeStatus;
global using CoreExternalDatabaseType = ASC.FederatedLogin.DatabaseProviders.ExternalDatabaseType;
global using CoreFileEntryType = ASC.Files.Core.FileEntryType;
global using CoreFileShare = ASC.Files.Core.Security.FileShare;
global using CoreFolderType = ASC.Files.Core.FolderType;
global using CoreMetadataFieldType = ASC.Files.Core.MetadataFieldType;
global using CoreSubjectType = ASC.Files.Core.Security.SubjectType;
global using CoreVectorizationStatus = ASC.Files.Core.EF.VectorizationStatus;
global using CoreWebhookTrigger = ASC.Webhooks.Core.WebhookTrigger;
global using CreateFolder = DocSpace.API.SDK.Model.CreateFolderRequest;
global using CreateRoomRequestDto = DocSpace.API.SDK.Model.CreateRoomRequestDto;
global using DbColumnDefinition = ASC.Files.Core.ExternalDatabase.DbColumnDefinition;
global using DbColumnType = ASC.Files.Core.ExternalDatabase.DbColumnType;
global using DbFileKeys = ASC.Files.Core.EF.DbFileKeys;
global using DbFilesMetadataValue = ASC.Files.Core.EF.DbFilesMetadataValue;
global using DbFilesSecurity = ASC.Files.Core.EF.DbFilesSecurity;
global using DbFilesTag = ASC.Files.Core.EF.DbFilesTag;
global using DbFilesTagLink = ASC.Files.Core.EF.DbFilesTagLink;
global using DbFilesThirdpartyAccount = ASC.Files.Core.EF.DbFilesThirdpartyAccount;
global using DbFileVectorization = ASC.Files.Core.EF.DbFileVectorization;
global using DbFormsMetadataSearch = ASC.Files.Core.DbFormsMetadataSearch;
global using DbProfile = ASC.AI.Integration.Database.Models.DbProfile;
global using DistributedLockException = ASC.Common.Threading.DistributedLock.Common.DistributedLockException;
global using ExternalDatabaseClient = ASC.Files.Core.ExternalDatabase.ExternalDatabaseClient;
global using ExternalShareRequestParam = DocSpace.API.SDK.Model.ExternalShareRequestParam;
global using FileLinkRequest = DocSpace.API.SDK.Model.FileLinkRequest;
global using FileOperationDto = DocSpace.API.SDK.Model.FileOperationDto;
global using FilesDbContext = ASC.Files.Core.EF.FilesDbContext;
global using FileShare = DocSpace.API.SDK.Model.FileShare;
global using FolderType = DocSpace.API.SDK.Model.FolderType;
global using FormEditorFieldRenames = ASC.Files.Core.FormEditorFieldRenames;
global using FormFieldMatcher = ASC.Files.Core.Helpers.FormFieldMatcher;
global using FormFieldRename = ASC.Files.Core.FormFieldRename;
global using FormFillingProperties = ASC.Files.Core.FormFillingProperties<int>;
global using FormFillingReportBuilder = ASC.Files.Core.Services.DocumentBuilderService.FormFillingReportBuilder;
global using FormFillingReportCreator = ASC.Files.Core.Helpers.FormFillingReportCreator;
global using FormMetadata = ASC.Files.Core.Services.OFormService.FormMetadata;
global using FormVersionLink = ASC.Files.Core.FormVersionLink;
global using HashHelper = ASC.FederatedLogin.Helpers.HashHelper;
global using InstanceCrypto = ASC.Security.Cryptography.InstanceCrypto;
global using LinkType = DocSpace.API.SDK.Model.LinkType;
global using LockStatus = ASC.Common.Threading.DistributedLock.Common.LockStatus;
global using MachinePseudoKeys = ASC.Security.Cryptography.MachinePseudoKeys;
global using MessagesContext = ASC.MessagingSystem.EF.Context.MessagesContext;
global using MetadataCascadeResolver = ASC.Files.Core.MetadataCascadeResolver;
global using MetadataField = ASC.Files.Core.MetadataField;
global using MetadataFieldOption = ASC.Files.Core.MetadataFieldOption;
global using MetadataFieldType = DocSpace.API.SDK.Model.MetadataFieldType;
global using MetadataFilterCondition = ASC.Files.Core.MetadataFilterCondition;
global using MetadataFilterHelper = ASC.Files.Core.MetadataFilterHelper;
global using MetadataSearchQuery = ASC.Web.Files.Core.Search.MetadataSearchQuery;
global using MetadataService = ASC.Files.Core.MetadataService;
global using MetadataValue = ASC.Files.Core.MetadataValue;
global using NotifyItemIntegrationEvent = ASC.Common.IntegrationEvents.Events.NotifyItemIntegrationEvent;
global using PrefixedStream = ASC.Web.Files.Core.PrefixedStream;
global using RoomType = DocSpace.API.SDK.Model.RoomType;
global using SkillFrontmatter = ASC.Files.Core.Core.AI.SkillFrontmatter;
global using SkillFrontmatterError = ASC.Files.Core.Core.AI.SkillFrontmatterError;
global using TagType = ASC.Files.Core.TagType;
global using Task = System.Threading.Tasks.Task;
global using UrlShortenerDbContext = ASC.Core.Common.EF.Context.UrlShortenerDbContext;
global using User = ASC.Tests.Common.Data.User;
global using UserDbContext = ASC.Core.Common.EF.UserDbContext;
global using UserDisabledIntegrationEvent = ASC.Core.Users.UserDisabledIntegrationEvent;
global using WebhooksDbContext = ASC.Webhooks.Core.EF.Context.WebhooksDbContext;
