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

namespace ASC.Web.Core.Log;

internal static partial class WebPluginManagerLogger
{
    [LoggerMessage(LogLevel.Warning, "Failed to send the change of the web plugin {name}")]
    public static partial void WarningWebPluginChangeNotSent(this ILogger logger, string name, Exception exception);

    [LoggerMessage(LogLevel.Warning, "{key} is not a list of extensions, the asset extensions {extensions} are allowed")]
    public static partial void WarningAssetExtensionsNotAList(this ILogger logger, string key, string extensions);

    [LoggerMessage(LogLevel.Warning, "{key} is 0, its default is used")]
    public static partial void WarningZeroReadAsDefault(this ILogger logger, string key);

    [LoggerMessage(LogLevel.Warning, "The upload of the web plugin package {fileName} failed")]
    public static partial void WarningWebPluginUploadFailed(this ILogger logger, string fileName, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The storage module {module} is not configured, personal web plugins are unavailable")]
    public static partial void WarningPersonalStorageModuleMissing(this ILogger logger, string module);

    [LoggerMessage(LogLevel.Warning, "{key} is \"{value}\", read as {extension}")]
    public static partial void WarningExtensionReadAs(this ILogger logger, string key, string value, string extension);

    [LoggerMessage(LogLevel.Warning, "{key} is \"{value}\", which is not a file extension; {extension} is used")]
    public static partial void WarningExtensionReadAsDefault(this ILogger logger, string key, string value, string extension);

    [LoggerMessage(LogLevel.Warning, "{key} lists \"{value}\", which is not a file extension; it is skipped")]
    public static partial void WarningAssetExtensionSkipped(this ILogger logger, string key, string value);

    [LoggerMessage(LogLevel.Warning, "Failed to clean up after a web plugin upload")]
    public static partial void WarningWebPluginUploadCleanupFailed(this ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The lock {lockKey} of a member's personal web plugins was not taken within its timeout")]
    public static partial void WarningOwnerLockNotTaken(this ILogger logger, string lockKey, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The web plugins of the portal {tenantId} were not read, so the name check of an installation-wide upload skipped that portal")]
    public static partial void WarningPortalWebPluginsNotRead(this ILogger logger, int tenantId, Exception exception);
}
