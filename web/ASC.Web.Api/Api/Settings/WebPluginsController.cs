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

namespace ASC.Web.Api.Controllers.Settings;

[ApiEndpoint(Template = "webplugins")]
public class WebPluginsController(
    IFusionCache fusionCache,
    WebItemManager webItemManager,
    PermissionContext permissionContext,
    WebPluginManager webPluginManager,
    WebPluginConfigSettings webPluginConfigSettings,
    TenantManager tenantManager,
    MessageService messageService,
    CspSettingsHelper cspSettingsHelper,
    WebPluginMapper mapper,
    ILogger<WebPluginsController> logger)
    : BaseSettingsController(fusionCache, webItemManager)
{
    /// <remarks>
    /// Installs a web plugin from an uploaded package and switches it on. Without `personal`, the plugin serves the
    /// portal. With `personal` set to true, it serves the caller alone. Send a `.zip` archive with `config.json` and
    /// `plugin.js` as `multipart/form-data`. Requires the EditPortalSettings permission, which the portal owner and
    /// DocSpace admins have. Other callers get 403. With `personal` set to true, any signed-in user can call it, except
    /// a guest. A guest gets 403. The call also returns 403 while the installation turns off web plugins or their
    /// upload. With `personal`, it also returns 403 while the installation turns off personal plugins. While the portal
    /// limits developer tools to DocSpace admins, a personal upload by any other caller returns 403 too. The personal
    /// plugins installed before keep working, and their owner can only switch them off or delete them. With `system` set to true, a
    /// standalone installation installs an installation-wide plugin. Elsewhere `system` returns 403. An installation-wide
    /// upload returns 400 while a portal plugin of any portal has its `name` or `pluginName`. A package that keeps
    /// the `name` and `pluginName` of an installed installation-wide plugin is accepted. The check skips a portal whose
    /// plugins cannot be read. It also misses a portal plugin uploaded at the same time. With both `system`
    /// and `personal`, the call returns 400. The call changes data and can be repeated. A package with an installed
    /// name replaces its files and keeps its settings. A portal plugin's domains go into the portal Content Security
    /// Policy. A personal plugin's domains apply to the caller's pages only. Domains that would make the header too large
    /// return 403. The call then changes nothing. A concurrent portal policy change can still give 403 after the
    /// install. A personal upload still succeeds when the check fails or a concurrent change overtakes it. The
    /// caller's pages then get the portal header. A personal plugin whose `cspDomains` lists an invalid address or is
    /// too long returns 400. A bad package or manifest returns 400. The call also returns 400 when another portal or
    /// installation-wide plugin uses the `pluginName`. For a personal plugin, it also returns 400 when another personal
    /// plugin of the caller uses that name. A portal or personal plugin with the `name` of an installation-wide plugin
    /// also returns 400. A personal plugin with the `name` of a portal plugin returns 400 too. A new plugin returns 400
    /// at 100 portal plugins or 10 personal ones by default. A request that carries the session cookie or Basic
    /// credentials must come from a portal page. Otherwise the call returns 403. A script uses a Bearer token or an API
    /// key without the session cookie. With `personal`, the call returns 409 while another change of the caller's
    /// personal plugins is still running. A failure after the upload started to store the package returns 500. The
    /// plugin may or may not be installed then. The call can be repeated.
    /// </remarks>
    /// <summary>Add a web plugin</summary>
    /// <path>api/2.0/settings/webplugins</path>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "The installed web plugin, enabled, with the `url` its script is served from", typeof(WebPluginDto))]
    [SwaggerResponse(400, "The uploaded package is missing, more than one file was sent, the package is of the wrong type, empty or too large, the archive or its manifest is rejected, another portal or installation-wide plugin, or another personal plugin of the caller for a personal upload, uses its `pluginName`, a portal plugin takes the `name` of an installation-wide plugin, an installation-wide upload takes the `name` or `pluginName` of a portal plugin of any portal, a personal plugin takes the `name` or `pluginName` of a portal or installation-wide plugin or its `cspDomains` lists an invalid address or is too long, `personal` is combined with `system`, or the portal or the caller already holds the maximum number of plugins")]
    [SwaggerResponse(403, "The caller has no portal-settings right, or for a personal plugin is a guest, personal plugins are switched off for the installation, or the portal limits developer tools to DocSpace admins and the caller is not one; the request is not a form, the request carries the session cookie or Basic credentials and does not come from a portal page, web plugins or plugin uploads are switched off for the installation, `system` was requested outside a standalone installation, or the domains the plugin declares would push the Content Security Policy header over its size limit")]
    [SwaggerResponse(409, "Another change of the personal web plugins of the same member is still in progress; nothing was changed, and the call can be repeated")]
    [SwaggerResponse(500, "The upload failed after it started to store the package; the plugin may or may not be installed, and the call can be repeated")]
    [HttpPost("")]
    public async Task<WebPluginDto> AddWebPluginFromFile(WebPluginFromFileRequestDto inDto)
    {
        await DemandSameOriginRequestAsync();

        if (inDto.Personal)
        {
            await webPluginManager.DemandPersonalWebPluginsAsync(upload: true);
        }
        else
        {
            await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);
        }

        if (HttpContext.Request.Form.Files == null || HttpContext.Request.Form.Files.Count == 0)
        {
            throw new ArgumentException(Resource.ErrorWebPluginNoInputFile);
        }

        if (HttpContext.Request.Form.Files.Count > 1)
        {
            throw new ArgumentException(Resource.ErrorWebPluginToManyInputFiles);
        }

        var file = HttpContext.Request.Form.Files[0] ?? throw new ArgumentException(Resource.ErrorWebPluginNoInputFile);

        var tenant = tenantManager.GetCurrentTenant();

        var domainsBefore = inDto.Personal ? await GetPersonalCspDomainsAsync(tenant.Id) : null;

        var webPlugin = await webPluginManager.AddWebPluginFromFileAsync(tenant.Id, file, inDto.System, inDto.Personal, inDto.Personal ? DemandPersonalCspFitsAsync : DemandCspFitsAsync);

        messageService.Send(MessageAction.WebpluginUploaded, MessageTarget.Create($"{webPlugin.PluginName}{webPlugin.Version}"), webPlugin.Name);

        if (inDto.Personal)
        {
            await SyncPersonalCspAsync(tenant.Id, domainsBefore);
        }
        else
        {
            await ResetPersonalCspAsync();
            await ChangeCspSettings(webPlugin, webPlugin.Enabled);
        }

        var outDto = await mapper.ToDtoManual(webPlugin);

        return outDto;
    }

    /// <remarks>
    /// Returns the web plugins available to the caller. The installation-wide plugins come first, then the portal
    /// plugins, then the caller's personal plugins. The list leaves out a portal plugin with the name of an
    /// installation-wide plugin. It also leaves out a personal plugin whose `name` or `pluginName` an installation-wide
    /// or portal plugin already uses. With `personal` set to true, the call returns only the caller's personal plugins,
    /// the hidden ones included. Any signed-in user can call it. With `personal`, a guest gets 403. With `personal`,
    /// every caller also gets 403 while the installation turns off personal plugins. If the installation turns off web
    /// plugins, the call returns 403. The call is read-only, except that it switches off a plugin whose stored settings
    /// cannot be decrypted. Without `personal`, it refreshes the caller's personal Content Security Policy. It also
    /// sets or clears the `asc_personal_csp` cookie that `GET api/2.0/security/csp` reads. Each entry includes the
    /// `enabled` state and the `settings` stored for the plugin. The `personal` field marks the caller's own. With
    /// `enabled` set, the call returns only the plugins in that state. An empty list means that there are no plugins of
    /// this kind. The list has no paging. It holds at most 100 portal and installation-wide plugins by default. To get
    /// one plugin, use `GET api/2.0/settings/webplugins/{name}`.
    /// </remarks>
    /// <summary>Get web plugins</summary>
    /// <path>api/2.0/settings/webplugins</path>
    /// <collection>list</collection>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "The web plugins available to the caller, the installation-wide ones first and the personal ones last", typeof(IEnumerable<WebPluginDto>))]
    [SwaggerResponse(403, "Web plugins are switched off for the installation, or `personal=true` was sent by a guest or while personal plugins are switched off for the installation")]
    [HttpGet("")]
    public async Task<IEnumerable<WebPluginDto>> GetWebPlugins(GetWebPluginsRequestDto inDto)
    {
        var tenant = tenantManager.GetCurrentTenant();

        var sessionKey = !inDto.Personal && webPluginConfigSettings.Personal ? await GetSessionKeyAsync() : null;

        var webPlugins = inDto.Personal
            ? await webPluginManager.GetPersonalWebPluginsAsync(tenant.Id)
            : await webPluginManager.GetAvailableWebPluginsAsync(tenant.Id);

        if (!inDto.Personal)
        {
            await SyncPersonalCspAsync(sessionKey, WebPluginManager.GetPersonalCspDomains(webPlugins));
        }

        List<WebPluginDto> outDto = [];
        foreach (var webPlugin in webPlugins)
        {
            outDto.Add(await mapper.ToDtoManual(webPlugin));
        }

        if (inDto.Enabled.HasValue)
        {
            outDto = outDto.Where(i => i.Enabled == inDto.Enabled).ToList();
        }

        return outDto;
    }

    /// <remarks>
    /// Returns one web plugin by its manifest name. Without `personal`, the call searches the portal plugins,
    /// including the installation-wide ones. With `personal` set to true, it searches only the caller's personal
    /// plugins. Take the name from the `name` field of `GET api/2.0/settings/webplugins`. The call ignores the case of
    /// the name. Any signed-in user can call it. With `personal`, a guest gets 403. With `personal`, every caller also gets
    /// 403 while the installation turns off personal plugins. If the installation turns off web plugins, the call returns 403. The call is
    /// read-only, except that it switches off a plugin whose stored settings cannot be decrypted. The response
    /// includes the `enabled` state and the `settings` stored for the plugin. If no
    /// plugin has this name, the call returns 404. To change the state of the plugin, use
    /// `PUT api/2.0/settings/webplugins/{name}`.
    /// </remarks>
    /// <summary>Get a web plugin by name</summary>
    /// <path>api/2.0/settings/webplugins/{name}</path>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "The requested web plugin with the state stored for it", typeof(WebPluginDto))]
    [SwaggerResponse(403, "Web plugins are switched off for the installation, or `personal=true` was sent by a guest or while personal plugins are switched off for the installation")]
    [SwaggerResponse(404, "No web plugin with this manifest name is installed at the level asked for")]
    [HttpGet("{name}")]
    public async Task<WebPluginDto> GetWebPlugin(WebPluginNameRequestDto inDto)
    {
        var tenant = tenantManager.GetCurrentTenant();

        var webPlugin = inDto.Personal
            ? await webPluginManager.GetPersonalWebPluginByNameAsync(tenant.Id, inDto.Name)
            : await webPluginManager.GetWebPluginByNameAsync(tenant.Id, inDto.Name);

        var outDto = await mapper.ToDtoManual(webPlugin);

        return outDto;
    }

    /// <remarks>
    /// Switches an installed web plugin on or off and saves its settings string. Without `personal`, it changes a
    /// portal plugin. With `personal` set to true, it changes one of the caller's personal plugins. Take the name, in
    /// any case, from the `name` field of `GET api/2.0/settings/webplugins`. Requires the EditPortalSettings
    /// permission, which the portal owner and DocSpace admins have. Other callers get 403. With `personal` set to true,
    /// any signed-in user can call it, except a guest. A guest gets 403. The call also returns 403 while the
    /// installation turns off web plugins. With `personal`, it also returns 403 while the installation turns off
    /// personal plugins. While the portal limits developer tools to DocSpace admins, other callers can only switch a
    /// personal plugin off. A call with `enabled` true or with other settings returns 403.
    /// The call changes data. The body replaces the stored state and settings, so you can repeat the
    /// call with the same body. Switching a portal plugin on adds its manifest domains to the portal Content Security Policy. Switching it
    /// off removes them. Switching a plugin on can add domains that make a policy header too large. Then the call
    /// returns 403 and changes nothing. A concurrent portal policy change can still give 403 after the switch. A
    /// personal switch-on still succeeds when the check fails or a concurrent change overtakes it. The caller's pages
    /// then get the portal header. A personal plugin keeps its state for the caller alone. The call returns
    /// 400 if the body has no `settings` or `settings` is too long. If no plugin has this name, the call returns 404. To install a plugin, use
    /// `POST api/2.0/settings/webplugins`.
    /// With `personal`, the call returns 409 while another change of the caller's personal plugins is still running.
    /// </remarks>
    /// <summary>Update a web plugin</summary>
    /// <path>api/2.0/settings/webplugins/{name}</path>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "The state and the settings of the web plugin are saved")]
    [SwaggerResponse(400, "The request body cannot be read or has no `settings`, or `settings` is longer than 4096 characters")]
    [SwaggerResponse(403, "The caller has no portal-settings right; for a personal plugin, the caller is a guest, personal plugins are switched off for the installation, or the portal limits developer tools to DocSpace admins and a caller who is not one sends `enabled` true or other settings; web plugins are switched off for the installation; or switching the plugin on would push the Content Security Policy header over its size limit")]
    [SwaggerResponse(404, "No web plugin with this manifest name is installed at the level asked for")]
    [SwaggerResponse(409, "Another change of the personal web plugins of the same member is still in progress; nothing was changed, and the call can be repeated")]
    [HttpPut("{name}")]
    public async Task UpdateWebPlugin(WebPluginRequestsDto inDto)
    {
        if (!inDto.Personal)
        {
            await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);
        }

        var tenant = tenantManager.GetCurrentTenant();

        var domainsBefore = inDto.Personal ? await GetPersonalCspDomainsAsync(tenant.Id) : null;

        var webPlugin = await webPluginManager.UpdateWebPluginAsync(tenant.Id, inDto.Name, inDto.WebPlugin.Enabled, inDto.WebPlugin.Settings, inDto.Personal,
            !inDto.WebPlugin.Enabled ? null : inDto.Personal ? DemandPersonalCspFitsAsync : DemandCspFitsAsync);

        messageService.Send(MessageAction.WebpluginUpdated, MessageTarget.Create($"{webPlugin.PluginName}{webPlugin.Version}"), webPlugin.Name);

        if (inDto.Personal)
        {
            await SyncPersonalCspAsync(tenant.Id, domainsBefore);
        }
        else
        {
            await ChangeCspSettings(webPlugin, inDto.WebPlugin.Enabled);
        }
    }

    /// <remarks>
    /// Reloads a web plugin whose files someone replaced in storage without an upload. For example, a deployment can
    /// put a new version of an installation-wide plugin in storage. Take the name from the `name` field of
    /// `GET api/2.0/settings/webplugins`. The call ignores the case of the name. Requires the EditPortalSettings
    /// permission, which the portal owner and DocSpace admins have. Other callers get 403. If the installation turns
    /// off web plugins, the call also returns 403. The call compares the version it serves with the `version` of the
    /// manifest in storage. The server reloads the plugin list if they differ or the plugin appeared or disappeared.
    /// For an installation-wide plugin, it reloads the list of every portal. The call changes data only when it reloads
    /// the list, so you can repeat it. It does not change the stored state, the settings, or the portal Content
    /// Security Policy. After a reload, the members of this portal get their personal policy computed anew. The call
    /// does not check personal plugins. The call returns the plugin as the portal serves it after the check. If no
    /// plugin has this name after the check, the call returns 404. To install a new version, use `POST
    /// api/2.0/settings/webplugins`.
    /// </remarks>
    /// <summary>Refresh a web plugin</summary>
    /// <path>api/2.0/settings/webplugins/{name}/refresh</path>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "The web plugin as served after the version check", typeof(WebPluginDto))]
    [SwaggerResponse(403, "The caller has no portal-settings right, or web plugins are switched off for the installation")]
    [SwaggerResponse(404, "No web plugin with this manifest name is available in the portal after the check")]
    [HttpPut("{name}/refresh")]
    public async Task<WebPluginDto> RefreshWebPlugin(RefreshWebPluginRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var tenant = tenantManager.GetCurrentTenant();

        var (webPlugin, refreshed) = await webPluginManager.RefreshWebPluginAsync(tenant.Id, inDto.Name);

        if (refreshed)
        {
            await ResetPersonalCspAsync();
        }

        var outDto = await mapper.ToDtoManual(webPlugin);

        return outDto;
    }

    /// <remarks>
    /// Deletes a web plugin together with the files of its package. Without `personal`, it deletes a portal plugin.
    /// With `personal` set to true, it deletes one of the caller's personal plugins. A portal plugin of the same name
    /// stays installed. Take the name, in any case, from the `name` field of `GET api/2.0/settings/webplugins`.
    /// Requires the EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get
    /// 403. With `personal` set to true, any signed-in user can call it, except a guest. A guest gets 403. The call
    /// also returns 403 while the installation turns off web plugins. With `personal`, it also returns 403 while the
    /// installation turns off personal plugins. A portal plugin also needs the installation to allow plugin deletion. A
    /// plugin with `system` set to true is installation-wide. Only a standalone installation can delete it, from every
    /// portal. Elsewhere the call returns 403. The call cannot be undone. It deletes the stored state and settings of
    /// the plugin. For a portal plugin, it also removes its domains from the portal Content Security Policy. Uploading
    /// the package again with `POST api/2.0/settings/webplugins` restores the plugin without its old settings. If no
    /// plugin has this name or its files are missing, the call returns 404. A repeated call also returns 404.
    /// With `personal`, the call returns 409 while another change of the caller's personal plugins is still running.
    /// </remarks>
    /// <summary>Delete a web plugin</summary>
    /// <path>api/2.0/settings/webplugins/{name}</path>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "The web plugin and the files of its package are removed")]
    [SwaggerResponse(403, "Web plugins are switched off; for a portal plugin, plugin deletion is switched off, the caller has no portal-settings right, or the plugin is installation-wide outside a standalone installation; or for a personal plugin, the caller is a guest or personal plugins are switched off for the installation")]
    [SwaggerResponse(404, "No web plugin with this manifest name is installed at the level asked for, or the files of its package are missing from storage")]
    [SwaggerResponse(409, "Another change of the personal web plugins of the same member is still in progress; nothing was changed, and the call can be repeated")]
    [HttpDelete("{name}")]
    public async Task DeleteWebPlugin(WebPluginNameRequestDto inDto)
    {
        if (!inDto.Personal)
        {
            await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);
        }

        var tenant = tenantManager.GetCurrentTenant();

        var domainsBefore = inDto.Personal ? await GetPersonalCspDomainsAsync(tenant.Id) : null;

        var webPlugin = await webPluginManager.DeleteWebPluginAsync(tenant.Id, inDto.Name, inDto.Personal);

        messageService.Send(MessageAction.WebpluginDeleted, MessageTarget.Create($"{webPlugin.PluginName}{webPlugin.Version}"), webPlugin.Name);

        if (inDto.Personal)
        {
            await SyncPersonalCspAsync(tenant.Id, domainsBefore);
        }
        else
        {
            await ResetPersonalCspAsync();
            await ChangeCspSettings(webPlugin, false);
        }
    }

    private async Task DemandSameOriginRequestAsync()
    {
        var ambientCredentials = Request.Cookies.ContainsKey(CookiesManager.AuthCookiesName) ||
                                 Request.Headers.Authorization.ToString().StartsWith("Basic ", StringComparison.OrdinalIgnoreCase);

        if (!ambientCredentials)
        {
            return;
        }

        var fetchSite = Request.Headers["Sec-Fetch-Site"].ToString();

        var sameOrigin = fetchSite.Length > 0
            ? fetchSite is "same-origin" or "none"
            : await IsPortalOriginAsync(Request.Headers.Origin.ToString());

        if (!sameOrigin)
        {
            throw new SecurityException("The request comes from another origin");
        }
    }

    private async Task<bool> IsPortalOriginAsync(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            return false;
        }

        if (originUri.Host.Equals(Request.Host.Host, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var originTenant = await tenantManager.GetTenantAsync(originUri.Host, false);

        return originTenant?.Id == tenantManager.GetCurrentTenantId();
    }

    private async Task<List<string>> GetPersonalCspDomainsAsync(int tenantId, WebPlugin switchedOn = null)
    {
        try
        {
            return await webPluginManager.GetPersonalCspDomainsAsync(tenantId, switchedOn);
        }
        catch (Exception e)
        {
            logger.WarningPersonalCspDomainsNotRead(e);

            return null;
        }
    }

    private async Task SyncPersonalCspAsync(int tenantId, List<string> domainsBefore)
    {
        try
        {
            var domains = await GetPersonalCspDomainsAsync(tenantId);

            if (CspSettingsHelper.PersonalDomainsChanged(domainsBefore, domains))
            {
                await cspSettingsHelper.ResetPersonalAsync();
            }

            if (domains == null)
            {
                return;
            }

            var sessionKey = await cspSettingsHelper.GetSessionKeyAsync();

            var domainsUnderKey = await GetPersonalCspDomainsAsync(tenantId);

            if (domainsUnderKey == null)
            {
                return;
            }

            await WritePersonalCspAsync(sessionKey, domainsUnderKey);
        }
        catch (Exception e)
        {
            logger.WarningPersonalCspNotUpdated(e);
        }
    }

    private async Task SyncPersonalCspAsync(string sessionKey, List<string> personalCspDomains)
    {
        try
        {
            await WritePersonalCspAsync(sessionKey, personalCspDomains);
        }
        catch (Exception e)
        {
            if (await cspSettingsHelper.TakeLogTurnAsync("personal-csp-not-updated"))
            {
                logger.WarningPersonalCspNotUpdated(e);
            }
        }
    }

    private async Task<string> GetSessionKeyAsync()
    {
        try
        {
            return await cspSettingsHelper.GetSessionKeyAsync();
        }
        catch (Exception e)
        {
            if (await cspSettingsHelper.TakeLogTurnAsync("session-csp-key-not-read"))
            {
                logger.WarningSessionCspKeyNotRead(e);
            }

            return null;
        }
    }

    private async Task WritePersonalCspAsync(string sessionKey, List<string> personalCspDomains)
    {
        if (personalCspDomains.Count == 0)
        {
            DeletePersonalCspCookie();

            return;
        }

        string headerValue;

        try
        {
            headerValue = await cspSettingsHelper.CreateSessionHeaderAsync(personalCspDomains);
        }
        catch (CspHeaderTooLargeException e)
        {
            if (await cspSettingsHelper.TakeLogTurnAsync("personal-csp-too-large"))
            {
                logger.WarningPersonalCspTooLarge(e);
            }

            DeletePersonalCspCookie();

            return;
        }

        Response.Cookies.Append(WebPluginManager.PersonalCspCookieName, "1", new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.UtcNow.AddYears(1)
        });

        await cspSettingsHelper.SaveSessionHeaderAsync(sessionKey, headerValue);
    }

    private async Task ResetPersonalCspAsync()
    {
        try
        {
            await cspSettingsHelper.ResetPersonalAsync();
        }
        catch (Exception e)
        {
            logger.WarningPersonalCspNotUpdated(e);
        }
    }

    private void DeletePersonalCspCookie()
    {
        if (Request.Cookies.ContainsKey(WebPluginManager.PersonalCspCookieName))
        {
            Response.Cookies.Delete(WebPluginManager.PersonalCspCookieName);
        }
    }

    private async Task DemandCspFitsAsync(WebPlugin plugin)
    {
        if (string.IsNullOrEmpty(plugin.CspDomains))
        {
            return;
        }

        await cspSettingsHelper.DemandHeaderFitsAsync(await GetCspDomainsAsync(plugin, true));
    }

    private async Task DemandPersonalCspFitsAsync(WebPlugin plugin)
    {
        if (string.IsNullOrEmpty(plugin.CspDomains))
        {
            return;
        }

        var tenantId = tenantManager.GetCurrentTenantId();
        var domainsBefore = await GetPersonalCspDomainsAsync(tenantId);
        var domainsAfter = await GetPersonalCspDomainsAsync(tenantId, plugin);

        if (!CspSettingsHelper.PersonalDomainsAdded(domainsBefore, domainsAfter))
        {
            return;
        }

        try
        {
            _ = await cspSettingsHelper.CreateSessionHeaderAsync(domainsAfter);
        }
        catch (Exception e) when (e is not CspHeaderTooLargeException)
        {
            logger.WarningPersonalCspNotChecked(e);
        }
    }

    private async Task ChangeCspSettings(WebPlugin plugin, bool enabled)
    {
        if (string.IsNullOrEmpty(plugin.CspDomains))
        {
            return;
        }

        _ = await cspSettingsHelper.SaveAsync(await GetCspDomainsAsync(plugin, enabled));
    }

    private async Task<IEnumerable<string>> GetCspDomainsAsync(WebPlugin plugin, bool enabled)
    {
        var settings = await cspSettingsHelper.LoadAsync();

        var domains = plugin.CspDomains.Split(',');

        var currentDomains = settings.Domains?.ToList() ?? [];

        if (enabled)
        {
            currentDomains.AddRange(domains);
        }
        else
        {
            _ = currentDomains.RemoveAll(x => domains.Contains(x));
        }

        return currentDomains.Distinct();
    }
}