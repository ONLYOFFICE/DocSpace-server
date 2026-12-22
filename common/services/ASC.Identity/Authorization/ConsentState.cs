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

namespace ASC.Identity.Authorization;

/// <summary>
/// The authorization requests users are asked to consent to. A request is kept on the server for
/// <see cref="IdentitySettings.ConsentRequestLifetime"/>, in the distributed level of the default cache when there is one
/// (Redis, or the process's own memory without it), so any node reads it; the <c>client_state</c> cookie carries only
/// the portal and a random id. A request is taken once: the first decision that passes the checks removes it. The
/// stored query is bounded by the request line the server accepts; a value never crosses the backplane.
/// </summary>
public sealed class ConsentState(IFusionCache cache, IDistributedLockProvider lockProvider, IdentitySettings settings)
{
    private const int IdSize = 32;
    private const char Separator = '.';

    /// <summary>Keeps the request and returns the value of the <c>client_state</c> cookie that names it.</summary>
    /// <exception cref="Exception">The distributed cache did not keep it: no decision could name the request.</exception>
    public async Task<string> SaveAsync(ConsentRequest request, CancellationToken cancellationToken)
    {
        // The login page copies the cookie into a form field: only characters that need no encoding in either.
        var id = System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(IdSize));
        await SetAsync(GetConsentCacheKey(request.TenantId, id), request, settings.ConsentRequestLifetime, cancellationToken);

        return request.TenantId.ToString(CultureInfo.InvariantCulture) + Separator + id;
    }

    /// <summary>
    /// Puts back a request a decision took and did not answer, under the same state, for what is left of its lifetime;
    /// false when nothing is left of it.
    /// </summary>
    /// <exception cref="Exception">The distributed cache did not keep it: the state stays spent.</exception>
    public async Task<bool> RestoreAsync(string state, ConsentRequest request, CancellationToken cancellationToken)
    {
        var left = request.IssuedOn + settings.ConsentRequestLifetime - DateTime.UtcNow;
        if (left <= TimeSpan.Zero || !TryParse(state, out var tenantId, out var id) || tenantId != request.TenantId)
        {
            return false;
        }

        await SetAsync(GetConsentCacheKey(tenantId, id), request, left, cancellationToken);

        return true;
    }

    /// <summary>The request a state names, left in place; null for a state unknown, expired or taken.</summary>
    /// <exception cref="Exception">The distributed cache did not answer.</exception>
    public async Task<ConsentRequest> PeekAsync(string state, CancellationToken cancellationToken)
    {
        if (!TryParse(state, out var tenantId, out var id))
        {
            return null;
        }

        var request = await cache.TryGetAsync<ConsentRequest>(GetConsentCacheKey(tenantId, id), Strictly, cancellationToken);

        return request.HasValue && request.Value.TenantId == tenantId ? request.Value : null;
    }

    /// <summary>Takes the request a state names, so no second decision answers it; null for a state unknown, expired or taken.</summary>
    /// <exception cref="DistributedLockException">Another decision for the same state holds it longer than the lock waits.</exception>
    /// <exception cref="Exception">The lock or the distributed cache did not answer: the state is not known to be spent.</exception>
    public async Task<ConsentRequest> TakeAsync(string state, CancellationToken cancellationToken)
    {
        if (!TryParse(state, out var tenantId, out var id))
        {
            return null;
        }

        var key = GetConsentCacheKey(tenantId, id);

        await using (await lockProvider.TryAcquireLockAsync("identity:oauth:consent-state:" + key, ServerKeys.LockTimeout, cancellationToken: cancellationToken))
        {
            var request = await cache.TryGetAsync<ConsentRequest>(key, Strictly, cancellationToken);
            if (!request.HasValue)
            {
                return null;
            }

            // A removal the cache did not make throws: the request is not answered while it may still be taken again.
            await cache.RemoveAsync(key, Strictly, cancellationToken);

            return request.Value.TenantId == tenantId ? request.Value : null;
        }
    }

    public static string GetConsentCacheKey(int tenantId, string id)
    {
        return tenantId.ToString(CultureInfo.InvariantCulture) + "identityconsentstate" + id;
    }

    // A write the distributed cache did not make throws: the consent page would send back a state no node can read.
    private ValueTask SetAsync(string key, ConsentRequest request, TimeSpan duration, CancellationToken cancellationToken)
    {
        return cache.SetAsync(key, request, options => Strictly(options.SetDuration(duration)), cancellationToken);
    }

    private void InDistributedLevel(FusionCacheEntryOptions options)
    {
        options.SetSkipMemoryCache(cache.HasDistributedCache).SetSkipBackplaneNotifications(true);
    }

    private void Strictly(FusionCacheEntryOptions options)
    {
        InDistributedLevel(options);
        options.ReThrowDistributedCacheExceptions = true;
    }

    private static bool TryParse(string state, out int tenantId, out string id)
    {
        tenantId = 0;
        id = null;
        var separator = state?.IndexOf(Separator) ?? -1;
        if (separator <= 0 || !int.TryParse(state.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out tenantId))
        {
            return false;
        }

        id = state[(separator + 1)..];
        try
        {
            return System.Buffers.Text.Base64Url.DecodeFromChars(id).Length == IdSize;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>An authorization request waiting for the user's decision.</summary>
/// <param name="Query">The query string of the authorization request, with its leading question mark.</param>
/// <param name="UserId">The user the request was made by; a consent of another user does not answer it.</param>
/// <param name="TenantId">The portal of that user.</param>
/// <param name="IssuedOn">When the user was sent to the consent page, UTC.</param>
public sealed record ConsentRequest(string Query, Guid UserId, int TenantId, DateTime IssuedOn);
