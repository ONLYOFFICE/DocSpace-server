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

global using System.Buffers.Binary;
global using System.Collections.Concurrent;
global using System.Collections.Frozen;
global using System.Collections.Specialized;
global using System.ComponentModel.DataAnnotations;
global using System.Data.Common;
global using System.Diagnostics;
global using System.Formats.Tar;
global using System.Globalization;
global using System.IdentityModel.Tokens.Jwt;
global using System.IO.Compression;
global using System.Net;
global using System.Net.NetworkInformation;
global using System.Net.Security;
global using System.Net.Sockets;
global using System.Net.WebSockets;
global using System.Reflection;
global using System.Runtime.CompilerServices;
global using System.Runtime.ExceptionServices;
global using System.Security.Authentication;
global using System.Security.Cryptography;
global using System.Security.Cryptography.X509Certificates;
global using System.Text;
global using System.Text.Json;
global using System.Text.Json.Nodes;
global using System.Text.RegularExpressions;
global using System.Threading.Channels;
global using System.Web;
global using System.Xml.Linq;

global using ASC.AI.Core.WebSearch;
global using ASC.AI.Worker.Extensions;
global using ASC.AnyDoc;
global using ASC.Api.Core.Auth;
global using ASC.Api.Core.Core;
global using ASC.Api.Core.Cors.Enums;
global using ASC.Api.Core.Extensions;
global using ASC.Api.Core.Middleware;
global using ASC.Api.Core.Webhook.Payloads;
global using ASC.AuditTrail.Models;
global using ASC.AuditTrail.Models.Mappings;
global using ASC.Common;
global using ASC.Common.Caching;
global using ASC.Common.Notify.Patterns;
global using ASC.Common.Security.Authentication;
global using ASC.Common.Threading.DistributedLock.Abstractions;
global using ASC.Common.Threading.DistributedLock.Common;
global using ASC.Common.Threading.DistributedLock.InMemoryLock;
global using ASC.Common.Threading.HeartBeat.Abstractions;
global using ASC.Common.Threading.HeartBeat.InMemoryHeartBeat;
global using ASC.Common.Utils;
global using ASC.Common.Web;
global using ASC.Core.Billing;
global using ASC.Core.Caching;
global using ASC.Core.Common.Configuration;
global using ASC.Core.Common.Security;
global using ASC.Core.Data;
global using ASC.Core.Notify.Socket;
global using ASC.Core.Tenants;
global using ASC.Core.Users;
global using ASC.Data.Backup.Contracts;
global using ASC.Data.Backup.EF.Model;
global using ASC.Data.Backup.Services;
global using ASC.Data.Storage.DataOperators;
global using ASC.Data.Storage.Tar;
global using ASC.ElasticSearch.VectorData;
global using ASC.EventBus.Events;
global using ASC.FederatedLogin.Helpers;
global using ASC.Files.Core;
global using ASC.Files.Core.ApiModels.WebhookDto;
global using ASC.Files.Core.Core.Entries;
global using ASC.Files.Core.Core.Thirdparty;
global using ASC.Files.Core.Core.Thirdparty.WebDav;
global using ASC.Files.Core.Helpers;
global using ASC.Files.Core.IntegrationEvents.Events;
global using ASC.Files.Core.KnowledgeBases;
global using ASC.Files.Core.Services.DocumentBuilderService;
global using ASC.Files.Core.Services.OFormService;
global using ASC.Files.Core.Text;
global using ASC.Files.Core.Vectorization;
global using ASC.Files.Extensions;
global using ASC.Files.Helpers;
global using ASC.Files.TextExtraction;
global using ASC.Files.Thirdparty;
global using ASC.Files.Thirdparty.SharePoint;
global using ASC.Files.Worker.Services;
global using ASC.MessagingSystem;
global using ASC.MessagingSystem.Core;
global using ASC.MessagingSystem.EF.Model;
global using ASC.Notify;
global using ASC.Notify.Channels;
global using ASC.Notify.Cron;
global using ASC.Notify.Engine;
global using ASC.Notify.Messages;
global using ASC.Notify.Model;
global using ASC.Notify.Patterns;
global using ASC.Notify.Recipients;
global using ASC.Notify.Sinks;
global using ASC.Notify.Textile;
global using ASC.People.Extensions;
global using ASC.Socket.Server;
global using ASC.Tests.Common.ApiFactories;
global using ASC.Web.Core.Mobile;
global using ASC.Web.Core.Sms;
global using ASC.Web.Files.Core.Compress;
global using ASC.Web.Studio.Core.Notify;
global using ASC.Web.Studio.Extensions;
global using ASC.Web.Studio.Socket;
global using ASC.Webhooks.Contract;
global using ASC.Webhooks.Core;

global using Autofac;
global using Autofac.Configuration;
global using Autofac.Extensions.DependencyInjection;

global using FluentAssertions;

global using Microsoft.AspNetCore.Authentication;
global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Builder;
global using Microsoft.AspNetCore.Hosting;
global using Microsoft.AspNetCore.Hosting.Server;
global using Microsoft.AspNetCore.Http;
global using Microsoft.AspNetCore.Http.Features;
global using Microsoft.AspNetCore.HttpOverrides;
global using Microsoft.AspNetCore.Mvc.Abstractions;
global using Microsoft.AspNetCore.Mvc.ApplicationParts;
global using Microsoft.AspNetCore.Mvc.Authorization;
global using Microsoft.AspNetCore.Mvc.Controllers;
global using Microsoft.AspNetCore.Mvc.Filters;
global using Microsoft.AspNetCore.Mvc.Formatters;
global using Microsoft.AspNetCore.Mvc.Infrastructure;
global using Microsoft.AspNetCore.WebUtilities;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Diagnostics;
global using Microsoft.Extensions.Caching.Distributed;
global using Microsoft.Extensions.Caching.Memory;
global using Microsoft.Extensions.Caching.StackExchangeRedis;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Diagnostics.HealthChecks;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Logging.Abstractions;
global using Microsoft.Extensions.Options;

global using MySqlConnector;

global using OpenTelemetry;
global using OpenTelemetry.Metrics;
global using OpenTelemetry.Trace;

global using Polly;
global using Polly.Registry;
global using Polly.Retry;
global using Polly.Telemetry;

global using Textile;
global using Textile.Blocks;

global using WireMock;
global using WireMock.Matchers;
global using WireMock.RequestBuilders;
global using WireMock.ResponseBuilders;
global using WireMock.Server;
global using WireMock.Settings;
global using WireMock.Types;
global using WireMock.Util;

global using ZiggyCreatures.Caching.Fusion;
global using ZiggyCreatures.Caching.Fusion.Backplane;
global using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

global using static ASC.Core.Common.Tests.PaymentStubs;
global using static OpenSearch.Client.IndexManyExtensions;

global using AdditionalFilterOption = ASC.Files.Core.Core.AdditionalFilterOption;
global using AiAgentMigrationTitle = ASC.Files.Core.Core.AI.AiAgentMigrationTitle;
global using AiAgentsMigrationPlan = ASC.Core.Common.AI.AiAgentsMigrationPlan;
global using AiAgentsMigrationPortalOutcome = ASC.Core.Common.AI.AiAgentsMigrationPortalOutcome;
global using AiAgentsMigrationService = ASC.AI.Worker.BackgroundServices.AiAgentsMigrationService;
global using AiConfigNotifier = ASC.Core.Common.Quota.AiConfigNotifier;
global using AiGatewayProxyController = ASCAi::ASC.AI.Api.AiGatewayProxyController;
global using AiHubRoomsInfoProvider = ASC.Files.Core.Core.AI.AiHubRoomsInfoProvider;
global using AiProjectRoomDao = ASC.Files.Core.Data.AiProjectRoomDao;
global using AiProfile = ASC.AI.Integration.Profiles.Profile;
global using AiProjectLinkedRoom = ASC.Files.Core.EF.AiProjectLinkedRoom;
global using AiRoomVectorizationStatus = ASC.Files.Core.EF.AiRoomVectorizationStatus;
global using ApiControllerAttribute = Microsoft.AspNetCore.Mvc.ApiControllerAttribute;
global using ApiExplorerSettingsAttribute = Microsoft.AspNetCore.Mvc.ApiExplorerSettingsAttribute;
global using ApiSystemHelper = ASC.Web.Core.Helpers.ApiSystemHelper;
global using ApiSystemStartup = ASC.ApiSystem.Startup;
global using ApiVersion = Asp.Versioning.ApiVersion;
global using AttachmentsStorageService = ASCAi::ASC.AI.Service.AttachmentsStorageService;
global using AuthenticateResult = Microsoft.AspNetCore.Authentication.AuthenticateResult;
global using AuthenticationScheme = Microsoft.AspNetCore.Authentication.AuthenticationScheme;
global using AuthenticationSchemeOptions = Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions;
global using AuthHandler = ASC.Api.Core.Auth.AuthHandler;
global using AuthorizationPolicyProvider = ASC.Api.Core.Auth.AuthorizationPolicyProvider;
global using BoxAPIException = Box.V2.Exceptions.BoxAPIException;
global using BoxError = Box.V2.BoxError;
global using ClaimsIdentity = System.Security.Claims.ClaimsIdentity;
global using ClaimsPrincipal = System.Security.Claims.ClaimsPrincipal;
global using CommonChunkedUploadSession = ASC.Core.ChunkedUploader.CommonChunkedUploadSession;
global using CommonChunkedUploadSessionHolder = ASC.Core.ChunkedUploader.CommonChunkedUploadSessionHolder;
global using ConnectionMultiplexer = StackExchange.Redis.ConnectionMultiplexer;
global using ConnectionSettings = OpenSearch.Client.ConnectionSettings;
global using ContentResult = Microsoft.AspNetCore.Mvc.ContentResult;
global using Context = ASC.Notify.Context;
global using ControllerBase = Microsoft.AspNetCore.Mvc.ControllerBase;
global using ControllerContext = Microsoft.AspNetCore.Mvc.ControllerContext;
global using CookieStorage = ASC.Core.Security.Authentication.CookieStorage;
global using CorsOptions = Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions;
global using CountedFolderSize = ASC.Files.Core.Data.CountedFolderSize;
global using CreateFolderError = Dropbox.Api.Files.CreateFolderError;
global using CspConfigSettings = ASC.Web.Api.Core.CspConfigSettings;
global using CspSettingsHelper = ASC.Web.Api.Core.CspSettingsHelper;
global using CustomNamingPeople = ASC.Web.Core.Users.CustomNamingPeople;
global using DataTable = System.Data.DataTable;
global using DataTableReader = System.Data.DataTableReader;
global using DbQuota = ASC.Core.Common.EF.DbQuota;
global using DefaultDistributedTaskQueueFactory = ASC.Common.Threading.DefaultDistributedTaskQueueFactory;
global using DeleteByQueryRequest = OpenSearch.Client.DeleteByQueryRequest;
global using DistributedTaskCancelation = ASC.Common.Threading.DistributedTaskCancelation;
global using DistributedTaskQueueFactoryOptions = ASC.Common.Threading.DistributedTaskQueueFactoryOptions;
global using DistributedTaskStatus = ASC.Common.Threading.DistributedTaskStatus;
global using DocsTrialCache = ASC.Files.Core.Helpers.DocsTrialCache;
global using DocsTrialCacheOptions = ASC.Files.Core.Helpers.DocsTrialCacheOptions;
global using DocsTrialCheck = ASC.Files.Core.Helpers.DocsTrialCheck;
global using DocsTrialDecision = ASC.Files.Core.Helpers.DocsTrialDecision;
global using DocsTrialState = ASC.Files.Core.Helpers.DocsTrialState;
global using DocumentBuilderFormFiller = ASC.Files.Core.Services.DocumentBuilderService.DocumentBuilderFormFiller;
global using DocumentBuilderScriptRunner = ASC.Files.Core.Services.DocumentBuilderService.DocumentBuilderScriptRunner;
global using DocumentServerLicenseDtoMapper = ASC.ApiSystem.Models.DocumentServerLicenseDtoMapper;
global using DocumentService = ASC.Files.Core.Helpers.DocumentService;
global using DocumentServiceLicense = ASC.Files.Core.Helpers.DocumentServiceLicense;
global using DocumentServicePolling = ASC.Web.Files.Services.DocumentService.DocumentServicePolling;
global using DynamicCorsPolicyProvider = ASC.Api.Core.Cors.DynamicCorsPolicyProvider;
global using ElasticClient = ASC.ElasticSearch.Client;
global using ElasticSettings = ASC.ElasticSearch.Service.Settings;
global using EntryAssignedProfile = ASC.AI.Integration.Database.EntryAssignedProfile;
global using EntryManager = ASC.Web.Files.Utils.EntryManager;
global using EntryStatusManager = ASC.Web.Files.Utils.EntryStatusManager;
global using EventBusProtobufSerializer = ASC.EventBus.Serializers.ProtobufSerializer;
global using ExampleTabs = ASC.Api.Documentation.ExampleTabs;
global using FeatureCollection = Microsoft.AspNetCore.Http.Features.FeatureCollection;
global using FileConverterOperationResult = ASC.Web.Files.Utils.FileConverterOperationResult;
global using FileConverterQueue = ASC.Web.Files.Utils.FileConverterQueue;
global using FileDao = ASC.Files.Core.Data.FileDao;
global using FileDownloadOperation = ASC.Web.Files.Services.WCFService.FileOperations.FileDownloadOperation;
global using FileDownloadOperationsHolder = ASC.Web.Files.Services.WCFService.FileOperations.FileOperationsManagerHolder<ASC.Web.Files.Services.WCFService.FileOperations.FileDownloadOperation>;
global using FileIdAllocator = ASC.Files.Core.Data.FileIdAllocator;
global using FileMarker = ASC.Web.Files.Utils.FileMarker;
global using FileMarkerQueue = ASC.Web.Files.Utils.FileMarkerHelper<int>;
global using FileMarkerTask = ASC.Web.Files.Utils.AsyncTaskData<int>;
global using FileOperationResult = ASC.Web.Files.Services.WCFService.FileOperations.FileOperationResult;
global using FileOperationType = ASC.Web.Files.Services.WCFService.FileOperations.FileOperationType;
global using FilesDbContext = ASC.Files.Core.EF.FilesDbContext;
global using FileSecurity = ASC.Files.Core.Security.FileSecurity;
global using FilesSettings = ASC.Web.Files.Classes.FilesSettings;
global using FilesSettingsHelper = ASC.Web.Files.Classes.FilesSettingsHelper;
global using FileStorageService = ASC.Web.Files.Services.WCFService.FileStorageService;
global using FolderParentParts = ASC.Files.Core.Data.FolderParentParts;
global using FormFieldType = ASC.Files.Core.ApiModels.ResponseDto.FormFieldType;
global using FormRole = ASC.Files.Core.Core.Entries.FormRole;
global using FormRoleQueue = ASC.Files.Core.Core.Entries.FormRoleQueue;
global using FormRoleTurn = ASC.Files.Core.Core.Entries.FormRoleTurn;
global using FormSubmissionClaim = ASC.Files.Core.Core.Entries.FormSubmissionClaim;
global using FromRouteAttribute = Microsoft.AspNetCore.Mvc.FromRouteAttribute;
global using GeolocationHelper = ASC.Geolocation.GeolocationHelper;
global using GoogleApiException = Google.GoogleApiException;
global using GoogleRequestError = Google.Apis.Requests.RequestError;
global using GoogleSingleError = Google.Apis.Requests.SingleError;
global using GraphError = Microsoft.Graph.Error;
global using GraphServiceException = Microsoft.Graph.ServiceException;
global using HashEntry = StackExchange.Redis.HashEntry;
global using HostingEnvironment = Microsoft.Extensions.Hosting.Internal.HostingEnvironment;
global using HttpConnectionFeature = Microsoft.AspNetCore.Http.Features.HttpConnectionFeature;
global using HttpGetAttribute = Microsoft.AspNetCore.Mvc.HttpGetAttribute;
global using HttpPostAttribute = Microsoft.AspNetCore.Mvc.HttpPostAttribute;
global using IActionResult = Microsoft.AspNetCore.Mvc.IActionResult;
global using IAuthorizationHandler = Microsoft.AspNetCore.Authorization.IAuthorizationHandler;
global using IAuthorizationPolicyProvider = Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider;
global using IAuthorizationService = Microsoft.AspNetCore.Authorization.IAuthorizationService;
global using IChangeToken = Microsoft.Extensions.Primitives.IChangeToken;
global using IConnectionMultiplexer = StackExchange.Redis.IConnectionMultiplexer;
global using IDatabase = StackExchange.Redis.IDatabase;
global using IDataWriteOperator = ASC.Data.Storage.DataOperators.IDataWriteOperator;
global using IDocumentRetriever = Microsoft.IdentityModel.Protocols.IDocumentRetriever;
global using IEventBus = ASC.EventBus.Abstractions.IEventBus;
global using IFeatureCollection = Microsoft.AspNetCore.Http.Features.IFeatureCollection;
global using IFileProvider = Microsoft.Extensions.FileProviders.IFileProvider;
global using IHttpConnectionFeature = Microsoft.AspNetCore.Http.Features.IHttpConnectionFeature;
global using ImageSizeDto = ASC.Files.Core.ApiModels.ResponseDto.ImageSizeDto;
global using IModel = Microsoft.EntityFrameworkCore.Metadata.IModel;
global using InMemoryConnection = OpenSearch.Net.InMemoryConnection;
global using InstanceCrypto = ASC.Security.Cryptography.InstanceCrypto;
global using InstanceCryptoPurpose = ASC.Security.Cryptography.InstanceCryptoPurpose;
global using IntegrationEvent = ASC.EventBus.Events.IntegrationEvent;
global using IOpenApiExtension = Microsoft.OpenApi.IOpenApiExtension;
global using IOpenApiMediaType = Microsoft.OpenApi.IOpenApiMediaType;
global using IOpenApiSchema = Microsoft.OpenApi.IOpenApiSchema;
global using IRedisClient = StackExchange.Redis.Extensions.Core.Abstractions.IRedisClient;
global using IRedisDatabase = StackExchange.Redis.Extensions.Core.Abstractions.IRedisDatabase;
global using ISwaggerProvider = Swashbuckle.AspNetCore.Swagger.ISwaggerProvider;
global using IWebHostEnvironment = Microsoft.AspNetCore.Hosting.IWebHostEnvironment;
global using IWebItem = ASC.Web.Core.IWebItem;
global using JoinSettings = ASC.Api.Documentation.JoinSettings;
global using JsonIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition;
global using JsonNodeExtension = Microsoft.OpenApi.JsonNodeExtension;
global using JsonSchemaType = Microsoft.OpenApi.JsonSchemaType;
global using JsonWebToken = ASC.Web.Core.Files.JsonWebToken;
global using KnowledgeRoomInfo = ASC.Files.Core.Core.AI.KnowledgeRoomInfo;
global using KnowledgeWebsite = ASC.Files.Core.Core.AI.KnowledgeWebsite;
global using KnowledgeWebsiteVectorizationTask = ASC.AI.Core.Vectorization.KnowledgeWebsiteVectorizationTask;
global using KnowledgeWebsiteVectorsDeletionIntegrationEvent = ASC.Files.Core.Vectorization.Events.KnowledgeWebsiteVectorsDeletionIntegrationEvent;
global using KnowledgeWebsiteVectorsDeletionProcessingService = ASC.AI.Worker.BackgroundServices.KnowledgeWebsiteVectorsDeletionProcessingService;
global using LdapOperationJob = ASC.ActiveDirectory.ComplexOperations.LdapOperationJob;
global using LdapSaveSyncOperation = ASC.ActiveDirectory.ComplexOperations.LdapSaveSyncOperation;
global using LdapSettings = ASC.ActiveDirectory.Base.Settings.LdapSettings;
global using LegacyAiProvidersMigrationEntry = ASC.AI.Migration.LegacyAiProvidersMigrationEntry;
global using LegacyAiProvidersMigrationGate = ASC.AI.Migration.LegacyAiProvidersMigrationGate;
global using LicenseQuotaResponseDto = ASC.ApiSystem.Models.LicenseQuotaResponseDto;
global using LoginProfile = ASC.FederatedLogin.Profile.LoginProfile;
global using LoginProfileTransport = ASC.FederatedLogin.Profile.LoginProfileTransport;
global using MachinePseudoKeys = ASC.Security.Cryptography.MachinePseudoKeys;
global using MigrationApiInfo = ASC.Migration.Core.Models.Api.MigrationApiInfo;
global using MigrationFolderCleanerService = ASC.Migration.Core.MigrationFolderCleanerService;
global using MigrationOperation = ASC.Migration.Core.MigrationOperation;
global using MigrationProgress = ASC.Protos.Migration.MigrationProgress;
global using MigrationWorker = ASC.Migration.Core.MigrationWorker;
global using MockLoginProvider = ASC.FederatedLogin.LoginProviders.MockLoginProvider;
global using MvcOptions = Microsoft.AspNetCore.Mvc.MvcOptions;
global using MySqlServerVersionCache = ASC.Core.Common.EF.MySqlServerVersionCache;
global using NullFileProvider = Microsoft.Extensions.FileProviders.NullFileProvider;
global using OidcConfigurationCache = ASC.Api.Core.Auth.OidcConfigurationCache;
global using OpenApiComponents = Microsoft.OpenApi.OpenApiComponents;
global using OpenApiDiscriminator = Microsoft.OpenApi.OpenApiDiscriminator;
global using OpenApiInfo = Microsoft.OpenApi.OpenApiInfo;
global using OpenapiJoiner = ASC.Api.Documentation.OpenapiJoiner;
global using OpenApiMediaType = Microsoft.OpenApi.OpenApiMediaType;
global using OpenApiOperation = Microsoft.OpenApi.OpenApiOperation;
global using OpenApiPathItem = Microsoft.OpenApi.OpenApiPathItem;
global using OpenApiPaths = Microsoft.OpenApi.OpenApiPaths;
global using OpenApiResponse = Microsoft.OpenApi.OpenApiResponse;
global using OpenApiResponses = Microsoft.OpenApi.OpenApiResponses;
global using OpenApiSchema = Microsoft.OpenApi.OpenApiSchema;
global using OpenApiSchemaReference = Microsoft.OpenApi.OpenApiSchemaReference;
global using OpenApiSerializableExtensions = Microsoft.OpenApi.OpenApiSerializableExtensions;
global using OpenApiSpecVersion = Microsoft.OpenApi.OpenApiSpecVersion;
global using OpenapiSplitter = ASC.Api.Documentation.OpenapiSplitter;
global using OpenSearchClient = OpenSearch.Client.OpenSearchClient;
global using OpenSearchClientException = OpenSearch.Net.OpenSearchClientException;
global using OrphanVectorsCleanerService = ASC.AI.Worker.BackgroundServices.OrphanVectorsCleanerService;
global using ParentChainMemo = ASC.Files.Core.Data.ParentChainMemo;
global using PathUtils = ASC.Data.Storage.PathUtils;
global using PeopleNamesItem = ASC.Web.Core.Users.PeopleNamesItem;
global using PortalController = ASC.ApiSystem.Controllers.PortalController;
global using PortalRegistrationResponseDto = ASC.ApiSystem.Models.PortalRegistrationResponseDto;
global using PortalWelcomeAccess = ASC.Security.Cryptography.PortalWelcomeAccess;
global using PostgresErrorCodes = Npgsql.PostgresErrorCodes;
global using PostgresException = Npgsql.PostgresException;
global using ProtoContractAttribute = ProtoBuf.ProtoContractAttribute;
global using ProtoMemberAttribute = ProtoBuf.ProtoMemberAttribute;
global using QueueWorkerRemove = ASC.Data.Reassigns.QueueWorkerRemove;
global using QuotaSocketManager = ASC.Core.Common.Quota.QuotaSocketManager;
global using RedisChannel = StackExchange.Redis.RedisChannel;
global using RedisClient = StackExchange.Redis.Extensions.Core.Implementations.RedisClient;
global using RedisConfiguration = StackExchange.Redis.Extensions.Core.Configuration.RedisConfiguration;
global using RedisConnectionPoolManager = StackExchange.Redis.Extensions.Core.Implementations.RedisConnectionPoolManager;
global using RedisException = StackExchange.Redis.RedisException;
global using RedisHealthCheck = HealthChecks.Redis.RedisHealthCheck;
global using RedisHost = StackExchange.Redis.Extensions.Core.Configuration.RedisHost;
global using RedisKey = StackExchange.Redis.RedisKey;
global using RelocationError = Dropbox.Api.Files.RelocationError;
global using RemovePortalOperation = ASC.Web.Core.RemovePortal.RemovePortalOperation;
global using RemoveProgressItem = ASC.Data.Reassigns.RemoveProgressItem;
global using Resource = ASC.Web.Core.PublicResources.Resource;
global using RoleTurnRefusal = ASC.Files.Core.Core.Entries.RoleTurnRefusal;
global using RoomLogoManager = ASC.Files.Core.VirtualRooms.RoomLogoManager;
global using RouteAttribute = Microsoft.AspNetCore.Mvc.RouteAttribute;
global using RuntimeTypeModel = ProtoBuf.Meta.RuntimeTypeModel;
global using SchemaFilterContext = Swashbuckle.AspNetCore.SwaggerGen.SchemaFilterContext;
global using SchemaRepository = Swashbuckle.AspNetCore.SwaggerGen.SchemaRepository;
global using ScopesAuthorizationHandler = ASC.Api.Core.Auth.ScopesAuthorizationHandler;
global using SdkPaths = ASC.Api.Documentation.SdkPaths;
global using ServiceClientListener = ASC.Data.Storage.Migration.ServiceClientListener;
global using SettingsController = ASC.ApiSystem.Controllers.SettingsController;
global using SettingsManager = ASC.Core.Common.Settings.SettingsManager;
global using ShareKeyLink = ASC.Files.Core.Security.ShareKeyLink;
global using SingleNodeConnectionPool = OpenSearch.Net.SingleNodeConnectionPool;
global using SocketData = ASC.Core.Notify.Socket.SocketData;
global using SocketManager = ASC.Web.Files.Utils.SocketManager;
global using SpaceUsageStatManager = ASC.Web.Core.SpaceUsageStatManager;
global using StatusCodeResult = Microsoft.AspNetCore.Mvc.StatusCodeResult;
global using StorageConfigExtension = ASC.Data.Storage.Configuration.StorageConfigExtension;
global using StorageFactoryConfig = ASC.Data.Storage.StorageFactoryConfig;
global using StoredUser = ASC.Core.Common.EF.User;
global using SubjectOrderType = ASC.Files.Core.Security.FileSecurity.SubjectOrderType;
global using SubjectType = ASC.Files.Core.Security.SubjectType;
global using SwaggerGenOptions = Swashbuckle.AspNetCore.SwaggerGen.SwaggerGenOptions;
global using SwaggerResponseAttribute = Swashbuckle.AspNetCore.Annotations.SwaggerResponseAttribute;
global using TenantLogoManager = ASC.Web.Core.WhiteLabel.TenantLogoManager;
global using TenantPath = ASC.Data.Storage.TenantPath;
global using TenantResponseDto = ASC.ApiSystem.Models.TenantResponseDto;
global using TenantWhiteLabelSettings = ASC.Web.Core.WhiteLabel.TenantWhiteLabelSettings;
global using TenantWizardSettingsDtoMapper = ASC.ApiSystem.Models.TenantWizardSettingsDtoMapper;
global using TextExtractionUnavailableException = ASC.Core.Common.AI.TextExtractionUnavailableException;
global using TfaManager = ASC.Web.Studio.Core.TFA.TfaManager;
global using UploadError = Dropbox.Api.Files.UploadError;
global using UploadSessionFinishError = Dropbox.Api.Files.UploadSessionFinishError;
global using UploadWriteFailed = Dropbox.Api.Files.UploadWriteFailed;
global using UrlEncoder = System.Text.Encodings.Web.UrlEncoder;
global using UrlSegmentApiVersionReader = Asp.Versioning.UrlSegmentApiVersionReader;
global using VectorizationStatus = ASC.Files.Core.EF.VectorizationStatus;
global using VectorsDeletionIntegrationEvent = ASC.Files.Core.Vectorization.Events.VectorsDeletionIntegrationEvent;
global using VectorsDeletionProcessingService = ASC.AI.Worker.BackgroundServices.VectorsDeletionProcessingService;
global using VectorStore = ASC.ElasticSearch.VectorData.VectorStore;
global using WarmupServicesStartupTask = ASC.Api.Core.Core.WarmupServicesStartupTask;
global using WebhookExamples = ASC.Api.Documentation.WebhookExamples;
global using WebhookPage = ASC.Api.Documentation.WebhookMarkdown.WebhookPage;
global using WebItemContext = ASC.Web.Core.WebItemContext;
global using WebItemManager = ASC.Web.Core.WebItemManager;
global using WebPlugin = ASC.Web.Core.WebPlugin;
global using WebPluginConfigSettings = ASC.Web.Core.WebPluginConfigSettings;
global using WebPluginManager = ASC.Web.Core.WebPluginManager;
global using WebPluginSettings = ASC.Web.Core.WebPluginSettings;
global using WebPluginState = ASC.Web.Core.WebPluginState;
global using WebstudioDbContext = ASC.Core.Common.EF.Context.WebstudioDbContext;
global using WhiteLabelLogoType = ASC.Web.Core.WhiteLabel.WhiteLabelLogoType;
global using Wildcard = ASC.Data.Storage.Wildcard;
global using WizardSettings = ASC.Web.Core.Utility.Settings.WizardSettings;
global using WriteError = Dropbox.Api.Files.WriteError;
