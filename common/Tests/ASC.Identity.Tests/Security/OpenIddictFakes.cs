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

namespace ASC.Identity.Tests.Security;

/// <summary>
/// Stands in for the store, the cache and the options of an OpenIddict manager whose members a test overrides: a
/// member the test did not override reaches it and fails.
/// </summary>
public class NotReached : DispatchProxy
{
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        throw new NotSupportedException(targetMethod?.Name);
    }
}

/// <summary>The clients of a test, without a store.</summary>
internal sealed class FakeApplications() : OpenIddictApplicationManager<OAuthApplication>(
    DispatchProxy.Create<IOpenIddictApplicationCache<OAuthApplication>, NotReached>(),
    NullLogger<OpenIddictApplicationManager<OAuthApplication>>.Instance,
    DispatchProxy.Create<IOptionsMonitor<OpenIddictCoreOptions>, NotReached>(),
    DispatchProxy.Create<IOpenIddictApplicationStore<OAuthApplication>, NotReached>())
{
    public List<OAuthApplication> Items { get; } = [];

    public ImmutableArray<string> Permissions { get; set; } = [];

    public Exception? Failure { get; set; }

    public override ValueTask<OAuthApplication?> FindByClientIdAsync(string identifier, CancellationToken cancellationToken = default)
    {
        return Failure is null ? new(Items.FirstOrDefault(a => a.ClientId == identifier)) : throw Failure;
    }

    public override ValueTask<string?> GetIdAsync(OAuthApplication application, CancellationToken cancellationToken = default)
    {
        return new(application.Id);
    }

    public override ValueTask<ImmutableArray<string>> GetPermissionsAsync(OAuthApplication application, CancellationToken cancellationToken = default)
    {
        return new(Permissions);
    }
}

/// <summary>The authorizations of a test, without a store; <see cref="Calls"/> is shared with <see cref="FakeTokens"/> to show the order.</summary>
internal sealed class FakeAuthorizations(List<string> calls) : OpenIddictAuthorizationManager<OAuthAuthorization>(
    DispatchProxy.Create<IOpenIddictAuthorizationCache<OAuthAuthorization>, NotReached>(),
    NullLogger<OpenIddictAuthorizationManager<OAuthAuthorization>>.Instance,
    DispatchProxy.Create<IOptionsMonitor<OpenIddictCoreOptions>, NotReached>(),
    DispatchProxy.Create<IOpenIddictAuthorizationStore<OAuthAuthorization>, NotReached>())
{
    public List<string> Calls { get; } = calls;

    public List<OAuthAuthorization> Items { get; } = [];

    /// <summary>What a read of the authorizations throws.</summary>
    public Exception? ReadFailure { get; set; }

    /// <summary>What a write of an authorization throws.</summary>
    public Exception? WriteFailure { get; set; }

    public override async IAsyncEnumerable<OAuthAuthorization> FindAsync(string? subject, string? client, string? status, string? type,
        ImmutableArray<string>? scopes, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();

        if (ReadFailure is not null)
        {
            throw ReadFailure;
        }

        foreach (var item in Items.Where(a => a.Subject == subject && a.Status == status && a.Type == type).ToList())
        {
            yield return item;
        }
    }

    public override ValueTask<OAuthAuthorization?> FindByIdAsync(string identifier, CancellationToken cancellationToken = default)
    {
        return new(Items.FirstOrDefault(a => a.Id == identifier));
    }

    public override ValueTask<bool> HasTypeAsync(OAuthAuthorization authorization, string type, CancellationToken cancellationToken = default)
    {
        return new(authorization.Type == type);
    }

    public override ValueTask<bool> TryRevokeAsync(OAuthAuthorization authorization, CancellationToken cancellationToken = default)
    {
        Calls.Add("authorization:" + authorization.Id);
        authorization.Status = Statuses.Revoked;

        return new(true);
    }

    public override ValueTask PopulateAsync(OAuthAuthorization authorization, OpenIddictAuthorizationDescriptor descriptor, CancellationToken cancellationToken = default)
    {
        authorization.Subject = descriptor.Subject;
        authorization.Status = descriptor.Status;
        authorization.Type = descriptor.Type;
        authorization.Scopes = JsonSerializer.Serialize(descriptor.Scopes);

        return default;
    }

    public override ValueTask CreateAsync(OAuthAuthorization authorization, CancellationToken cancellationToken = default)
    {
        if (WriteFailure is not null)
        {
            throw WriteFailure;
        }

        authorization.Id = Guid.NewGuid().ToString();
        Items.Add(authorization);

        return default;
    }
}

/// <summary>One stored token of a test, without a store.</summary>
internal sealed class FakeTokens(List<string> calls) : OpenIddictTokenManager<OAuthToken>(
    DispatchProxy.Create<IOpenIddictTokenCache<OAuthToken>, NotReached>(),
    NullLogger<OpenIddictTokenManager<OAuthToken>>.Instance,
    DispatchProxy.Create<IOptionsMonitor<OpenIddictCoreOptions>, NotReached>(),
    DispatchProxy.Create<IOpenIddictTokenStore<OAuthToken>, NotReached>())
{
    public OAuthToken? Token { get; set; }

    public string? AuthorizationId { get; set; }

    public string? ApplicationId { get; set; }

    public override ValueTask<OAuthToken?> FindByIdAsync(string identifier, CancellationToken cancellationToken = default)
    {
        return new(Token?.Id == identifier ? Token : null);
    }

    public override ValueTask<bool> HasStatusAsync(OAuthToken token, string status, CancellationToken cancellationToken = default)
    {
        return new(token.Status == status);
    }

    public override ValueTask<bool> HasTypeAsync(OAuthToken token, string type, CancellationToken cancellationToken = default)
    {
        return new(token.Type == type);
    }

    public override ValueTask<string?> GetAuthorizationIdAsync(OAuthToken token, CancellationToken cancellationToken = default)
    {
        return new(AuthorizationId);
    }

    public override ValueTask<string?> GetApplicationIdAsync(OAuthToken token, CancellationToken cancellationToken = default)
    {
        return new(ApplicationId);
    }

    public override ValueTask<long> RevokeByAuthorizationIdAsync(string identifier, CancellationToken cancellationToken = default)
    {
        calls.Add("tokens:" + identifier);

        return new(1L);
    }
}
