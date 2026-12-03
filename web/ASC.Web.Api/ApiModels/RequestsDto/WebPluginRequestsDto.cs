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

namespace ASC.Web.Api.ApiModel.RequestsDto;

/// <summary>
/// The state kept for an installed web plugin: whether it runs, and its own settings blob.
/// </summary>
public class WebPluginRequests
{
    /// <summary>
    /// The maximum length of the settings string.
    /// </summary>
    private const int MaxSettingsLength = 4 * 1024;

    /// <summary>
    /// Whether the plugin runs: for the whole portal, or for its owner alone when it is a personal plugin.
    /// </summary>
    /// <example>true</example>
    public bool Enabled { get; set; }

    /// <summary>
    /// The configuration the plugin reads at run time, as a JSON document serialised into a string. Its shape is
    /// defined by the plugin and not by the portal. It replaces whatever was stored rather than merging into it, so
    /// send `{}` when there is nothing to keep.
    /// </summary>
    /// <example>{"theme":"dark","autoSave":true}</example>
    [StringLength(MaxSettingsLength)]
    public required string Settings { get; set; }
}

/// <summary>
/// Which installed web plugin is changed, and the state it is to have.
/// </summary>
public class WebPluginRequestsDto
{
    /// <summary>
    /// The plugin to change, by the manifest name `GET api/2.0/settings/webplugins` publishes as `name`, matched
    /// without regard to case. It is neither the localized display name nor the JavaScript object name in
    /// `pluginName`, so it cannot be read off the interface.
    /// </summary>
    /// <example>example-plugin</example>
    [FromRoute(Name = "name")]
    public required string Name { get; set; }

    /// <summary>
    /// The whole state the plugin is to have afterwards. It replaces what was stored instead of merging into it, so
    /// both the enabled flag and the settings have to be sent every time.
    /// </summary>
    /// <example>{"enabled": true, "settings": "{\"theme\":\"dark\"}"}</example>
    [FromBody]
    public required WebPluginRequests WebPlugin { get; set; }

    /// <summary>
    /// Whether the plugin to change is the calling user's personal plugin rather than a plugin of the portal.
    /// </summary>
    /// <example>false</example>
    [FromQuery(Name = "personal")]
    public bool Personal { get; set; }
}

/// <summary>
/// Which installed web plugin an operation addresses, a portal plugin or one of the caller's personal plugins.
/// </summary>
public class WebPluginNameRequestDto
{
    /// <summary>
    /// The plugin to act on, by the manifest name `GET api/2.0/settings/webplugins` publishes as `name`, matched
    /// without regard to case. It is neither the localized display name nor the JavaScript object name in
    /// `pluginName`.
    /// </summary>
    /// <example>example-plugin</example>
    [FromRoute(Name = "name")]
    public required string Name { get; set; }

    /// <summary>
    /// Whether the plugin addressed is the calling user's personal plugin rather than a plugin of the portal.
    /// </summary>
    /// <example>false</example>
    [FromQuery(Name = "personal")]
    public bool Personal { get; set; }
}

/// <summary>
/// Whether an uploaded plugin package is installed for the whole installation, for this portal, or for the calling
/// user alone.
/// </summary>
public class WebPluginFromFileRequestDto
{
    /// <summary>
    /// Whether the plugin is installed for every portal of the installation rather than only this one. An
    /// installation-wide plugin hides a portal plugin that carries the same name.
    /// </summary>
    /// <example>false</example>
    [FromQuery(Name = "system")]
    public bool System { get; set; }

    /// <summary>
    /// Whether the plugin is installed for the calling user alone rather than for the portal.
    /// </summary>
    /// <example>false</example>
    [FromQuery(Name = "personal")]
    public bool Personal { get; set; }
}

/// <summary>
/// Which portal web plugin is checked against its files in storage.
/// </summary>
public class RefreshWebPluginRequestDto
{
    /// <summary>
    /// The plugin to check, by the manifest name `GET api/2.0/settings/webplugins` publishes as `name`. It is neither
    /// the localized display name nor the JavaScript object name in `pluginName`.
    /// </summary>
    /// <example>example-plugin</example>
    [FromRoute(Name = "name")]
    public required string Name { get; set; }
}

/// <summary>
/// Which installed web plugins are listed.
/// </summary>
public class GetWebPluginsRequestDto
{
    /// <summary>
    /// Which plugins are kept: `true` the ones switched on, `false` the ones switched off. Omitting it lists every
    /// installed plugin whatever its state.
    /// </summary>
    /// <example>true</example>
    [FromQuery(Name = "enabled")]
    public bool? Enabled { get; set; }

    /// <summary>
    /// Whether to list the calling user's personal plugins alone instead of every plugin available to the caller.
    /// </summary>
    /// <example>false</example>
    [FromQuery(Name = "personal")]
    public bool Personal { get; set; }
}

/// <summary>
/// Which page of the members' personal web plugins is listed.
/// </summary>
public class GetMembersWebPluginsRequestDto
{
    /// <summary>
    /// How many plugins one page may hold. The maximum is also the default.
    /// </summary>
    /// <example>100</example>
    [FromQuery(Name = "count")]
    [Range(1, ApiContext.MaxCount)]
    public int Count { get; set; } = ApiContext.DefaultCount;

    /// <summary>
    /// How many plugins to skip before the page begins, in the order of the list. Advance it by `count` to read the
    /// next page.
    /// </summary>
    /// <example>0</example>
    [FromQuery(Name = "startIndex")]
    [Range(0, int.MaxValue)]
    public int StartIndex { get; set; }
}

/// <summary>
/// Which personal web plugin of a member an administrator addresses.
/// </summary>
public abstract class MemberWebPluginRequestDto
{
    /// <summary>
    /// The member who installed the plugin for themselves: the `id` of the `createBy` object that
    /// `GET api/2.0/settings/personalwebplugins/plugins` returns with the plugin.
    /// </summary>
    /// <example>3e2c6a1f-8f1b-4c2e-9a6d-1b2c3d4e5f60</example>
    [FromRoute(Name = "userId")]
    public required Guid UserId { get; set; }

    /// <summary>
    /// The plugin, by the manifest name that `GET api/2.0/settings/personalwebplugins/plugins` publishes as `name`.
    /// </summary>
    /// <example>example-plugin</example>
    [FromRoute(Name = "name")]
    public required string Name { get; set; }
}

/// <summary>
/// Which personal web plugin of a member an administrator deletes.
/// </summary>
public class DeleteMemberWebPluginRequestDto : MemberWebPluginRequestDto;

/// <summary>
/// Which personal web plugin of a member an administrator switches, and whether it is to run.
/// </summary>
public class SetMemberWebPluginRequestDto : MemberWebPluginRequestDto
{
    /// <summary>
    /// The state the plugin is to have for the member.
    /// </summary>
    /// <example>{"enabled": false}</example>
    [FromBody]
    public required SetMemberWebPluginRequest State { get; set; }
}

/// <summary>
/// The state an administrator sets for a personal web plugin of a member.
/// </summary>
public class SetMemberWebPluginRequest
{
    /// <summary>
    /// Whether the plugin is switched on for the member.
    /// </summary>
    /// <example>false</example>
    public bool Enabled { get; set; }
}
