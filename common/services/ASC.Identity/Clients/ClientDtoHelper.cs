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

namespace ASC.Identity.Clients;

/// <summary>Builds the client DTOs: what OpenIddict stores in its own format is read through its manager.</summary>
public sealed class ClientDtoHelper(
    OpenIddictApplicationManager<OAuthApplication> manager,
    ClientSecrets secrets,
    IFusionCacheProvider cacheProvider,
    ILogger<ClientDtoHelper> logger)
{
    // Every listing reads the secret again: the warning is written once an hour per client and process (CODE-ONLY).
    private static readonly TimeSpan _warnedFor = TimeSpan.FromHours(1);

    private const string SecretPost = "client_secret_post";
    private const string None = "none";

    /// <param name="application">The stored client.</param>
    /// <param name="secret">The secret when the caller has just issued it; otherwise the stored copy is decrypted.</param>
    public async Task<ClientDto> GetAsync(OAuthApplication application, string secret = null)
    {
        var dto = application.Map();

        dto.ClientSecret = secret ?? Secret(application);
        dto.AuthenticationMethods = Methods(application);
        dto.RedirectUris = [.. await manager.GetRedirectUrisAsync(application)];
        dto.LogoutRedirectUris = [.. await manager.GetPostLogoutRedirectUrisAsync(application)];
        dto.AllowedOrigins = ReadOrigins(application);
        dto.Scopes = await ScopesAsync(application);
        dto.ModifiedOn = application.ModifiedOn ?? application.CreatedOn;
        dto.ModifiedBy = (application.ModifiedBy ?? application.CreatedBy).ToString();

        return dto;
    }

    public async Task<ClientInfoDto> GetInfoAsync(OAuthApplication application)
    {
        var dto = application.MapInfo();

        dto.AuthenticationMethods = Methods(application);
        dto.Scopes = await ScopesAsync(application);
        dto.ModifiedOn = application.ModifiedOn ?? application.CreatedOn;
        dto.ModifiedBy = (application.ModifiedBy ?? application.CreatedBy).ToString();

        return dto;
    }

    // A restore that could not convert the copy leaves it empty, and a copy of another instance key cannot be read: the
    // client still works, its secret is not shown, and the other clients of a list are shown as usual.
    private string Secret(OAuthApplication application)
    {
        if (application.EncryptedSecret == null)
        {
            return null;
        }

        try
        {
            return secrets.Unprotect(application.EncryptedSecret);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            if (cacheProvider.TakeWarning(WarningMarks.GetWarningCacheKey(-1, "secretunreadable", application.ClientId), _warnedFor))
            {
                logger.WarningClientSecretUnreadable(application.ClientId, e);
            }

            return null;
        }
    }

    public static string WriteOrigins(IEnumerable<string> origins)
    {
        return JsonSerializer.Serialize(origins);
    }

    private static List<string> ReadOrigins(OAuthApplication application)
    {
        return string.IsNullOrEmpty(application.AllowedOrigins) ? [] : JsonSerializer.Deserialize<List<string>>(application.AllowedOrigins);
    }

    private static List<string> Methods(OAuthApplication application)
    {
        return application.AllowPkce ? [SecretPost, None] : [SecretPost];
    }

    private async Task<List<string>> ScopesAsync(OAuthApplication application)
    {
        var permissions = await manager.GetPermissionsAsync(application);

        return [.. permissions
            .Where(p => p.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal))
            .Select(p => p[Permissions.Prefixes.Scope.Length..])];
    }
}
