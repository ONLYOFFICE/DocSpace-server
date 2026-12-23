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

namespace ASC.Api.Core.Auth;

/// <summary>
/// The discovery document of an OpenID authority with the signing keys it names, kept by each process for
/// <see cref="Duration"/>: the portal API needs them for every request with an OAuth token.
/// </summary>
[Singleton]
public class OidcConfigurationCache(IFusionCacheProvider cacheProvider)
{
    internal static readonly TimeSpan Duration = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    /// <summary>How long one read of an authority (the document and its keys) may take before it counts as failed.</summary>
    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(10);

    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    /// <summary>The kept document of the authority, read through <paramref name="documentRetriever"/> when none is kept.</summary>
    public async Task<OpenIdConnectConfiguration> GetAsync(string authority, IDocumentRetriever documentRetriever, CancellationToken cancellationToken)
    {
        return await _cache.GetOrSetAsync<OpenIdConnectConfiguration>(
            GetConfigurationCacheKey(authority),
            async (_, token) => await ReadAsync(authority, documentRetriever, token),
            Duration,
            cancellationToken);
    }

    /// <summary>
    /// The document to use when <paramref name="stale"/> lacks the key of a token: the kept one when it is already
    /// another, otherwise a new read that replaces it. An authority is read again once per <see cref="RefreshInterval"/>,
    /// by one caller for all that ask together; until then the callers get the outcome of that read, its failure included.
    /// </summary>
    /// <exception cref="InvalidOperationException">The authority could not be read.</exception>
    public async Task<OpenIdConnectConfiguration> RefreshAsync(string authority, OpenIdConnectConfiguration stale, IDocumentRetriever documentRetriever, CancellationToken cancellationToken)
    {
        var key = GetConfigurationCacheKey(authority);
        var kept = await _cache.TryGetAsync<OpenIdConnectConfiguration>(key, token: cancellationToken);

        if (kept.HasValue && !ReferenceEquals(kept.Value, stale))
        {
            return kept.Value;
        }

        // A token with a key id of the sender's choice gets here without authentication.
        var refresh = await _cache.GetOrSetAsync<RefreshOutcome>(
            GetRefreshCacheKey(authority),
            async (_, token) =>
            {
                try
                {
                    var configuration = await ReadAsync(authority, documentRetriever, token);
                    await _cache.SetAsync(key, configuration, Duration, token);

                    return new RefreshOutcome(configuration, null);
                }
                catch (InvalidOperationException e)
                {
                    // Kept like a document, so an authority that does not answer is not asked again by every such token.
                    return new RefreshOutcome(null, e);
                }
            },
            RefreshInterval,
            cancellationToken);

        return refresh.Configuration ?? throw new InvalidOperationException(GetFailureMessage(authority), refresh.Failure);
    }

    // The authority names the portal's host: one value per authority, under the tenant -1 (caching.md).
    public static string GetConfigurationCacheKey(string authority)
    {
        return "-1oidcconfiguration" + authority;
    }

    public static string GetRefreshCacheKey(string authority)
    {
        return "-1oidcconfigurationrefresh" + authority;
    }

    // A failure of the authority, a read past ReadTimeout included, is an InvalidOperationException for every caller;
    // only the caller's own cancellation stays a cancellation.
    private async Task<OpenIdConnectConfiguration> ReadAsync(string authority, IDocumentRetriever documentRetriever, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReadTimeout);

        try
        {
            return await OpenIdConnectConfigurationRetriever.GetAsync(authority + "/.well-known/openid-configuration", documentRetriever, timeout.Token);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException(GetFailureMessage(authority), e);
        }
    }

    private static string GetFailureMessage(string authority)
    {
        return $"The OpenID configuration of '{authority}' could not be read.";
    }

    private sealed record RefreshOutcome(OpenIdConnectConfiguration Configuration, InvalidOperationException Failure);
}
