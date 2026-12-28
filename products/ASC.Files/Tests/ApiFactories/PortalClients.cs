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

using GroupApi = DocSpace.API.SDK.Api.Group.GroupApi;
using QuotaApi = DocSpace.API.SDK.Api.Files.QuotaApi;
using SettingsApi = DocSpace.API.SDK.Api.Files.SettingsApi;

namespace ASC.Files.Tests.ApiFactories;

/// <summary>
/// The Files suite's per-portal API clients.
/// </summary>
public sealed class PortalClients : PortalClientsBase
{
    public HttpClient FilesHttpClient { get; }
    public HttpClient PeopleHttpClient { get; }

    /// <summary>Web.Studio, which serves the stored files under <c>/storage/{module}/...</c>.</summary>
    public HttpClient StudioHttpClient { get; }

    // Files service
    public FoldersApi FoldersApi { get; }
    public FilesApi FilesApi { get; }
    public OperationsApi OperationsApi { get; }
    public RoomsApi RoomsApi { get; }
    public DocSpace.API.SDK.Api.Rooms.AIApi RoomsAiApi { get; }
    public GroupsApi RoomGroupsApi { get; }
    public SettingsApi SettingsApi { get; }
    public QuotaApi QuotaApi { get; }
    public SharingApi SharingApi { get; }
    public PrivacyRoomApi PrivacyroomApi { get; }
    public ThirdPartyIntegrationApi ThirdPartyIntegrationApi { get; }
    public MetadataApi MetadataApi { get; }

    // People service
    public ProfilesApi ProfilesApi { get; }
    public GroupApi GroupApi { get; }
    public UserStatusApi UserStatusApi { get; }
    public UserDataApi UserDataApi { get; }
    public PhotosApi PhotosApi { get; }
    public UserTypeApi UserTypeApi { get; }

    // WebApi service
    public AuthenticationApi AuthenticationApi { get; }
    public CommonSettingsApi CommonSettingsApi { get; }
    public UsersApi PortalUsersApi { get; }
    public DocSpace.API.SDK.Api.Settings.QuotaApi SettingsQuotaApi { get; }
    public DocSpace.API.SDK.Api.Portal.QuotaApi PortalQuotaApi { get; }
    public PaymentApi PaymentApi { get; }
    public DocSpace.API.SDK.Api.Security.AuditTrailDataApi AuditTrailDataApi { get; }
    public DocSpace.API.SDK.Api.Security.CSPApi CspApi { get; }
    public DocSpace.API.SDK.Api.Settings.SecurityApi SecurityApi { get; }
    public DocSpace.API.SDK.Api.Settings.WebhooksApi WebhooksApi { get; }
    public DocSpace.API.SDK.Api.Settings.LoginSettingsApi LoginSettingsApi { get; }
    public DocSpace.API.SDK.Api.Settings.OwnerApi OwnerApi { get; }
    public DocSpace.API.SDK.Api.Settings.NotificationsApi NotificationsApi { get; }

    public PortalClients(PortalContext context) : base(context)
    {
        FilesHttpClient = CreateClient(ResourceNames.Files);
        PeopleHttpClient = CreateClient(ResourceNames.People);
        StudioHttpClient = CreateClient(ResourceNames.WebStudio);

        var filesConfig = new Configuration { BasePath = BasePathOf(ResourceNames.Files) };
        FoldersApi = new FoldersApi(FilesHttpClient, filesConfig);
        FilesApi = new FilesApi(FilesHttpClient, filesConfig);
        OperationsApi = new OperationsApi(FilesHttpClient, filesConfig);
        RoomsApi = new RoomsApi(FilesHttpClient, filesConfig);
        RoomsAiApi = new DocSpace.API.SDK.Api.Rooms.AIApi(FilesHttpClient, filesConfig);
        RoomGroupsApi = new GroupsApi(FilesHttpClient, filesConfig);
        SettingsApi = new SettingsApi(FilesHttpClient, filesConfig);
        QuotaApi = new QuotaApi(FilesHttpClient, filesConfig);
        SharingApi = new SharingApi(FilesHttpClient, filesConfig);
        PrivacyroomApi = new PrivacyRoomApi(FilesHttpClient, filesConfig);
        ThirdPartyIntegrationApi = new ThirdPartyIntegrationApi(FilesHttpClient, filesConfig);
        MetadataApi = new MetadataApi(FilesHttpClient, filesConfig);

        var peopleConfig = new Configuration { BasePath = BasePathOf(ResourceNames.People) };
        ProfilesApi = new ProfilesApi(PeopleHttpClient, peopleConfig);
        GroupApi = new GroupApi(PeopleHttpClient, peopleConfig);
        UserStatusApi = new UserStatusApi(PeopleHttpClient, peopleConfig);
        UserDataApi = new UserDataApi(PeopleHttpClient, peopleConfig);
        PhotosApi = new PhotosApi(PeopleHttpClient, peopleConfig);
        UserTypeApi = new UserTypeApi(PeopleHttpClient, peopleConfig);

        var webApiConfig = new Configuration { BasePath = BasePathOf(ResourceNames.WebApi) };
        AuthenticationApi = new AuthenticationApi(WebApiHttpClient, webApiConfig);
        CommonSettingsApi = new CommonSettingsApi(WebApiHttpClient, webApiConfig);
        PortalUsersApi = new UsersApi(WebApiHttpClient, webApiConfig);
        SettingsQuotaApi = new DocSpace.API.SDK.Api.Settings.QuotaApi(WebApiHttpClient, webApiConfig);
        PortalQuotaApi = new DocSpace.API.SDK.Api.Portal.QuotaApi(WebApiHttpClient, webApiConfig);
        PaymentApi = new PaymentApi(WebApiHttpClient, webApiConfig);
        AuditTrailDataApi = new DocSpace.API.SDK.Api.Security.AuditTrailDataApi(WebApiHttpClient, webApiConfig);
        CspApi = new DocSpace.API.SDK.Api.Security.CSPApi(WebApiHttpClient, webApiConfig);
        SecurityApi = new DocSpace.API.SDK.Api.Settings.SecurityApi(WebApiHttpClient, webApiConfig);
        WebhooksApi = new DocSpace.API.SDK.Api.Settings.WebhooksApi(WebApiHttpClient, webApiConfig);
        LoginSettingsApi = new DocSpace.API.SDK.Api.Settings.LoginSettingsApi(WebApiHttpClient, webApiConfig);
        OwnerApi = new DocSpace.API.SDK.Api.Settings.OwnerApi(WebApiHttpClient, webApiConfig);
        NotificationsApi = new DocSpace.API.SDK.Api.Settings.NotificationsApi(WebApiHttpClient, webApiConfig);
    }

    /// <summary>
    /// A second, independent set of Files clients on this portal. The shared clients carry one identity at a time
    /// (<c>Authenticate</c> replaces it), so a request of one person racing a request of another needs a client of its own.
    /// It is disposed with the bundle.
    /// </summary>
    public FilesSession CreateFilesSession()
    {
        var client = CreateClient(ResourceNames.Files);
        var config = new Configuration { BasePath = BasePathOf(ResourceNames.Files) };

        return new FilesSession(client, new FilesApi(client, config), new PrivacyRoomApi(client, config), new RoomsApi(client, config));
    }
}

/// <summary>The Files clients of <see cref="PortalClients.CreateFilesSession"/>.</summary>
public sealed record FilesSession(HttpClient Client, FilesApi Files, PrivacyRoomApi PrivacyRoom, RoomsApi Rooms);
