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
namespace ASC.Core.Common.Tests;

/// <summary>
/// <see cref="OidcConfigurationCache"/> on the memory cache as <c>AddMemoryCache</c> registers it: the discovery
/// document and the key set of an authority are read once and answered from the cache afterwards, each authority
/// keeps its own, and a refresh reads them again and replaces the kept document, once for the callers that ask together or right after it.
/// </summary>
public sealed class OidcConfigurationCacheTests
{
    private const string Authority = "https://portal.example.com/oauth2";

    [Fact]
    public async Task GetAsync_SecondCall_IsAnsweredWithoutReadingTheAuthority()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>());
        var retriever = new CountingRetriever();

        var first = await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);
        var second = await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);

        first.IntrospectionEndpoint.Should().Be(Authority + "/introspect?v=1");
        second.Should().BeSameAs(first);
        retriever.Addresses.Should().Equal(Authority + "/.well-known/openid-configuration", Authority + "/jwks");
    }

    [Fact]
    public async Task GetAsync_AnotherAuthority_ReadsItsOwnDocument()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>());
        var retriever = new CountingRetriever();
        const string other = "https://other.example.com/oauth2";

        await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);
        var document = await cache.GetAsync(other, retriever, TestContext.Current.CancellationToken);

        document.IntrospectionEndpoint.Should().Be(other + "/introspect?v=2");
    }

    [Fact]
    public async Task RefreshAsync_ReadsTheAuthorityAgainAndReplacesTheKeptDocument()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>());
        var retriever = new CountingRetriever();
        var stale = await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);

        var refreshed = await cache.RefreshAsync(Authority, stale, retriever, TestContext.Current.CancellationToken);
        var kept = await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);

        refreshed.IntrospectionEndpoint.Should().Be(Authority + "/introspect?v=2");
        kept.Should().BeSameAs(refreshed);
        retriever.Addresses.Should().HaveCount(4);
    }

    [Fact]
    public async Task RefreshAsync_CallersThatAskTogether_ReadTheAuthorityOnce()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>());
        var retriever = new CountingRetriever();
        var stale = await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);
        retriever.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var refreshes = Enumerable.Range(0, 32)
            .Select(_ => Task.Run(() => cache.RefreshAsync(Authority, stale, retriever, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken))
            .ToArray();
        retriever.Gate.SetResult();
        var documents = await Task.WhenAll(refreshes);

        documents.Should().AllSatisfy(d => d.Should().BeSameAs(documents[0]));
        documents[0].IntrospectionEndpoint.Should().Be(Authority + "/introspect?v=2");
        retriever.Addresses.Should().HaveCount(4);
    }

    [Fact]
    public async Task RefreshAsync_RightAfterARefresh_AnswersItsDocumentWithoutReadingTheAuthority()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>());
        var retriever = new CountingRetriever();
        var stale = await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);
        var refreshed = await cache.RefreshAsync(Authority, stale, retriever, TestContext.Current.CancellationToken);

        var again = await cache.RefreshAsync(Authority, refreshed, retriever, TestContext.Current.CancellationToken);

        again.Should().BeSameAs(refreshed);
        retriever.Addresses.Should().HaveCount(4);
    }

    [Fact]
    public async Task RefreshAsync_KeptDocumentIsAlreadyAnother_AnswersItWithoutReadingTheAuthority()
    {
        await using var provider = Build();
        var provided = provider.GetRequiredService<IFusionCacheProvider>();
        var cache = new OidcConfigurationCache(provided);
        var retriever = new CountingRetriever();
        var stale = await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);
        var refreshed = await cache.RefreshAsync(Authority, stale, retriever, TestContext.Current.CancellationToken);
        await provided.GetMemoryCache().RemoveAsync(OidcConfigurationCache.GetRefreshCacheKey(Authority), token: TestContext.Current.CancellationToken);

        var answered = await cache.RefreshAsync(Authority, stale, retriever, TestContext.Current.CancellationToken);

        answered.Should().BeSameAs(refreshed);
        retriever.Addresses.Should().HaveCount(4);
    }

    [Fact]
    public async Task GetAsync_AuthorityCannotBeRead_ThrowsInvalidOperationAndKeepsNothing()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>());
        var retriever = new CountingRetriever { Failure = new IOException("no answer") };

        var read = () => cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);

        (await read.Should().ThrowExactlyAsync<InvalidOperationException>()).WithInnerExceptionExactly<IOException>();
        retriever.Failure = null;
        (await read()).IntrospectionEndpoint.Should().Be(Authority + "/introspect?v=1");
    }

    [Fact]
    public async Task GetAsync_AuthorityDoesNotAnswerInTime_ThrowsInvalidOperation()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>()) { ReadTimeout = TimeSpan.FromMilliseconds(200) };
        var retriever = new CountingRetriever { Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };

        var read = () => cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);

        (await read.Should().ThrowExactlyAsync<InvalidOperationException>()).WithInnerException<OperationCanceledException>();
    }

    [Fact]
    public async Task GetAsync_CallerCancels_StaysACancellation()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>());
        var retriever = new CountingRetriever { Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var read = cache.GetAsync(Authority, retriever, caller.Token);
        await caller.CancelAsync();

        await FluentActions.Awaiting(() => read).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task RefreshAsync_FailedRead_IsAnsweredToTheNextCallersWithoutReadingTheAuthority()
    {
        await using var provider = Build();
        var cache = new OidcConfigurationCache(provider.GetRequiredService<IFusionCacheProvider>());
        var retriever = new CountingRetriever();
        var stale = await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken);
        retriever.Failure = new IOException("no answer");

        var refresh = () => cache.RefreshAsync(Authority, stale, retriever, TestContext.Current.CancellationToken);

        await refresh.Should().ThrowExactlyAsync<InvalidOperationException>();
        await refresh.Should().ThrowExactlyAsync<InvalidOperationException>();
        retriever.Addresses.Should().HaveCount(3, "the second refresh is answered with the failure of the first");
        (await cache.GetAsync(Authority, retriever, TestContext.Current.CancellationToken)).Should().BeSameAs(stale);
    }

    /// <summary>
    /// What the portal API's token check rests on when it reads the keys again: the token handler, with the options
    /// of that check, reports a token signed with a key the kept set lacks as a key that was not found, not as a
    /// signature that does not match.
    /// </summary>
    [Fact]
    public void JwtSecurityTokenHandler_TokenSignedWithAKeyTheSetLacks_ThrowsSignatureKeyNotFound()
    {
        using var signingAlgorithm = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        using var keptAlgorithm = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var signing = new Microsoft.IdentityModel.Tokens.ECDsaSecurityKey(signingAlgorithm) { KeyId = "new" };
        var kept = new Microsoft.IdentityModel.Tokens.ECDsaSecurityKey(keptAlgorithm) { KeyId = "old" };
        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var token = handler.WriteToken(new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
            issuer: Authority,
            audience: "https://portal.example.com",
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new Microsoft.IdentityModel.Tokens.SigningCredentials(signing, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.EcdsaSha256)));

        var validate = () => handler.ValidateToken(token, new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            RequireExpirationTime = true,
            ValidateLifetime = true,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = [kept],
            RequireAudience = true,
            ValidateAudience = true,
            ValidAudience = "https://portal.example.com",
            ValidateIssuer = true,
            ValidIssuer = Authority,
            ValidAlgorithms = [Microsoft.IdentityModel.Tokens.SecurityAlgorithms.EcdsaSha256, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.RsaSha256],
            ClockSkew = TimeSpan.FromMinutes(2)
        }, out _);

        validate.Should().Throw<Microsoft.IdentityModel.Tokens.SecurityTokenSignatureKeyNotFoundException>();
    }

    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }

    /// <summary>Answers a discovery document that numbers its reads in the introspection address, and an empty key set.</summary>
    private sealed class CountingRetriever : IDocumentRetriever
    {
        private int _documents;

        public ConcurrentQueue<string> Addresses { get; } = [];

        /// <summary>When set, a read waits for it.</summary>
        public TaskCompletionSource? Gate { get; set; }

        /// <summary>When set, a read throws it.</summary>
        public Exception? Failure { get; set; }

        public async Task<string> GetDocumentAsync(string address, CancellationToken cancel)
        {
            Addresses.Enqueue(address);

            if (Gate != null)
            {
                await Gate.Task.WaitAsync(cancel);
            }

            if (Failure != null)
            {
                throw Failure;
            }

            if (address.EndsWith("/jwks", StringComparison.Ordinal))
            {
                return """{"keys":[]}""";
            }

            var authority = address[..address.IndexOf("/.well-known", StringComparison.Ordinal)];
            var version = Interlocked.Increment(ref _documents);

            return $$"""{"issuer":"{{authority}}","jwks_uri":"{{authority}}/jwks","introspection_endpoint":"{{authority}}/introspect?v={{version}}"}""";
        }
    }
}
