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

[ApiEndpoint(Template = "personalwebplugins")]
public class PersonalWebPluginsController(
    IFusionCache fusionCache,
    WebItemManager webItemManager,
    ApiContext apiContext,
    PermissionContext permissionContext,
    WebPluginManager webPluginManager,
    MessageService messageService,
    CspSettingsHelper cspSettingsHelper,
    TenantManager tenantManager,
    UserManager userManager,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    WebPluginMapper mapper,
    ILogger<PersonalWebPluginsController> logger)
    : BaseSettingsController(fusionCache, webItemManager)
{
    /// <remarks>
    /// Returns the personal web plugins that the members of the portal installed for themselves. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. The call
    /// also returns 403 while the installation turns off web plugins. The call is read-only. The list includes
    /// plugins hidden by a portal plugin, and the plugins kept while the installation turns off personal plugins. It
    /// also includes the
    /// plugins of deleted members. It is empty when the installation keeps no storage for personal plugins. The plugins
    /// come without the `settings` field. The `enabled` field is the state stored for the member. A plugin hidden by a
    /// portal plugin keeps that state but does not run. The list is ordered by `name`, then by the member's ID. The
    /// call pages with `startIndex` and `count`, up to 100 plugins a page. The response gives the number of all the
    /// members' plugins in `total`. If `count` or `startIndex` is out of its range, the call returns 400. After a portal restore,
    /// the list may not include the restored plugins for up to an hour. An upload of a new personal
    /// plugin is refused once its member holds the limit, 10 plugins by default. To switch a plugin off for its member, use
    /// `PUT api/2.0/settings/personalwebplugins/plugins/{userId}/{name}`.
    /// </remarks>
    /// <summary>List members' web plugins</summary>
    /// <path>api/2.0/settings/personalwebplugins/plugins</path>
    /// <collection>list</collection>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "One page of the personal web plugins of all members, each with its member in `createBy`, with the total count reported beside them", typeof(IEnumerable<MemberWebPluginDto>))]
    [SwaggerResponse(400, "The `count` or `startIndex` is outside its allowed range")]
    [SwaggerResponse(403, "The caller has no portal-settings right, or the installation turns off web plugins")]
    [HttpGet("plugins")]
    public async Task<IEnumerable<MemberWebPluginDto>> GetMembersWebPlugins(GetMembersWebPluginsRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var (webPlugins, total) = await webPluginManager.GetMembersWebPluginsAsync(tenantManager.GetCurrentTenantId(), inDto.StartIndex, inDto.Count);

        apiContext.SetTotalCount(total);

        Dictionary<Guid, (UserInfo User, EmployeeType Type)> members = [];
        List<MemberWebPluginDto> outDto = [];
        foreach (var webPlugin in webPlugins)
        {
            outDto.Add(await ToMemberDtoAsync(webPlugin, members));
        }

        return outDto;
    }

    /// <remarks>
    /// Switches a personal web plugin of a member on or off for that member. Take the member from `createBy` and the
    /// name from `name` of `GET api/2.0/settings/personalwebplugins/plugins`. Requires the EditPortalSettings
    /// permission, which the portal owner and DocSpace admins have. Other callers get 403. The call also returns 403
    /// while the installation turns off web plugins. It works on the plugins of every member, the owner included. The
    /// call changes data, and you can repeat it with the same body. A call that keeps the state changes nothing.
    /// The call ignores the case of the name. It keeps the settings the member saved. The member can switch the
    /// plugin on again. A member who is not a DocSpace admin cannot switch it on again while the portal limits
    /// developer tools to administrators. A guest cannot either, and no member can while the installation turns off
    /// personal plugins. The call returns 400 if `userId` is not a valid GUID or the body
    /// cannot be read. It returns 404 if the member has no plugin with this name. To remove the plugin, use
    /// `DELETE api/2.0/settings/personalwebplugins/plugins/{userId}/{name}`.
    /// The call returns 409 while another change of the member's personal plugins is still running.
    /// </remarks>
    /// <summary>Switch a member's web plugin</summary>
    /// <path>api/2.0/settings/personalwebplugins/plugins/{userId}/{name}</path>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "The personal web plugin of the member after the change", typeof(MemberWebPluginDto))]
    [SwaggerResponse(400, "The member identifier is not a valid GUID, or the request body cannot be read")]
    [SwaggerResponse(403, "The caller has no portal-settings right, or the installation turns off web plugins")]
    [SwaggerResponse(404, "The member has no personal web plugin with this manifest name")]
    [SwaggerResponse(409, "Another change of the personal web plugins of the same member is still in progress; nothing was changed, and the call can be repeated")]
    [HttpPut("plugins/{userId}/{name}")]
    public async Task<MemberWebPluginDto> SetMemberWebPlugin(SetMemberWebPluginRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var (webPlugin, changed) = await webPluginManager.SetMemberWebPluginEnabledAsync(tenantManager.GetCurrentTenantId(), inDto.UserId, inDto.Name, inDto.State.Enabled);

        if (changed)
        {
            await SendMemberWebPluginAuditAsync(MessageAction.PersonalWebPluginUpdated, inDto.UserId, webPlugin);

            await webPluginManager.SendPersonalWebPluginChangeAsync(inDto.UserId, webPlugin.Name, webPlugin.Enabled);

            await ResetPersonalCspAsync(webPlugin);
        }

        return await ToMemberDtoAsync(webPlugin, []);
    }

    private async Task<MemberWebPluginDto> ToMemberDtoAsync(WebPlugin webPlugin, Dictionary<Guid, (UserInfo User, EmployeeType Type)> members)
    {
        if (!members.TryGetValue(webPlugin.CreateBy, out var member))
        {
            var user = await userManager.GetUsersAsync(webPlugin.CreateBy, false);
            member = (user, await userManager.GetUserTypeAsync(user.Removed ? ASC.Core.Users.Constants.LostUser : user));
            members.Add(webPlugin.CreateBy, member);
        }

        var isOwner = webPlugin.CreateBy == tenantManager.GetCurrentTenant().OwnerId;

        return await mapper.ToMemberDtoManual(webPlugin, member.User, member.Type, isOwner);
    }

    /// <remarks>
    /// Deletes a personal web plugin of a member together with the files of its package. Take the member from
    /// `createBy` and the name from `name` of `GET api/2.0/settings/personalwebplugins/plugins`. Requires the
    /// EditPortalSettings permission, which the portal owner and DocSpace admins have. Other callers get 403. The call
    /// also returns 403 while the installation turns off web plugins. It works on the plugins of every member, the
    /// owner included. It also works while the installation forbids deleting the portal's own plugins. The call ignores
    /// the case of the name. The call cannot be undone. It also deletes the state and the settings the member stored for the plugin. The call returns 400 if
    /// `userId` is not a valid GUID. It returns 404 if the member has no plugin with this name. A repeated call
    /// returns 404 too.
    /// The call returns 409 while another change of the member's personal plugins is still running.
    /// </remarks>
    /// <summary>Delete a member's web plugin</summary>
    /// <path>api/2.0/settings/personalwebplugins/plugins/{userId}/{name}</path>
    [Tags("Settings / Webplugins")]
    [SwaggerResponse(200, "The personal web plugin of the member and the files of its package are removed")]
    [SwaggerResponse(400, "The member identifier is not a valid GUID")]
    [SwaggerResponse(403, "The caller has no portal-settings right, or the installation turns off web plugins")]
    [SwaggerResponse(404, "The member has no personal web plugin with this manifest name")]
    [SwaggerResponse(409, "Another change of the personal web plugins of the same member is still in progress; nothing was changed, and the call can be repeated")]
    [HttpDelete("plugins/{userId}/{name}")]
    public async Task DeleteMemberWebPlugin(DeleteMemberWebPluginRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(SecurityConstants.EditPortalSettings);

        var webPlugin = await webPluginManager.DeleteMemberWebPluginAsync(tenantManager.GetCurrentTenantId(), inDto.UserId, inDto.Name);

        await SendMemberWebPluginAuditAsync(MessageAction.PersonalWebPluginDeleted, inDto.UserId, webPlugin);

        await webPluginManager.SendPersonalWebPluginChangeAsync(inDto.UserId, webPlugin.Name, false);

        await ResetPersonalCspAsync(webPlugin);
    }

    private async Task SendMemberWebPluginAuditAsync(MessageAction action, Guid userId, WebPlugin webPlugin)
    {
        try
        {
            var user = await userManager.GetUsersAsync(userId, false);

            messageService.Send(action, MessageTarget.Create(userId), webPlugin.Name, user.DisplayUserName(false, displayUserSettingsHelper));
        }
        catch (Exception e)
        {
            logger.WarningMemberWebPluginAuditNotSent(e);
        }
    }

    private async Task ResetPersonalCspAsync(WebPlugin webPlugin)
    {
        if (string.IsNullOrWhiteSpace(webPlugin.CspDomains))
        {
            return;
        }

        try
        {
            await cspSettingsHelper.ResetPersonalAsync();
        }
        catch (Exception e)
        {
            logger.WarningPersonalCspNotUpdated(e);
        }
    }
}
