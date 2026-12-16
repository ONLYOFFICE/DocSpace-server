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


namespace ASC.Web.Api.Billing.Tests.ApiFactories;

/// <summary>
/// The payment suite's per-portal API clients.
/// </summary>
public sealed class PortalClients : PortalClientsBase
{
    public HttpClient PeopleHttpClient { get; }

    // Files service - started lazily, see AspireAppFixture.LazyResources
    public HttpClient FilesHttpClient { get; }
    public RoomsApi RoomsApi { get; }
    public FilesOperationsApi FilesOperationsApi { get; }
    public PrivacyRoomApi PrivacyRoomApi { get; }

    // People service - members for the role tests, and disabling one
    public ProfilesApi ProfilesApi { get; }
    public UserStatusApi UserStatusApi { get; }
    public UserDataApi UserDataApi { get; }
    public DocSpace.API.SDK.Api.People.QuotaApi PeopleQuotaApi { get; }

    // WebApi service
    public PaymentApi PaymentApi { get; }
    public PortalQuotaApi PortalQuotaApi { get; }
    public DocsCloudApi DocsCloudApi { get; }
    public CommonSettingsApi CommonSettingsApi { get; }
    public DocSpace.API.SDK.Api.Settings.QuotaApi SettingsQuotaApi { get; }
    public AuditTrailDataApi AuditTrailDataApi { get; }
    public CSPApi CspApi { get; }

    public PortalClients(PortalContext context) : base(context)
    {
        PeopleHttpClient = CreateClient(ResourceNames.People);
        FilesHttpClient = CreateClient(ResourceNames.Files);
        var filesConfig = new Configuration { BasePath = BasePathOf(ResourceNames.Files) };
        RoomsApi = new RoomsApi(FilesHttpClient, filesConfig);
        FilesOperationsApi = new FilesOperationsApi(FilesHttpClient, filesConfig);
        PrivacyRoomApi = new PrivacyRoomApi(FilesHttpClient, filesConfig);
        var peopleConfig = new Configuration { BasePath = BasePathOf(ResourceNames.People) };
        ProfilesApi = new ProfilesApi(PeopleHttpClient, peopleConfig);
        UserStatusApi = new UserStatusApi(PeopleHttpClient, peopleConfig);
        UserDataApi = new UserDataApi(PeopleHttpClient, peopleConfig);
        PeopleQuotaApi = new DocSpace.API.SDK.Api.People.QuotaApi(PeopleHttpClient, new Configuration { BasePath = BasePathOf(ResourceNames.People) });

        var webApiConfig = new Configuration { BasePath = BasePathOf(ResourceNames.WebApi) };
        PaymentApi = new PaymentApi(WebApiHttpClient, webApiConfig);
        PortalQuotaApi = new PortalQuotaApi(WebApiHttpClient, webApiConfig);
        DocsCloudApi = new DocsCloudApi(WebApiHttpClient, webApiConfig);
        CommonSettingsApi = new CommonSettingsApi(WebApiHttpClient, webApiConfig);
        SettingsQuotaApi = new DocSpace.API.SDK.Api.Settings.QuotaApi(WebApiHttpClient, webApiConfig);
        AuditTrailDataApi = new AuditTrailDataApi(WebApiHttpClient, webApiConfig);
        CspApi = new CSPApi(WebApiHttpClient, webApiConfig);
    }
}
