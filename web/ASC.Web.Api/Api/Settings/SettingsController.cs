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

using ASC.Files.Core;

namespace ASC.Web.Api.Controllers.Settings;

public partial class SettingsController(
    MessageService messageService,
    SecurityContext securityContext,
    UserManager userManager,
    TenantManager tenantManager,
    TenantExtra tenantExtra,
    AuthContext authContext,
    PermissionContext permissionContext,
    SettingsManager settingsManager,
    WebItemManager webItemManager,
    WebItemManagerSecurity webItemManagerSecurity,
    TenantInfoSettingsHelper tenantInfoSettingsHelper,
    CoreSettings coreSettings,
    CoreBaseSettings coreBaseSettings,
    CommonLinkUtility commonLinkUtility,
    IConfiguration configuration,
    StorageFactory storageFactory,
    SetupInfo setupInfo,
    ExternalResourcesDtoHelper externalResourcesDtoHelper,
    ExternalResourceSettingsHelper externalResourceSettingsHelper,
    ConsumerFactory consumerFactory,
    CustomNamingPeople customNamingPeople,
    IFusionCache fusionCache,
    ProviderManager providerManager,
    FirstTimeTenantSettings firstTimeTenantSettings,
    PasswordHasher passwordHasher,
    DnsSettings dnsSettings,
    CustomColorThemesSettingsHelper customColorThemesSettingsHelper,
    UserInvitationLimitHelper userInvitationLimitHelper,
    TenantDomainValidator tenantDomainValidator,
    TenantLogoManager tenantLogoManager,
    ExternalShare externalShare,
    UserFormatter userFormatter,
    IDistributedLockProvider distributedLockProvider,
    UsersQuotaSyncOperation usersQuotaSyncOperation,
    CustomQuota customQuota,
    UserSocketManager userSocketManager,
    QuotaSocketManager quotaSocketManager,
    ExternalDatabaseClient externalDatabaseClient)
    : BaseSettingsController(fusionCache, webItemManager)
{
    [GeneratedRegex("^[a-z0-9]([a-z0-9-.]){1,253}[a-z0-9]$")]
    private static partial Regex EmailDomainRegex();

    /// <remarks>
    /// Returns the general portal settings: culture, branding, feature flags, and installation type. Anyone can call
    /// it without signing in, even when the portal is unpaid, suspended, or blocked. The call is read-only. The
    /// fields depend on the caller. An anonymous caller gets only public fields, such as culture, branding, and setup
    /// and join hints. A signed-in caller also gets the owner ID, time zone, invitation limit, and feature flags. A
    /// DocSpace admin also gets the low wallet balance flag. Password hashing parameters come back to an anonymous
    /// caller, or if `withPassword` is true. Use them to hash a password for the sign-in operations.
    /// </remarks>
    /// <summary>
    /// Get the portal settings
    /// </summary>
    /// <path>api/2.0/settings</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Current portal settings, tailored to the caller's authentication state", typeof(SettingsDto))]
    [HttpGet("")]
    [AllowNotPayment, AllowSuspended, AllowBlocked, AllowAnonymous]
    public async Task<SettingsDto> GetPortalSettings(PortalSettingsRequestDto inDto)
    {
        var studioAdminMessageSettings = await settingsManager.LoadAsync<StudioAdminMessageSettings>();
        var tenantCookieSettings = await settingsManager.LoadAsync<TenantCookieSettings>();
        var additionalWhiteLabelSettings = await settingsManager.LoadForDefaultTenantAsync<AdditionalWhiteLabelSettings>();
        var companyWhiteLabelSettings = await settingsManager.LoadForDefaultTenantAsync<CompanyWhiteLabelSettings>();

        var tenant = tenantManager.GetCurrentTenant();
        var quota = await tenantManager.GetCurrentTenantQuotaAsync();
        var isDocSpaceAdmin = authContext.IsAuthenticated && await userManager.IsDocSpaceAdminAsync(securityContext.CurrentAccount.ID);

        var settings = new SettingsDto
        {
            Culture = coreBaseSettings.GetRightCultureName(tenant.GetCulture()),
            GreetingSettings = tenant.Name == "" ? Resource.PortalName : tenant.Name,
            DocSpace = true,
            Standalone = coreBaseSettings.Standalone,
            IsAmi = coreBaseSettings.Standalone && !string.IsNullOrEmpty(setupInfo.AmiMetaUrl),
            BaseDomain = coreBaseSettings.Standalone ? await coreSettings.GetSettingAsync("BaseDomain") ?? coreBaseSettings.Basedomain : coreBaseSettings.Basedomain,
            Version = configuration["version:number"] ?? "",
            TenantStatus = tenant.Status,
            TenantAlias = tenant.Alias,
            EnableAdmMess = studioAdminMessageSettings.Enable || await tenantExtra.IsNotPaidAsync(),
            CookieSettingsEnabled = tenantCookieSettings.Enabled,
            UserNameRegex = userFormatter.UserNameRegex.ToString(),
            DisplayAbout = (!coreBaseSettings.Standalone && !coreBaseSettings.CustomMode) || !quota.Branding || !companyWhiteLabelSettings.HideAbout,
            DeepLink = new DeepLinkDto
            {
                AndroidPackageName = configuration["deeplink:androidpackagename"] ?? "",
                Url = configuration["deeplink:url"] ?? "",
                IosPackageId = configuration["deeplink:iospackageid"] ?? ""
            },
            LogoText = await tenantLogoManager.GetLogoTextAsync(),
            ExternalResources = externalResourcesDtoHelper.Get(additionalWhiteLabelSettings, isDocSpaceAdmin)
        };

        if (!authContext.IsAuthenticated && await externalShare.GetLinkIdAsync() != Guid.Empty)
        {
            settings.SocketUrl = configuration["web:hub:url"] ?? "";
        }

        if (authContext.IsAuthenticated)
        {
            settings.TrustedDomains = tenant.TrustedDomains;
            settings.TrustedDomainsType = tenant.TrustedDomainsType;
            var timeZone = TimeZoneConverter.GetTimeZone(tenant.TimeZone);
            settings.Timezone = TimeZoneConverter.GetIanaTimeZoneId(timeZone);
            settings.UtcOffset = timeZone.GetUtcOffset(DateTime.UtcNow);
            settings.UtcHoursOffset = settings.UtcOffset.TotalHours;
            settings.OwnerId = tenant.OwnerId;
            settings.NameSchemaId = (await customNamingPeople.GetCurrent()).Id;
            settings.DomainValidator = tenantDomainValidator.Map();
            settings.ZendeskKey = setupInfo.ZendeskKey;
            settings.TagManagerId = setupInfo.TagManagerId;
            settings.SocketUrl = configuration["web:hub:url"] ?? "";
            settings.LimitedAccessSpace = (await settingsManager.LoadAsync<TenantAccessSpaceSettings>()).LimitedAccessSpace;
            settings.LimitedAccessDevToolsForUsers = (await settingsManager.LoadAsync<TenantDevToolsAccessSettings>()).LimitedAccessForUsers;
            settings.DisplayBanners = coreBaseSettings.Standalone ? !(await settingsManager.LoadAsync<TenantBannerSettings>()).Hidden : true;
            settings.AiEnabled = (await settingsManager.LoadAsync<TenantAiAccessSettings>()).Enabled;

            if (isDocSpaceAdmin)
            {
                settings.WalletLowBalance = (await settingsManager.LoadAsync<TenantWalletSettings>()).LowBalanceNotified;
            }

            settings.Firebase = new FirebaseDto
            {
                ApiKey = configuration["firebase:apiKey"] ?? "",
                AuthDomain = configuration["firebase:authDomain"] ?? "",
                ProjectId = configuration["firebase:projectId"] ?? "",
                StorageBucket = configuration["firebase:storageBucket"] ?? "",
                MessagingSenderId = configuration["firebase:messagingSenderId"] ?? "",
                AppId = configuration["firebase:appId"] ?? "",
                MeasurementId = configuration["firebase:measurementId"] ?? "",
                DatabaseURL = configuration["firebase:databaseURL"] ?? ""
            };

            if (bool.TryParse(configuration["debug-info:enabled"], out var debugInfo))
            {
                settings.DebugInfo = debugInfo;
            }

            settings.Plugins = new PluginsDto();

            if (bool.TryParse(configuration["plugins:enabled"], out var pluginsEnabled))
            {
                settings.Plugins.Enabled = pluginsEnabled;
            }

            if (bool.TryParse(configuration["plugins:upload"], out var pluginsUpload))
            {
                settings.Plugins.Upload = pluginsUpload;
            }

            if (bool.TryParse(configuration["plugins:delete"], out var pluginsDelete))
            {
                settings.Plugins.Delete = pluginsDelete;
            }

            var formGallerySettings = configuration.GetSection("files:oform").Get<OFormSettings>();
            settings.FormGallery = formGallerySettings.Map();

            settings.InvitationLimit = await userInvitationLimitHelper.GetLimit();
            settings.MaxImageUploadSize = setupInfo.MaxImageUploadSize;
            settings.DefaultFolderType = (await settingsManager.LoadForCurrentUserAsync<StudioDefaultPageSettings>()).DefaultFolderType;
            settings.ExternalDbEnabled = externalDatabaseClient.IsEnabled();
        }
        else
        {
            if (!(await settingsManager.LoadAsync<WizardSettings>()).Completed)
            {
                settings.WizardToken = commonLinkUtility.GetToken(tenant.Id, "", ConfirmType.Wizard, userId: tenant.OwnerId);
            }

            settings.EnabledJoin =
                (tenant.TrustedDomainsType == TenantTrustedDomainsType.Custom &&
                tenant.TrustedDomains.Count > 0) ||
                tenant.TrustedDomainsType == TenantTrustedDomainsType.All;

            if (settings.EnabledJoin.GetValueOrDefault(false))
            {
                settings.TrustedDomainsType = tenant.TrustedDomainsType;
                settings.TrustedDomains = tenant.TrustedDomains;
            }

            settings.ThirdpartyEnable = setupInfo.ThirdPartyAuthEnabled && providerManager.IsNotEmpty;

            settings.RecaptchaType = !string.IsNullOrEmpty(setupInfo.HcaptchaPublicKey) ? RecaptchaType.hCaptcha : RecaptchaType.Default;

            settings.RecaptchaPublicKey = settings.RecaptchaType is RecaptchaType.hCaptcha ? setupInfo.HcaptchaPublicKey : setupInfo.RecaptchaPublicKey;
        }

        if (!authContext.IsAuthenticated || (inDto.WithPassword.HasValue && inDto.WithPassword.Value))
        {
            settings.PasswordHash = passwordHasher.Map();
        }

        return settings;
    }

    /// <remarks>
    /// Changes the trusted mail domains of the portal. People with an email address in these domains can join the
    /// portal without an invitation. The `type` value picks the mode: no trusted domains, the domains of `domains`,
    /// or any domain. Requires the EditPortalSettings permission, which the portal owner and DocSpace admins have.
    /// Other callers get 403. The call changes data. You can repeat it with the same body. For the `Custom` mode, the
    /// call trims and lowercases each domain. For other modes, it ignores `domains`. It returns a confirmation text,
    /// not the saved settings. To read them, use `GET api/2.0/settings`. The call returns 400 for a missing field, an
    /// empty `Custom` list, or an empty or malformed domain. In that case, it saves nothing.
    /// </remarks>
    /// <summary>
    /// Save the mail domain settings
    /// </summary>
    /// <path>api/2.0/settings/maildomainsettings</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Confirmation message that the trusted mail domain settings were saved", typeof(string))]
    [SwaggerResponse(400, "The request body cannot be read or has no `type`, `domains` or `inviteUsersAsVisitors`, or the trust type is `Custom` and the domain list is empty or holds an empty or malformed domain")]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPost("maildomainsettings")]
    public async Task<string> SaveMailDomainSettings(MailDomainSettingsRequestsDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var tenant = tenantManager.GetCurrentTenant();

        if (inDto.Type == TenantTrustedDomainsType.Custom)
        {
            tenant.TrustedDomainsRaw = "";
            tenant.TrustedDomains.Clear();
            foreach (var d in inDto.Domains.Select(domain => (domain ?? "").Trim().ToLower()))
            {
                if (!(!string.IsNullOrEmpty(d) && EmailDomainRegex().IsMatch(d)))
                {
                    throw new ArgumentException(Resource.ErrorNotCorrectTrustedDomain);
                }

                tenant.TrustedDomains.Add(d);
            }

            if (tenant.TrustedDomains.Count == 0)
            {
                throw new ArgumentException(Resource.ErrorTrustedMailDomain);
            }
        }

        tenant.TrustedDomainsType = inDto.Type;

        await settingsManager.SaveAsync(new StudioTrustedDomainSettings { InviteAsUsers = inDto.InviteUsersAsVisitors });

        await tenantManager.SaveTenantAsync(tenant);

        messageService.Send(MessageAction.TrustedMailDomainSettingsUpdated);

        return Resource.SuccessfullySaveSettingsMessage;
    }


    /// <remarks>
    /// Sets the default storage quota for each user of the portal. Requires the EditPortalSettings permission, which
    /// the portal owner and DocSpace admins have. Other callers get 403. If the plan of a SaaS portal lacks the
    /// statistics feature, the call returns 402. The call changes data. You can repeat it with the same body. If
    /// `enableQuota` is false, the portal does not apply the default size. A zero or negative size saves 0. It
    /// returns the saved settings. The call returns 400 if the size is not a JSON number, not a whole number, or
    /// exceeds the storage quota of the portal.
    /// </remarks>
    /// <summary>
    /// Save the user quota settings
    /// </summary>
    /// <path>api/2.0/settings/userquotasettings</path>
    [ApiExplorerSettings(IgnoreApi = true)]
    [Tags("Settings / Quota")]
    [SwaggerResponse(200, "The default per-user storage quota settings as they were stored", typeof(EntityQuotaSettingsDto))]
    [SwaggerResponse(400, "The entered quota value is invalid or greater than the total storage size")]
    [SwaggerResponse(402, "Your pricing plan does not support this option")]
    [SwaggerResponse(403, "No permissions to perform this action")]
    [HttpPost("userquotasettings")]
    public async Task<EntityQuotaSettingsDto> SaveUserQuotaSettings(QuotaSettingsRequestsDto inDto)
    {
        await DemandStatisticPermissionAsync();

        var quota = ReadDefaultQuota(inDto.DefaultQuota, Resource.UserQuotaGreaterPortalError);

        var tenant = tenantManager.GetCurrentTenant();
        var tenantSpaceQuota = await tenantManager.GetTenantQuotaAsync(tenant.Id);
        var maxTotalSize = tenantSpaceQuota?.MaxTotalSize ?? -1;

        if (maxTotalSize < quota)
        {
            throw new ArgumentException(Resource.UserQuotaGreaterPortalError);
        }
        var tenantQuotaSetting = await settingsManager.LoadAsync<TenantQuotaSettings>();
        if (coreBaseSettings.Standalone)
        {
            if (tenantQuotaSetting.EnableQuota)
            {
                if (tenantQuotaSetting.Quota < quota)
                {
                    throw new ArgumentException(Resource.UserQuotaGreaterPortalError);
                }
            }
        }
        var quotaSettings = await settingsManager.LoadAsync<TenantUserQuotaSettings>();
        quotaSettings.EnableQuota = inDto.EnableQuota;
        quotaSettings.DefaultQuota = quota > 0 ? quota : 0;

        await settingsManager.SaveAsync(quotaSettings);

        var usedSize = (await tenantManager.FindTenantQuotaRowsAsync(tenant.Id))
          .Where(r => !string.IsNullOrEmpty(r.Tag) && new Guid(r.Tag) != Guid.Empty)
          .Sum(r => r.Counter);
        var admins = (await userManager.GetUsersByGroupAsync(ASC.Core.Users.Constants.GroupAdmin.ID)).Select(u => u.Id).ToList();

        _ = quotaSocketManager.ChangeCustomQuotaUsedValueAsync(tenant.Id, customQuota.GetFeature<TenantCustomQuotaFeature>().Name, tenantQuotaSetting.EnableQuota, usedSize, tenantQuotaSetting.Quota, admins);

        if (inDto.EnableQuota)
        {
            messageService.Send(MessageAction.QuotaPerUserChanged, quota.ToString());
        }
        else
        {
            messageService.Send(MessageAction.QuotaPerUserDisabled);
        }

        return quotaSettings.Map();
    }

    /// <remarks>
    /// Returns the default storage quota for each user of the portal: whether it is on, and its size in bytes.
    /// Requires the EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers
    /// get 403. The call is read-only. If `enableQuota` is false, the portal does not apply the default size. It supports
    /// `If-Modified-Since` with the `Last-Modified` value of the last answer. If nothing changed, it returns 304 with
    /// an empty body.
    /// </remarks>
    /// <summary>
    /// Get the user quota settings
    /// </summary>
    /// <path>api/2.0/settings/userquotasettings</path>
    [Tags("Settings / Quota")]
    [SwaggerResponse(200, "Current per-user default storage quota settings", typeof(EntityQuotaSettingsDto))]
    [SwaggerResponse(304, "The per-user quota settings have not changed since the `Last-Modified` value sent back in `If-Modified-Since`; the body is empty")]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpGet("userquotasettings")]
    public async Task<EntityQuotaSettingsDto> GetUserQuotaSettings()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var result = await settingsManager.LoadAsync<TenantUserQuotaSettings>(HttpContext.GetIfModifiedSince());

        return HttpContext.TryGetFromCache(result.LastModified) ? null : result.Map();
    }

    /// <remarks>
    /// Sets the default storage quota for rooms of the portal, the starting limit of each new room. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. If the
    /// plan of a SaaS portal lacks the statistics feature, the call returns 402. The call changes data. You can
    /// repeat it with the same body. If `enableQuota` is false, the portal does not apply the size to new rooms. A
    /// zero or negative size saves 0. It returns the saved settings, not the usage of rooms. The call returns 400 if
    /// `defaultQuota` is not a JSON number. A number that is not a whole 64-bit number also returns 400. A size over
    /// the storage quota of the portal also returns 400.
    /// </remarks>
    /// <summary>
    /// Save the room quota settings
    /// </summary>
    /// <path>api/2.0/settings/roomquotasettings</path>
    [Tags("Settings / Quota")]
    [SwaggerResponse(200, "Saved default per-room storage quota settings", typeof(EntityQuotaSettingsDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `defaultQuota`, or `defaultQuota` is not a JSON number, not a whole number of the 64-bit range, or greater than the storage quota of the portal")]
    [SwaggerResponse(402, "The portal's pricing plan does not include the statistics feature required for room quotas")]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPost("roomquotasettings")]
    public async Task<EntityQuotaSettingsDto> SaveRoomQuotaSettings(QuotaSettingsRequestsDto inDto)
    {
        await DemandStatisticPermissionAsync();

        // A size the portal cannot take is the caller's input: 400, as SaveUserQuotaSettings answers for the same
        // checks. These were plain Exceptions, which nothing maps, so they came back as 500.
        var quota = ReadDefaultQuota(inDto.DefaultQuota, Resource.RoomQuotaGreaterPortalError);

        var tenant = tenantManager.GetCurrentTenant();
        var tenantSpaceQuota = await tenantManager.GetTenantQuotaAsync(tenant.Id);
        var maxTotalSize = tenantSpaceQuota?.MaxTotalSize ?? -1;

        if (maxTotalSize < quota)
        {
            throw new ArgumentException(Resource.RoomQuotaGreaterPortalError);
        }
        if (coreBaseSettings.Standalone)
        {
            var tenantQuotaSetting = await settingsManager.LoadAsync<TenantQuotaSettings>();
            if (tenantQuotaSetting.EnableQuota)
            {
                if (tenantQuotaSetting.Quota < quota)
                {
                    throw new ArgumentException(Resource.RoomQuotaGreaterPortalError);
                }
            }
        }

        var quotaSettings = await settingsManager.LoadAsync<TenantRoomQuotaSettings>();
        quotaSettings.EnableQuota = inDto.EnableQuota;
        quotaSettings.DefaultQuota = quota > 0 ? quota : 0;

        await settingsManager.SaveAsync(quotaSettings);

        if (inDto.EnableQuota)
        {
            messageService.Send(MessageAction.QuotaPerRoomChanged, quota.ToString());
        }
        else
        {
            messageService.Send(MessageAction.QuotaPerRoomDisabled);
        }

        return quotaSettings.Map();
    }

    /// <remarks>
    /// Sets the default storage quota of the AI rooms section. It limits each AI agent, knowledge base and skill set
    /// without a limit of its own. Requires the EditPortalSettings permission, which the portal owner and DocSpace
    /// admins have. Other callers get 403. If the plan of a SaaS portal lacks the statistics feature, the call
    /// returns 402. The call changes data. You can repeat it with the same body. If `enableQuota` is false, the
    /// portal does not limit these rooms. A zero or negative size saves 0. It returns the saved settings, not the
    /// usage of the rooms. The call returns 400 if `defaultQuota` is not a JSON number. A number that is not a
    /// whole 64-bit number also returns 400. A size over the storage quota of the portal also returns 400.
    /// </remarks>
    /// <summary>
    /// Save the AI Agent quota settings
    /// </summary>
    /// <path>api/2.0/settings/aiagentquotasettings</path>
    [Tags("Settings / Quota")]
    [SwaggerResponse(200, "Saved default AI agent storage quota settings", typeof(EntityQuotaSettingsDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `defaultQuota`, or `defaultQuota` is not a JSON number, not a whole number of the 64-bit range, or greater than the storage quota of the portal")]
    [SwaggerResponse(402, "The portal's pricing plan does not include the statistics feature required for AI agent quotas")]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPost("aiagentquotasettings")]
    public async Task<EntityQuotaSettingsDto> SaveAiAgentQuotaSettings(QuotaSettingsRequestsDto inDto)
    {
        await DemandStatisticPermissionAsync();

        // 400 for a size the portal cannot take, as in SaveUserQuotaSettings and SaveRoomQuotaSettings; these were
        // plain Exceptions that came back as 500.
        var quota = ReadDefaultQuota(inDto.DefaultQuota, Resource.AiAgentQuotaGreaterPortalError);

        var tenant = tenantManager.GetCurrentTenant();
        var tenantSpaceQuota = await tenantManager.GetTenantQuotaAsync(tenant.Id);
        var maxTotalSize = tenantSpaceQuota?.MaxTotalSize ?? -1;

        if (maxTotalSize < quota)
        {
            throw new ArgumentException(Resource.AiAgentQuotaGreaterPortalError);
        }

        if (coreBaseSettings.Standalone)
        {
            var tenantQuotaSetting = await settingsManager.LoadAsync<TenantQuotaSettings>();
            if (tenantQuotaSetting.EnableQuota && tenantQuotaSetting.Quota < quota)
            {
                throw new ArgumentException(Resource.AiAgentQuotaGreaterPortalError);
            }
        }

        var quotaSettings = await settingsManager.LoadAsync<TenantAiAgentQuotaSettings>();
        quotaSettings.EnableQuota = inDto.EnableQuota;
        quotaSettings.DefaultQuota = quota > 0 ? quota : 0;

        await settingsManager.SaveAsync(quotaSettings);

        if (inDto.EnableQuota)
        {
            messageService.Send(MessageAction.QuotaPerAiAgentChanged, quota.ToString());
        }
        else
        {
            messageService.Send(MessageAction.QuotaPerAiAgentDisabled);
        }

        return quotaSettings.Map();
    }

    /// <remarks>
    /// Sets how mobile devices open portal links: in the browser, in the app, or by asking the user. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. The
    /// call changes data. You can repeat it with the same body. It returns the saved settings. To read them without
    /// signing in, use `GET api/2.0/settings/deeplink`. Without `deepLinkSettings` or with an undefined mode, the
    /// call returns 400 and saves nothing.
    /// </remarks>
    /// <summary>
    /// Configure the deep link settings
    /// </summary>
    /// <path>api/2.0/settings/deeplink</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Saved deep link handling settings", typeof(TenantDeepLinkSettingsDto))]
    [SwaggerResponse(400, "The body has no `deepLinkSettings`, or the handling mode is not one of the supported deep link handling values")]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPost("deeplink")]
    public async Task<TenantDeepLinkSettingsDto> ConfigureDeepLink(DeepLinkConfigurationRequestsDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        // A body without deepLinkSettings reached the mode below, and its NullReferenceException was a 500. It is the
        // caller's input, refused with 400 like a mode outside the defined set.
        if (inDto.DeepLinkSettings is null)
        {
            throw new ArgumentException("The request has no deepLinkSettings", nameof(inDto.DeepLinkSettings));
        }

        if (!Enum.IsDefined(inDto.DeepLinkSettings.HandlingMode))
        {
            throw new ArgumentException(nameof(inDto.DeepLinkSettings.HandlingMode));
        }
        var tenant = tenantManager.GetCurrentTenant();
        var tenantDeepLinkSettings = await settingsManager.LoadAsync<TenantDeepLinkSettings>();

        tenantDeepLinkSettings.HandlingMode = inDto.DeepLinkSettings.HandlingMode;
        await settingsManager.SaveAsync(tenantDeepLinkSettings, tenant.Id);

        return tenantDeepLinkSettings.Map();
    }

    /// <remarks>
    /// Returns how mobile devices open portal links: in the browser, in the app, or by asking the user. Anyone can
    /// call it without signing in. The call is read-only. It supports `If-Modified-Since` with the `Last-Modified`
    /// value of the last answer. If nothing changed, it returns 304 with an empty body. To change the mode, use
    /// `POST api/2.0/settings/deeplink`.
    /// </remarks>
    /// <summary>
    /// Get the deep link settings
    /// </summary>
    /// <path>api/2.0/settings/deeplink</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Current deep link handling settings", typeof(TenantDeepLinkSettingsDto))]
    [SwaggerResponse(304, "The deep link settings have not changed since the `Last-Modified` value sent back in `If-Modified-Since`; the body is empty")]
    [HttpGet("deeplink")]
    [AllowAnonymous]
    public async Task<TenantDeepLinkSettingsDto> GetDeepLinkSettings()
    {
        var result = await settingsManager.LoadAsync<TenantDeepLinkSettings>(HttpContext.GetIfModifiedSince());

        return HttpContext.TryGetFromCache(result.LastModified) ? null : result.Map();
    }

    /// <remarks>
    /// Sets or removes the storage quota of a portal on a Standalone installation. A `quota` of 0 or more turns the
    /// limit on with that size in bytes. A negative `quota` removes the limit. Requires the EditPortalSettings
    /// permission, which the portal owner and DocSpace admins have. Other callers get 403. On SaaS, the call returns
    /// 402 if the plan lacks the statistics feature, and 415 otherwise. The call changes data. You can repeat it with
    /// the same body. It returns the saved quota settings of that portal, not its usage. If the body has no
    /// `tenantId`, the call returns 400.
    /// </remarks>
    /// <summary>
    /// Save the tenant quota settings
    /// </summary>
    /// <path>api/2.0/settings/tenantquotasettings</path>
    [Tags("Settings / Quota")]
    [SwaggerResponse(200, "Saved tenant storage quota settings", typeof(TenantQuotaSettingsDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `tenantId`")]
    [SwaggerResponse(402, "The portal's pricing plan does not include the statistics feature required for tenant quotas")]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [SwaggerResponse(415, "The caller is not a DocSpace administrator, or the portal is not a Standalone installation")]
    [HttpPut("tenantquotasettings")]
    public async Task<TenantQuotaSettingsDto> SetTenantQuotaSettings(TenantQuotaSettingsRequestsDto inDto)
    {
        await DemandStatisticPermissionAsync();

        if (!await userManager.IsDocSpaceAdminAsync(authContext.CurrentAccount.ID) || !coreBaseSettings.Standalone)
        {
            throw new NotSupportedException("Not available.");
        }
        var tenantQuotaSetting = await settingsManager.LoadAsync<TenantQuotaSettings>();

        if (inDto.Quota >= 0)
        {
            tenantQuotaSetting.EnableQuota = true;
            tenantQuotaSetting.Quota = inDto.Quota;
        }
        else
        {
            tenantQuotaSetting.EnableQuota = false;
            tenantQuotaSetting.Quota = -1;
        }
        await settingsManager.SaveAsync(tenantQuotaSetting, inDto.TenantId);

        var usedSize = (await tenantManager.FindTenantQuotaRowsAsync(inDto.TenantId))
           .Where(r => !string.IsNullOrEmpty(r.Tag) && new Guid(r.Tag) != Guid.Empty)
           .Sum(r => r.Counter);
        var admins = (await userManager.GetUsersByGroupAsync(ASC.Core.Users.Constants.GroupAdmin.ID)).Select(u => u.Id).ToList();

        _ = quotaSocketManager.ChangeCustomQuotaUsedValueAsync(inDto.TenantId, customQuota.GetFeature<TenantCustomQuotaFeature>().Name, tenantQuotaSetting.EnableQuota, usedSize, tenantQuotaSetting.Quota, admins);

        if (tenantQuotaSetting.EnableQuota)
        {
            messageService.Send(MessageAction.QuotaPerPortalChanged, tenantQuotaSetting.Quota.ToString());
        }
        else
        {
            messageService.Send(MessageAction.QuotaPerPortalDisabled);
        }

        return tenantQuotaSetting.Map();
    }

    /// <remarks>
    /// Returns the codes of the languages that the installation supports, such as `en-US`. Anyone can call it without
    /// signing in, even when the portal is unpaid. The call is read-only. It returns the whole list without paging.
    /// It supports `If-None-Match` with the `ETag` of the last answer. If the list did not change, it returns 304
    /// with an empty body.
    /// </remarks>
    /// <summary>Get supported languages</summary>
    /// <path>api/2.0/settings/cultures</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    /// <collection>list</collection>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Language codes of every culture currently enabled on the portal", typeof(IEnumerable<string>))]
    [SwaggerResponse(304, "The list of enabled cultures has not changed since the `ETag` sent back in `If-None-Match`; the body is empty")]
    [AllowAnonymous]
    [AllowNotPayment]
    [HttpGet("cultures")]
    public async Task<IEnumerable<string>> GetSupportedCultures()
    {
        var result = coreBaseSettings.EnabledCultures.Select(r => r.Name).ToList();
        return HttpContext.TryGetFromCache(await HttpContextExtension.CalculateEtagAsync(result)) ? null : result;
    }

    /// <remarks>
    /// Returns the time zones of the server, with the IANA ID and the display name of each. The list always includes
    /// UTC and is sorted by standard UTC offset, without daylight saving time. Requires a DocSpace admin, or the
    /// confirmation token of the setup wizard. Other signed-in users get 403. An invalid or expired token returns 401.
    /// The call is read-only. It returns the whole list without paging. Use the returned `id` values where the portal
    /// asks for a time zone.
    /// </remarks>
    /// <summary>Get time zones</summary>
    /// <path>api/2.0/settings/timezones</path>
    /// <collection>list</collection>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Every time zone known to the host, with its IANA ID and display name", typeof(List<TimezoneDto>))]
    [SwaggerResponse(401, "The caller is not signed in and sent no setup wizard token, or the token is invalid or expired")]
    [SwaggerResponse(403, "The caller is signed in but is not a DocSpace admin and sent no setup wizard token")]
    [Authorize(AuthenticationSchemes = "confirm", Roles = "Wizard,Administrators")]
    [HttpGet("timezones")]
    [AllowNotPayment]
    public async Task<List<TimezoneDto>> GetTimeZones()
    {
        await securityContext.AuthByClaimAsync();
        var timeZones = TimeZoneInfo.GetSystemTimeZones().ToList();

        if (timeZones.All(tz => tz.Id != "UTC"))
        {
            timeZones.Add(TimeZoneInfo.Utc);
        }

        var listOfTimezones = new List<TimezoneDto>();

        foreach (var tz in timeZones.OrderBy(z => z.BaseUtcOffset))
        {
            listOfTimezones.Add(new TimezoneDto
            {
                Id = TimeZoneConverter.GetIanaTimeZoneId(tz),
                DisplayName = TimeZoneConverter.GetTimeZoneDisplayName(tz)
            });
        }

        return listOfTimezones;
    }

    /// <remarks>
    /// Returns the host name of the current request, as its `Host` header states it. Sign the request with the
    /// confirmation token of the setup wizard. A signed-in user without the token gets 403, even a DocSpace admin. An
    /// invalid or expired token returns 401. Take the token from `wizardToken` of `GET api/2.0/settings` before setup
    /// is complete. The call is read-only. The value is the name that the caller connected to, such as the public
    /// name of a proxy. It can differ from the alias or the custom domain of the portal.
    /// </remarks>
    /// <summary>Get the portal hostname</summary>
    /// <path>api/2.0/settings/machine</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Hostname the current request arrived on", typeof(string))]
    [SwaggerResponse(401, "The caller is not signed in and sent no setup wizard token, or the token is invalid or expired")]
    [SwaggerResponse(403, "The caller is signed in but sent no setup wizard token, whatever their role")]
    [Authorize(AuthenticationSchemes = "confirm", Roles = "Wizard")]
    [HttpGet("machine")]
    [AllowNotPayment]
    public string GetPortalHostname()
    {
        return Request.Host.Value;
    }

    /// <remarks>
    /// Sets a custom domain for the portal on a Standalone installation, or removes it. The portal address then
    /// changes to that domain. If `enable` is false or the name is empty, the call removes the custom domain. On
    /// SaaS, the call returns 415. Requires the EditPortalSettings permission, which the portal owner and DocSpace
    /// admins have. Other callers get 403. The call changes data. Do not repeat it with the same domain. You can repeat
    /// a removal. After the change, CSP settings that named the old domain name the new one. The call returns 400 if
    /// `dnsName` is not a valid domain name, or is too short or too long. A reserved name or the name of another
    /// portal also returns 400. If the installation hides this section, the call returns 402.
    /// </remarks>
    /// <summary>Save the DNS settings</summary>
    /// <path>api/2.0/settings/dns</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Confirmation that the DNS mapping was updated", typeof(string))]
    [SwaggerResponse(400, "`dnsName` is not a valid domain name, its length is out of range, or it is reserved or already used by another portal")]
    [SwaggerResponse(402, "The installation hides the DNS settings section")]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [SwaggerResponse(415, "The portal is not a Standalone installation, so a custom domain cannot be mapped")]
    [HttpPut("dns")]
    public async Task<string> SaveDnsSettings(DnsSettingsRequestsDto inDto)
    {
        return await dnsSettings.SaveDnsSettingsAsync(inDto.DnsName, inDto.Enable);
    }

    /// <remarks>
    /// Starts a recalculation of the storage that each user of the portal uses. Requires the EditPortalSettings
    /// permission, which the portal owner and DocSpace admins have. Other callers are refused. The call queues work.
    /// While a recalculation runs, a repeated call starts no new one. Repeat
    /// `GET api/2.0/settings/checkrecalculatequota` until it returns false.
    /// </remarks>
    /// <summary>
    /// Recalculate the quota
    /// </summary>
    /// <path>api/2.0/settings/recalculatequota</path>
    [ApiExplorerSettings(IgnoreApi = true)]
    [Tags("Settings / Quota")]
    [HttpGet("recalculatequota")]
    public async Task RecalculateQuota()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        await usersQuotaSyncOperation.RecalculateQuota(tenantManager.GetCurrentTenant());
    }

    /// <remarks>
    /// Returns whether a recalculation of user storage runs on the portal. Requires the EditPortalSettings
    /// permission, which the portal owner and DocSpace admins have. Other callers are refused. This is the call to
    /// poll. Repeat it until it returns false. It returns true while the recalculation runs, and false when it is
    /// complete or never started.
    /// </remarks>
    /// <summary>
    /// Check the quota recalculation
    /// </summary>
    /// <path>api/2.0/settings/checkrecalculatequota</path>
    [ApiExplorerSettings(IgnoreApi = true)]
    [Tags("Settings / Quota")]
    [SwaggerResponse(200, "Boolean value: true - quota recalculation process is enabled, false - quota recalculation process is disabled", typeof(bool))]
    [HttpGet("checkrecalculatequota")]
    public async Task<bool> CheckRecalculateQuota()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var result = await usersQuotaSyncOperation.CheckRecalculateQuota(tenantManager.GetCurrentTenant());
        return !result.IsCompleted;
    }

    /// <remarks>
    /// Returns the absolute URL of the current logo of the portal. If the portal has no custom logo, the URL points
    /// to the default DocSpace logo. Any signed-in user can call it, including a guest. The call is read-only. It
    /// supports `If-Modified-Since` with the `Last-Modified` value of the last answer. If nothing changed, it returns
    /// 304 with an empty body.
    /// </remarks>
    /// <summary>
    /// Get a portal logo
    /// </summary>
    /// <path>api/2.0/settings/logo</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Absolute URL of the portal's current logo image", typeof(string))]
    [SwaggerResponse(304, "The portal logo has not changed since the `Last-Modified` value sent back in `If-Modified-Since`; the body is empty")]
    [HttpGet("logo")]
    public async Task<string> GetPortalLogo()
    {
        var result = await settingsManager.LoadAsync<TenantInfoSettings>(HttpContext.GetIfModifiedSince());

        return HttpContext.TryGetFromCache(result.LastModified) ? null : await tenantInfoSettingsHelper.GetAbsoluteCompanyLogoPathAsync(result);
    }

    /// <remarks>
    /// Completes the first setup of the portal. It sets the email and password of the portal owner, the language, and
    /// the time zone. It also applies the license if the installation needs one. An Enterprise installation may have no
    /// license file while its editing service runs a trial. Then the call puts the portal's trial in force instead.
    /// That trial ends by the day the editing service's trial ends. The license then counts as accepted. If the
    /// portal's own trial already ended, a license file is still required. A license file activated later replaces the
    /// trial.
    /// If the editing service does not answer at that moment, the portal keeps its own trial and its end. Then a
    /// license file is still required if that trial is not in force or already ended. It is also required if the
    /// editing service last said it has no trial, or that its trial ended. Without a required file, the call returns 400
    /// and does not complete the wizard. Sign the request with the confirmation token of the setup wizard, whose account
    /// also needs the EditPortalSettings permission. Other callers get 403. Take the token from `wizardToken` of
    /// `GET api/2.0/settings` before setup is complete. The call changes data. A repeated call returns 409. If the
    /// email changes, the owner must confirm the new address. It returns the wizard settings with `completed` set. The
    /// call returns 400 if `email` or `passwordHash` is missing, or the email is malformed. It also returns 400 if the
    /// new password is the owner's current password. A license that is invalid or starts later also returns 400.
    /// </remarks>
    /// <summary>Complete the Wizard settings</summary>
    /// <path>api/2.0/settings/wizard/complete</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Resulting wizard settings, including the completed flag", typeof(WizardSettingsDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `email` or `passwordHash`, the email address is empty or malformed, the new password is the current password of the owner, or the license is missing, invalid or starts in the future")]
    [SwaggerResponse(403, "The account the confirmation link was issued for has no portal-settings right")]
    [SwaggerResponse(409, "The setup wizard has already been completed")]
    [AllowNotPayment]
    [HttpPut("wizard/complete")]
    [Authorize(AuthenticationSchemes = "confirm", Roles = "Wizard")]
    public async Task<WizardSettingsDto> CompleteWizard(WizardRequestsDto inDto)
    {
        await securityContext.AuthByClaimAsync();

        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var settings = await firstTimeTenantSettings.SaveDataAsync(inDto);

        return settings.Map();
    }

    /// <remarks>
    /// Hides the welcome pop-up for the calling guest. It works only for a guest on the first visit. Other callers
    /// are refused. The call changes data. After the first call, a repeated call is refused.
    /// </remarks>
    /// <summary>Close the welcome pop-up notification</summary>
    /// <path>api/2.0/settings/welcome/close</path>
    [ApiExplorerSettings(IgnoreApi = true)]
    [Tags("Settings / Common settings")]
    [SwaggerResponse(405, "Not available")]
    [HttpPut("welcome/close")]
    public async Task CloseWelcomePopup()
    {
        var collaboratorPopupSettings = await settingsManager.LoadForCurrentUserAsync<CollaboratorSettings>();

        if (!(await userManager.IsGuestAsync(authContext.CurrentAccount.ID) &&
              collaboratorPopupSettings.FirstVisit &&
              !await userManager.IsOutsiderAsync(authContext.CurrentAccount.ID)))
        {
            throw new NotSupportedException("Not available.");
        }

        collaboratorPopupSettings.FirstVisit = false;
        await settingsManager.SaveForCurrentUserAsync(collaboratorPopupSettings);
    }

    /// <remarks>
    /// Returns the color themes of the portal, the selected theme, and the limit on their number. Anyone can call it
    /// without signing in, even when the portal is unpaid, suspended, or blocked. The call is read-only. It supports
    /// `If-Modified-Since` with the `Last-Modified` value of the last answer. If nothing changed, it returns 304 with
    /// an empty body.
    /// </remarks>
    /// <summary>Get a color theme</summary>
    /// <path>api/2.0/settings/colortheme</path>
    /// <requiresAuthorization>false</requiresAuthorization>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Current color theme configuration: saved themes, selected theme, and plan limit", typeof(CustomColorThemesSettingsDto))]
    [SwaggerResponse(304, "The color theme configuration has not changed since the `Last-Modified` value sent back in `If-Modified-Since`; the body is empty")]
    [AllowAnonymous, AllowNotPayment, AllowSuspended, AllowBlocked]
    [HttpGet("colortheme")]
    public async Task<CustomColorThemesSettingsDto> GetPortalColorTheme()
    {
        var settings = await settingsManager.LoadAsync<CustomColorThemesSettings>(HttpContext.GetIfModifiedSince());

        return HttpContext.TryGetFromCache(settings.LastModified) ? null : new CustomColorThemesSettingsDto(settings, customColorThemesSettingsHelper.Limit);
    }

    /// <remarks>
    /// Adds or changes a custom color theme of the portal, or selects the theme that the portal uses. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. The
    /// call changes data. With `theme`, the call changes the theme with the same ID or adds a new one. A repeated
    /// call with a theme ID of 0 adds another theme. A built-in theme ID also adds a new theme and keeps the built-in
    /// one. If the portal already has `limit` themes, the call skips a new theme and returns no error. So compare the
    /// returned `themes` with what you sent. With `selected`, the call applies the theme with that ID. It ignores an
    /// ID that no theme has. It returns all themes and the selected one.
    /// </remarks>
    /// <summary>Save a color theme</summary>
    /// <path>api/2.0/settings/colortheme</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Updated color theme configuration: saved themes, selected theme, and plan limit", typeof(CustomColorThemesSettingsDto))]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPut("colortheme")]
    public async Task<CustomColorThemesSettingsDto> SavePortalColorTheme(CustomColorThemesSettingsRequestsDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);
        var settings = await settingsManager.LoadAsync<CustomColorThemesSettings>();

        if (inDto.Theme != null)
        {
            await using (await distributedLockProvider.TryAcquireFairLockAsync("save_color_theme"))
            {
                var theme = inDto.Theme.Map();

                if (CustomColorThemesSettingsItem.Default.Exists(r => r.Id == theme.Id))
                {
                    theme.Id = 0;
                }

                var settingItem = settings.Themes.SingleOrDefault(r => r.Id == theme.Id);
                if (settingItem != null)
                {
                    if (theme.Main != null)
                    {
                        settingItem.Main = new CustomColorThemesSettingsColorItem
                        {
                            Accent = theme.Main.Accent,
                            Buttons = theme.Main.Buttons
                        };
                    }
                    if (theme.Text != null)
                    {
                        settingItem.Text = new CustomColorThemesSettingsColorItem
                        {
                            Accent = theme.Text.Accent,
                            Buttons = theme.Text.Buttons
                        };
                    }
                }
                else
                {
                    if (customColorThemesSettingsHelper.Limit == 0 || settings.Themes.Count < customColorThemesSettingsHelper.Limit)
                    {
                        if (theme.Id == 0)
                        {
                            theme.Id = settings.Themes.Max(r => r.Id) + 1;
                        }

                        theme.Name = "";
                        settings.Themes = settings.Themes.Append(theme).ToList();
                    }
                }

                await settingsManager.SaveAsync(settings);
            }
        }

        if (inDto.Selected.HasValue && settings.Themes.Exists(r => r.Id == inDto.Selected.Value))
        {
            settings.Selected = inDto.Selected.Value;
            await settingsManager.SaveAsync(settings);
            messageService.Send(MessageAction.ColorThemeChanged);
        }

        return new CustomColorThemesSettingsDto(settings, customColorThemesSettingsHelper.Limit);
    }

    /// <remarks>
    /// Deletes a custom color theme of the portal by its ID. Requires the EditPortalSettings permission, which the
    /// portal owner and DocSpace admins have. Other callers get 403. The call changes data, and you can repeat it.
    /// For the ID of a built-in or a deleted theme, it changes nothing and returns no error. If the deleted theme was
    /// selected, the portal selects the theme with the lowest remaining ID. It returns all remaining themes and the
    /// selected one.
    /// </remarks>
    /// <summary>Delete a color theme</summary>
    /// <path>api/2.0/settings/colortheme</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Updated color theme configuration: saved themes, selected theme, and plan limit", typeof(CustomColorThemesSettingsDto))]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpDelete("colortheme")]
    public async Task<CustomColorThemesSettingsDto> DeletePortalColorTheme(DeleteColorThemeRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var settings = await settingsManager.LoadAsync<CustomColorThemesSettings>();

        if (CustomColorThemesSettingsItem.Default.Any(r => r.Id == inDto.Id))
        {
            return new CustomColorThemesSettingsDto(settings, customColorThemesSettingsHelper.Limit);
        }

        settings.Themes = settings.Themes.Where(r => r.Id != inDto.Id).ToList();

        if (settings.Selected == inDto.Id)
        {
            settings.Selected = settings.Themes.Min(r => r.Id);
            messageService.Send(MessageAction.ColorThemeChanged);
        }

        await settingsManager.SaveAsync(settings);

        return new CustomColorThemesSettingsDto(settings, customColorThemesSettingsHelper.Limit);
    }

    /// <remarks>
    /// Hides the admin helper tip for the calling account. It does not hide the tip for other admins. Requires a
    /// DocSpace admin on a Standalone installation outside custom mode. In other cases, the call returns 415. The
    /// call changes data, and you can repeat it. It returns no data.
    /// </remarks>
    /// <summary>Close the admin helper</summary>
    /// <path>api/2.0/settings/closeadminhelper</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "The admin helper tip was dismissed for the caller")]
    [SwaggerResponse(415, "The caller is not a DocSpace administrator, or the portal is on SaaS, custom mode, or not Standalone")]
    [HttpPut("closeadminhelper")]
    public async Task CloseAdminHelper()
    {
        if (!await userManager.IsDocSpaceAdminAsync(authContext.CurrentAccount.ID) || coreBaseSettings.CustomMode || !coreBaseSettings.Standalone)
        {
            throw new NotSupportedException("Not available.");
        }

        var adminHelperSettings = await settingsManager.LoadForCurrentUserAsync<AdminHelperSettings>();
        adminHelperSettings.Viewed = true;
        await settingsManager.SaveForCurrentUserAsync(adminHelperSettings);
    }

    /// <remarks>
    /// Changes the time zone and the language of the portal. Requires the EditPortalSettings permission, which the
    /// portal owner and DocSpace admins have. Other callers are refused. The call changes data. You can repeat it
    /// with the same body. It changes the language only to one that the installation supports, and ignores other
    /// languages. It returns a confirmation text.
    /// </remarks>
    /// <summary>Set time zone and language</summary>
    /// <path>api/2.0/settings/timeandlanguage</path>
    [ApiExplorerSettings(IgnoreApi = true)]
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Message about saving settings successfully", typeof(object))]
    [HttpPut("timeandlanguage")]
    public async Task<string> SetTimeAndLanguage(TimeZoneRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var culture = CultureInfo.GetCultureInfo(inDto.Lng);
        var tenant = tenantManager.GetCurrentTenant();

        var changelng = false;
        if (coreBaseSettings.EnabledCultures.Find(c => string.Equals(c.Name, culture.Name, StringComparison.InvariantCultureIgnoreCase)) != null && !string.Equals(tenant.Language, culture.Name, StringComparison.InvariantCultureIgnoreCase))
        {
            tenant.Language = culture.Name;
            changelng = true;
        }

        var oldTimeZone = tenant.TimeZone;

        tenant.TimeZone = TimeZoneConverter.GetIanaTimeZoneId(inDto.TimeZoneID);

        await tenantManager.SaveTenantAsync(tenant);

        if (!tenant.TimeZone.Equals(oldTimeZone) || changelng)
        {
            if (!tenant.TimeZone.Equals(oldTimeZone))
            {
                messageService.Send(MessageAction.TimeZoneSettingsUpdated);
            }
            if (changelng)
            {
                messageService.Send(MessageAction.LanguageSettingsUpdated);
            }
        }

        return Resource.SuccessfullySaveSettingsMessage;
    }

    /// <remarks>
    /// Sets the section that opens first for the calling user, such as My documents, rooms, or favorites. Any
    /// signed-in user can call it, including a guest. It does not change the setting of other users. The call changes
    /// data. You can repeat it with the same body. It returns the saved setting. The call returns 400 for a missing
    /// or unsupported type, or for My documents chosen by a guest.
    /// </remarks>
    /// <summary>Set the default folder</summary>
    /// <path>api/2.0/settings/defaultFolder</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Saved default folder setting for the current user", typeof(StudioDefaultPageSettingsDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `defaultFolderType`, the folder is not one a start page can be set to, or a guest chooses My documents")]
    [HttpPut("defaultfolder")]
    public async Task<StudioDefaultPageSettingsDto> SaveDefaultFolder(DefaultProductRequestDto inDto)
    {
        List<FolderType> allowedFolderTypes =
        [
            FolderType.AiAgents,
            FolderType.USER,
            FolderType.VirtualRooms,
            FolderType.SHARE,
            FolderType.Favorites,
            FolderType.Recent,
            FolderType.Forms,
            FolderType.PrivateRooms,
            FolderType.AiHub,
            FolderType.DEFAULT
        ];

        if (!allowedFolderTypes.Contains(inDto.DefaultFolderType) ||
            await userManager.IsGuestAsync(authContext.CurrentAccount.ID) && inDto.DefaultFolderType == FolderType.USER)
        {
            throw new ArgumentException(nameof(inDto.DefaultFolderType));
        }

        var defaultPageSettings = new StudioDefaultPageSettings
        {
            DefaultFolderType = inDto.DefaultFolderType
        };

        await settingsManager.SaveForCurrentUserAsync(defaultPageSettings);

        messageService.Send(MessageAction.DefaultStartPageSettingsUpdated);

        return defaultPageSettings.Map();
    }

    /// <remarks>
    /// Sets whether the calling user sees the reminder to confirm their email address. Any signed-in user can call
    /// it. It does not change the setting of other users. The call changes data. You can repeat it with the same
    /// body. The call does not check whether the address is already confirmed. It returns the saved setting.
    /// </remarks>
    /// <summary>Update the email activation settings</summary>
    /// <path>api/2.0/settings/emailactivation</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Email activation settings exactly as submitted", typeof(EmailActivationSettingsDto))]
    [HttpPut("emailactivation")]
    public async Task<EmailActivationSettingsDto> UpdateEmailActivationSettings(EmailActivationSettingsRequestDto inDto)
    {
        var settings = inDto.Map();

        await settingsManager.SaveForCurrentUserAsync(settings);

        return (await settingsManager.LoadForCurrentUserAsync<EmailActivationSettings>()).Map();
    }

    /// <remarks>
    /// Returns the storage space that one module of the portal uses, per category of its data. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. The
    /// call is read-only. It returns the whole list without paging. Sizes are display texts, such as `1.5 GB`, not
    /// byte counts. If no module has this `id`, or the module does not count space, the call returns an empty list.
    /// </remarks>
    /// <summary>Get the space usage statistics</summary>
    /// <path>api/2.0/settings/statistics/spaceusage/{id}</path>
    /// <collection>list</collection>
    [Tags("Settings / Statistics")]
    [SwaggerResponse(200, "Per-category space usage statistics for the requested module", typeof(List<UsageSpaceStatItemDto>))]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpGet("statistics/spaceusage/{id:guid}")]
    public async Task<List<UsageSpaceStatItemDto>> GetSpaceUsageStatistics(IdRequestDto<Guid> inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var webitem = (await webItemManagerSecurity.GetItemsAsync(WebZoneType.All, ItemAvailableState.All))
                                   .FirstOrDefault(item =>
                                                   item != null &&
                                                   item.ID == inDto.Id &&
                                                   item.Context is { SpaceUsageStatManager: not null });

        if (webitem == null)
        {
            return [];
        }

        var statData = await webitem.Context.SpaceUsageStatManager.GetStatDataAsync();

        return statData.ConvertAll(it => new UsageSpaceStatItemDto
        {
            Name = it.Name.HtmlEncode(),
            Icon = it.ImgUrl,
            Disabled = it.Disabled,
            Size = FileSizeComment.FilesSizeToString(it.SpaceUsage),
            Url = it.Url
        });
    }

    /// <remarks>
    /// Returns the base URL of the real-time notification hub of the portal. Apps connect to it to get live updates.
    /// Any signed-in user can call it, including a guest. The call is read-only. The value comes from the server
    /// configuration, and no API operation changes it. An empty `url` means that the portal has no hub, so do not
    /// connect.
    /// </remarks>
    /// <summary>Get the socket settings</summary>
    /// <path>api/2.0/settings/socket</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Base URL of the portal's real-time notification hub", typeof(SocketSettingsDto))]
    [HttpGet("socket")]
    public SocketSettingsDto GetSocketSettings()
    {
        var hubUrl = configuration["web:hub"] ?? string.Empty;
        if (hubUrl.Length != 0)
        {
            if (!hubUrl.EndsWith('/'))
            {
                hubUrl += "/";
            }
        }

        return new SocketSettingsDto { Url = hubUrl };
    }

    /// <remarks>
    /// Returns the third-party providers that the portal can connect, such as Amazon S3, Dropbox, Google, or
    /// Telegram. Each entry includes its keys with their saved values. Requires the EditPortalSettings permission,
    /// which the portal owner and DocSpace admins have. Other callers get 403. The call is read-only. It returns the
    /// whole list without paging, in the display order of the providers. The list skips providers that have no keys
    /// to set. To save keys, use `POST api/2.0/settings/authservice`.
    /// </remarks>
    /// <summary>Get the authorization services</summary>
    /// <path>api/2.0/settings/authservice</path>
    /// <collection>list</collection>
    [Tags("Settings / Authorization")]
    [SwaggerResponse(200, "Third-party providers with a manageable key, and their last-saved key values", typeof(IEnumerable<AuthServiceDto>))]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpGet("authservice")]
    public async Task<IEnumerable<AuthServiceDto>> GetAuthServices()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var logoText = await tenantLogoManager.GetLogoTextAsync();

        return await consumerFactory.GetAll<Consumer>()
            .Where(consumer => consumer.ManagedKeys.Any())
            .OrderBy(services => services.Order)
            .ToAsyncEnumerable()
            .Select(async (Consumer r, CancellationToken _) => await AuthServiceDto.From(r, logoText))
            .ToListAsync();
    }

    /// <remarks>
    /// Saves the keys of one third-party provider, or clears them if every value is empty. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. It also
    /// returns 403 for an unknown provider, or one whose keys you cannot set. The call returns 402 if the
    /// installation hides third-party authorization. It also returns 402 for a paid provider that the plan lacks,
    /// except on a Standalone installation. The call changes data. You can repeat it with the same body. It returns
    /// true if any key changed, and false if all keys were the same. Clearing the keys always returns true. If the
    /// provider rejects the keys, the call clears all its keys and returns 400. It also returns 400 if `name` or
    /// `props` is missing. A key with no name, no value, or a too long value also returns 400.
    /// </remarks>
    /// <summary>Save the authorization keys</summary>
    /// <path>api/2.0/settings/authservice</path>
    [Tags("Settings / Authorization")]
    [SwaggerResponse(200, "Whether the provider's keys actually changed", typeof(bool))]
    [SwaggerResponse(400, "The request body cannot be read or has no `name` or `props`, a key has no `name` or `value` or a `value` longer than 4000 characters, or the submitted keys failed the provider's own validation")]
    [SwaggerResponse(402, "The provider is a paid option not covered by the portal's current pricing plan")]
    [SwaggerResponse(403, "The caller has no portal-settings right, or the provider is unknown or its keys cannot be set")]
    [HttpPost("authservice")]
    public async Task<bool> SaveAuthKeys(SaveAuthKeysRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var consumer = consumerFactory.GetByKey<Consumer>(inDto.Name);

        if (!consumer.CanSet)
        {
            throw new SecurityException(Resource.ErrorAccessDenied);
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var saveAvailable = !consumer.Paid || coreBaseSettings.Standalone || (await tenantManager.GetTenantQuotaAsync(tenantId)).ThirdParty;
        if (!SetupInfo.IsVisibleSettings(nameof(ManagementType.ThirdPartyAuthorization))
            || !saveAvailable)
        {
            throw new BillingException(Resource.ErrorNotAllowedOption);
        }

        var changed = false;

        var validateKeyProvider = consumer as IValidateKeysProvider;

        if (inDto.Props.All(r => string.IsNullOrEmpty(r.Value)))
        {
            await consumer.ClearAsync();
            changed = true;
        }
        else
        {
            foreach (var authKey in inDto.Props)
            {
                if (await consumer.GetAsync(authKey.Name) != authKey.Value)
                {
                    await consumer.SetAsync(authKey.Name, authKey.Value);
                    changed = true;
                }
            }
        }

        //TODO: Consumer implementation required (Bug 50606)
        var allPropsIsEmpty = consumer.GetType() == typeof(SmscProvider)
            ? consumer.ManagedKeys.All(key => string.IsNullOrEmpty(consumer[key]))
            : consumer.All(r => string.IsNullOrEmpty(r.Value));

        if (validateKeyProvider != null && !await validateKeyProvider.ValidateKeysAsync() && !allPropsIsEmpty)
        {
            await consumer.ClearAsync();
            throw new ArgumentException(Resource.ErrorBadKeys);
        }

        if (changed)
        {
            messageService.Send(MessageAction.AuthorizationKeysSetting);

            if (consumer is TelegramLoginProvider)
            {
                await userSocketManager.ConnectTelegram(tenantId, authContext.CurrentAccount.ID);
            }

            if (consumer is ExternalDatabaseProvider externalDbProvider)
            {
                await userSocketManager.UpdateExternalDbSettingsAsync(tenantId, externalDbProvider.IsEnabled());
            }
        }

        return changed;
    }

    /// <remarks>
    /// Tests a connection to an external database with the settings of the body. The call saves nothing. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. The
    /// call is read-only. A failed connection is not an HTTP error. The call returns 200 with `success` false and the
    /// reason in `error`. On SaaS, an SQLite database always fails this way.
    /// </remarks>
    /// <summary>Test external database connection</summary>
    /// <path>api/2.0/settings/authservice/externaldb/test</path>
    [Tags("Settings / Authorization")]
    [SwaggerResponse(200, "Connection test result: a success flag and, on failure, an error message", typeof(ConnectionTestResultDto))]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPost("authservice/externaldb/test")]
    public async Task<ConnectionTestResultDto> TestExternalDatabaseConnection(ExternalDatabaseConnectionRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var settings = inDto.Map();

        if (settings.DatabaseTypeEnum == ExternalDatabaseType.Sqlite && !coreBaseSettings.Standalone)
        {
            return ConnectionTestResult.Failure(Resource.ConsumersExternalDbSqliteStandaloneOnly).Map();
        }

        return (await ExternalDatabaseProvider.TestConnectionAsync(settings, storageFactory, tenantManager.GetCurrentTenantId())).Map();
    }

    /// <remarks>
    /// Returns the payment settings of the portal: sales email, purchase URL, license state, and purchase limit.
    /// Requires the EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers
    /// get 403. The call is read-only. It works even when the portal is unpaid, so the caller can find the link to pay.
    /// </remarks>
    /// <summary>Get the payment settings</summary>
    /// <path>api/2.0/settings/payment</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Payment-related settings: sales contact, buy URL, Standalone flag, license, and quota cap", typeof(PaymentSettingsDto))]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [AllowNotPayment]
    [HttpGet("payment")]
    public async Task<PaymentSettingsDto> GetPaymentSettings()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);
        var currentQuota = await tenantManager.GetCurrentTenantQuotaAsync();
        var currentTariff = await tenantExtra.GetCurrentTariffAsync();

        if (!int.TryParse(configuration["core:payment:max-quantity"], out var maxQuotaQuantity))
        {
            maxQuotaQuantity = 999;
        }

        return new PaymentSettingsDto
        {
            SalesEmail = externalResourceSettingsHelper.Common.GetDefaultRegionalFullEntry("paymentemail"),
            BuyUrl = externalResourceSettingsHelper.Site.GetDefaultRegionalFullEntry("buy" + (configuration["license:type"] ?? "enterprise")),
            Standalone = coreBaseSettings.Standalone,
            CurrentLicense = new CurrentLicenseInfo { Trial = currentQuota.Trial, DueDate = currentTariff.DueDate.Date },
            Max = maxQuotaQuantity
        };
    }

    /// <remarks>
    /// Returns whether the portal blocks the developer tools for the user type `user`. The tools are API keys, OAuth
    /// apps, and webhooks. Any signed-in user can call it, including a guest. The call is read-only. To change the
    /// setting, use `POST api/2.0/settings/devtoolsaccess`.
    /// </remarks>
    /// <summary>
    /// Get the Developer Tools access settings
    /// </summary>
    /// <path>api/2.0/settings/devtoolsaccess</path>
    [Tags("Settings / Access to DevTools")]
    [SwaggerResponse(200, "Whether the `User` role is currently restricted from using the developer tools", typeof(TenantDevToolsAccessSettingsDto))]
    [HttpGet("devtoolsaccess")]
    public async Task<TenantDevToolsAccessSettingsDto> GetTenantAccessDevToolsSettings()
    {
        var settings = await settingsManager.LoadAsync<TenantDevToolsAccessSettings>();

        return settings.Map();
    }

    /// <remarks>
    /// Sets whether the portal blocks the developer tools for the user type `user`. The tools are API keys, OAuth
    /// apps, and webhooks. Room admins and DocSpace admins keep access. Requires the EditPortalSettings permission,
    /// which the portal owner and DocSpace admins have. Other callers get 403. The call changes data. You can repeat
    /// it with the same body. The change applies to all users immediately. It returns the saved setting.
    /// </remarks>
    /// <summary>
    /// Set the Developer Tools access settings
    /// </summary>
    /// <path>api/2.0/settings/devtoolsaccess</path>
    [Tags("Security / Access to DevTools")]
    [SwaggerResponse(200, "Saved developer tools access restriction for the `User` role", typeof(TenantDevToolsAccessSettingsDto))]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPost("devtoolsaccess")]
    public async Task<TenantDevToolsAccessSettingsDto> SetTenantDevToolsAccessSettings(TenantDevToolsAccessSettingsRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var settings = new TenantDevToolsAccessSettings { LimitedAccessForUsers = inDto.LimitedAccessForUsers };

        await settingsManager.SaveAsync(settings);

        messageService.Send(MessageAction.DevToolsAccessSettingsChanged);

        return settings.Map();
    }

    /// <remarks>
    /// Returns whether the portal hides its promotional banners from all users. The flag works only on a Standalone
    /// installation, and SaaS portals always show the banners. Any signed-in user can call it, including a guest. The
    /// call is read-only. To change the flag, use `POST api/2.0/settings/banner`.
    /// </remarks>
    /// <summary>
    /// Get the banners visibility
    /// </summary>
    /// <path>api/2.0/settings/banner</path>
    [Tags("Settings / Banners visibility")]
    [SwaggerResponse(200, "Whether the portal's promotional banners are currently hidden", typeof(TenantBannerSettingsDto))]
    [HttpGet("banner")]
    public async Task<TenantBannerSettingsDto> GetTenantBannerSettings()
    {
        var settings = await settingsManager.LoadAsync<TenantBannerSettings>();

        return settings.Map();
    }

    /// <remarks>
    /// Sets whether the portal hides its promotional banners from all users. The flag works only on a Standalone
    /// installation, and SaaS portals always show the banners. If the installation has no Enterprise license, the
    /// call returns 402. Requires the EditPortalSettings permission, which the portal owner and DocSpace admins have.
    /// Other callers get 403. The call changes data. You can repeat it with the same body. It returns the saved
    /// setting.
    /// </remarks>
    /// <summary>
    /// Set the banners visibility
    /// </summary>
    /// <path>api/2.0/settings/banner</path>
    [Tags("Security / Banners visibility")]
    [SwaggerResponse(200, "Saved promotional banners visibility setting", typeof(TenantBannerSettingsDto))]
    [SwaggerResponse(402, "The portal is not an Enterprise installation")]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPost("banner")]
    public async Task<TenantBannerSettingsDto> SetTenantBannerSettings(TenantBannerSettingsRequestDto inDto)
    {
        if (!tenantExtra.Enterprise)
        {
            throw new BillingException(Resource.ErrorNotAllowedOption);
        }

        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var settings = new TenantBannerSettings { Hidden = inDto.Hidden };

        await settingsManager.SaveAsync(settings);

        messageService.Send(MessageAction.BannerSettingsChanged);

        return settings.Map();
    }

    /// <remarks>
    /// Returns whether AI features are turned on for the portal: chat, agents, and vectorization. They are on by
    /// default. Any signed-in user can call it, including a guest. The call is read-only. If AI is turned off, all AI
    /// operations and folders are unavailable to every user.
    /// </remarks>
    /// <summary>
    /// Get the AI access settings
    /// </summary>
    /// <path>api/2.0/settings/ai-access</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Whether AI functionality is currently enabled for the portal", typeof(TenantAiAccessSettingsDto))]
    [HttpGet("ai-access")]
    public async Task<TenantAiAccessSettingsDto> GetTenantAiAccessSettings()
    {
        var settings = await settingsManager.LoadAsync<TenantAiAccessSettings>();

        return settings.Map();
    }

    /// <remarks>
    /// Turns AI features on or off for the whole portal: chat, agents, and vectorization. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. The
    /// call changes data. You can repeat it with the same body. Turning AI off hides the AI agents and AI rooms
    /// folders from all users. AI rooms and their files then return 403, and AI chat operations stop working. The
    /// call deletes nothing, so turning AI on again restores access. It returns the saved setting.
    /// </remarks>
    /// <summary>
    /// Set the AI access settings
    /// </summary>
    /// <path>api/2.0/settings/ai-access</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Saved AI access setting for the portal", typeof(TenantAiAccessSettingsDto))]
    [SwaggerResponse(403, "The caller is not a DocSpace administrator, so the AI access setting cannot be changed")]
    [HttpPost("ai-access")]
    public async Task<TenantAiAccessSettingsDto> SetTenantAiAccessSettings(TenantAiAccessSettingsRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var settings = new TenantAiAccessSettings { Enabled = inDto.Enabled };

        await settingsManager.SaveAsync(settings);

        await quotaSocketManager.ChangeAiAccessSettingsAsync(inDto.Enabled);

        messageService.Send(inDto.Enabled ? MessageAction.AIAccessEnabled : MessageAction.AIAccessDisabled);

        return settings.Map();
    }

    private async Task DemandStatisticPermissionAsync()
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        if (!coreBaseSettings.Standalone
            && !(await tenantManager.GetCurrentTenantQuotaAsync()).Statistic)
        {
            throw new BillingException(Resource.ErrorNotAllowedOption);
        }
    }

    /// <summary>
    /// Reads <c>defaultQuota</c> as a whole number of the 64-bit range, or refuses it with <paramref name="error"/> (400).
    /// A value that is not a JSON number (a string, <c>true</c>, an object) made <c>TryGetInt64</c> throw an
    /// <see cref="InvalidOperationException"/>, which the handler answers with 403; it is the caller's input, as a
    /// fraction is.
    /// </summary>
    private static long ReadDefaultQuota(JsonElement value, string error)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var quota))
        {
            throw new ArgumentException(error);
        }

        return quota;
    }


    /// <remarks>
    /// Returns whether the portal allows invitations of new members and of guests. Anyone can call it without signing
    /// in. The call is read-only. It supports `If-Modified-Since` with the `Last-Modified` value of the last answer.
    /// If nothing changed, it returns 304 with an empty body.
    /// </remarks>
    /// <summary>Get the user invitation settings</summary>
    /// <path>api/2.0/settings/invitationsettings</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Whether inviting new members and new guests is currently allowed", typeof(TenantUserInvitationSettingsDto))]
    [SwaggerResponse(304, "The invitation settings have not changed since the `Last-Modified` value sent back in `If-Modified-Since`; the body is empty")]
    [HttpGet("invitationsettings")]
    [AllowAnonymous]
    public async Task<TenantUserInvitationSettingsDto> GetTenantUserInvitationSettings()
    {
        var settings = await settingsManager.LoadAsync<TenantUserInvitationSettings>(HttpContext.GetIfModifiedSince());

        return HttpContext.TryGetFromCache(settings.LastModified)
            ? null
            : settings.Map();
    }


    /// <remarks>
    /// Sets whether the portal allows invitations of new members and of guests. Requires the EditPortalSettings
    /// permission, which the portal owner and DocSpace admins have. Other callers get 403. The call changes data. You
    /// can repeat it with the same body. Turning invitations off blocks only new ones. Links already sent keep
    /// working, and invited people stay. It returns the saved setting.
    /// </remarks>
    /// <summary>Update the user invitation settings</summary>
    /// <path>api/2.0/settings/invitationsettings</path>
    [Tags("Settings / Common settings")]
    [SwaggerResponse(200, "Saved user invitation settings", typeof(TenantUserInvitationSettingsDto))]
    [SwaggerResponse(403, "The caller has no portal-settings right")]
    [HttpPut("invitationsettings")]
    public async Task<TenantUserInvitationSettingsDto> UpdateInvitationSettings(TenantUserInvitationSettingsRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var settings = new TenantUserInvitationSettings
        {
            AllowInvitingMembers = inDto.AllowInvitingMembers,
            AllowInvitingGuests = inDto.AllowInvitingGuests
        };

        _ = await settingsManager.SaveAsync(settings);

        messageService.Send(MessageAction.InvitationSettingsUpdated);

        return settings.Map();
    }
}
