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
/// The sign-in of an OAuth token through the API's own scheme (<see cref="JwtBearerAuthHandler"/>), with the identity
/// service behind it on HTTP: what is wrong with the token is a refusal (null), what is wrong with the service throws, and
/// the handshake is answered 503, which the client retries.
/// </summary>
[Trait("Category", "Socket")]
public sealed class SocketTokenSignInTests : IDisposable
{
    private const string Portal = "http://portal.example.com";
    private const string Discovery = "/.well-known/openid-configuration";
    private const string Keys = "/jwks";
    private const string Introspection = "/introspect";

    private readonly WireMockServer _identity = WireMockServer.Start(new WireMockServerSettings { Urls = ["http://127.0.0.1:0"] });
    private readonly RSA _key = RSA.Create(2048);
    private readonly RecordingLogger<SocketHandshakeAuthenticator> _logger = new();

    private string Authority => _identity.Url!;

    public SocketTokenSignInTests()
    {
        var key = _key.ExportParameters(includePrivateParameters: false);
        Answer(Discovery, $$"""{"issuer":"{{Authority}}","jwks_uri":"{{Authority}}{{Keys}}","introspection_endpoint":"{{Authority}}{{Introspection}}"}""");
        Answer(Keys, $$"""{"keys":[{"kty":"RSA","use":"sig","kid":"key","n":"{{WebEncoders.Base64UrlEncode(key.Modulus!)}}","e":"{{WebEncoders.Base64UrlEncode(key.Exponent!)}}"}]}""");
        Answer(Introspection, """{"active":true}""");
    }

    public void Dispose()
    {
        _identity.Dispose();
        _key.Dispose();
    }

    [Fact]
    public async Task SignInByTokenAsync_ValidToken_SignsItsUserInUntilItEnds()
    {
        var token = Token();

        (await SignInAsync(token)).Should().Be(new JwtSecurityToken(token).ValidTo);
        Asked(Introspection).Should().Be(1);
    }

    [Fact]
    public async Task SignInByTokenAsync_InvalidToken_ReturnsNull()
    {
        using var another = RSA.Create(2048);

        (await SignInAsync("a.b.c")).Should().BeNull("it is no token");
        (await SignInAsync(Token(key: another))).Should().BeNull("another key signed it");
        (await SignInAsync(Token(audience: "http://other.example.com"))).Should().BeNull("it was issued for another portal");
        (await SignInAsync(Token(minutes: -10))).Should().BeNull("it has ended");
        (await SignInAsync(Token(scope: "accounts:read"))).Should().BeNull("its scope opens no socket");
        (await SignInAsync(Token(subject: "nobody"))).Should().BeNull("it names no user");
    }

    [Fact]
    public async Task SignInByTokenAsync_RevokedToken_ReturnsNull()
    {
        Answer(Introspection, """{"active":false}""");

        (await SignInAsync(Token())).Should().BeNull();
        Asked(Introspection).Should().Be(1);
    }

    [Theory]
    [InlineData(Discovery, typeof(InvalidOperationException))]
    [InlineData(Keys, typeof(InvalidOperationException))]
    [InlineData(Introspection, typeof(HttpRequestException))]
    public async Task SignInByTokenAsync_IdentityAnswersWithAnError_Throws(string path, Type thrown)
    {
        Answer(path, "", HttpStatusCode.ServiceUnavailable);

        var signIn = () => SignInAsync(Token());

        (await signIn.Should().ThrowAsync<Exception>()).Which.Should().BeOfType(thrown);
        Asked(path).Should().BePositive();
    }

    [Fact]
    public async Task SignInByTokenAsync_IntrospectionDoesNotAnswerInTime_Throws()
    {
        Answer(Introspection, """{"active":true}""", delay: TimeSpan.FromSeconds(30));

        var signIn = () => SignInAsync(Token(), timeout: TimeSpan.FromMilliseconds(500));

        await signIn.Should().ThrowAsync<TaskCanceledException>();
    }

    private void Answer(string path, string json, HttpStatusCode status = HttpStatusCode.OK, TimeSpan delay = default)
    {
        // The lowest priority wins: a later answer replaces the one before.
        var answer = Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json").WithBody(json);
        _identity.Given(Request.Create().WithPath(path)).AtPriority(-_identity.Mappings.Count())
            .RespondWith(delay > TimeSpan.Zero ? answer.WithDelay(delay) : answer);
    }

    private int Asked(string path) => _identity.LogEntries.Count(entry => entry.RequestMessage!.Path == path);

    private string Token(RSA? key = null, string audience = Portal, int minutes = 10, string scope = "files:read", string? subject = null)
    {
        var signingKey = new Microsoft.IdentityModel.Tokens.RsaSecurityKey(key ?? _key) { KeyId = "key", CryptoProviderFactory = new() { CacheSignatureProviders = false } };
        var now = DateTime.UtcNow;
        // The system account is signed in without reading a user from the database.
        System.Security.Claims.Claim[] claims = [new("sub", subject ?? ASC.Core.Configuration.Constants.CoreSystem.ID.ToString()), new("scope", scope)];
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(Authority, audience, claims, now.AddHours(-1), now.AddMinutes(minutes),
            new Microsoft.IdentityModel.Tokens.SigningCredentials(signingKey, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.RsaSha256)));
    }

    private async Task<DateTime?> SignInAsync(string token, TimeSpan? timeout = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["core:oidc:authority"] = Authority }).Build();
        var accessor = new HttpContextAccessor();
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal"));
        var securityContext = new SecurityContext(accessor, null!, new AuthManager(null!, null!, null!, tenantManager), new AuthContext(accessor), tenantManager, null!, null!, null!, NullLogger<SecurityContext>.Instance, null!);

        var builder = new ServiceCollection().AddLogging()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(securityContext)
            .AddSingleton(_ => new BaseCommonLinkUtility(accessor, new CoreBaseSettings(configuration), null!, tenantManager, NullLoggerFactory.Instance));
        builder.AddMemoryCache((IConnectionMultiplexer)null!);
        builder.AddSingleton<OidcConfigurationCache>();
        builder.AddHttpClient(Options.DefaultName, client => client.Timeout = timeout ?? TimeSpan.FromSeconds(30));
        builder.AddAuthentication().AddScheme<AuthenticationSchemeOptions, JwtBearerAuthHandler>("Bearer", _ => { });
        await using var services = builder.BuildServiceProvider();

        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("portal.example.com");
        context.Request.Path = "/socket.io/";
        accessor.HttpContext = context;

        return await new SocketCallerSource(null!, null!, null!, null!, null!, _logger).SignInByTokenAsync(context, token);
    }
}
