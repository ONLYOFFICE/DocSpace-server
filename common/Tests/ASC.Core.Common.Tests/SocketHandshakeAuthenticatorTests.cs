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
/// The order in which the handshake of a socket decides: who is asked, which filters a caller passes, and what each
/// outcome answers.
/// </summary>
[Trait("Category", "Socket")]
public class SocketHandshakeAuthenticatorTests
{
    private const string Cookie = "cookie";
    private const string OAuth = "oauth";
    private const string Share = "share";

    private static readonly string _jwt = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken());

    private readonly Callers _callers = new();
    private readonly List<string?> _filtered = [];
    private readonly RecordingLogger<SocketHandshakeAuthenticator> _logger = new();
    private bool _refuses;

    [Fact]
    public async Task AuthorizeAsync_NoCredentials_Refuses403()
    {
        (await AuthorizeAsync(Request())).Should().Be(new HandshakeDecision(false, null));
    }

    [Theory]
    [InlineData(Cookie)]
    [InlineData(OAuth)]
    [InlineData(Share)]
    public async Task AuthorizeAsync_ApiFilterRefuses_AnswersConnectError(string credentials)
    {
        (await AuthorizeAsync(Request(credentials))).State.Should().BeOfType<SocketUser>();

        _refuses = true;

        (await AuthorizeAsync(Request(credentials))).Should().Be(new HandshakeDecision(true, null));
    }

    [Theory]
    [InlineData(Cookie)]
    [InlineData(OAuth)]
    [InlineData(Share)]
    public async Task AuthorizeAsync_AddressOfNoPortal_AnswersConnectError(string credentials)
    {
        _callers.HasPortal = false;

        (await AuthorizeAsync(Request(credentials))).Should().Be(new HandshakeDecision(true, null));
    }

    [Fact]
    public async Task AuthorizeAsync_OAuthToken_OpensAFilesOnlySocketThatEndsWithTheToken()
    {
        var request = Request(OAuth, Cookie, Share);

        var decision = await AuthorizeAsync(request);

        decision.State.Should().Be(Callers.User with { FilesOnly = true });
        decision.EndsAt.Should().Be(Callers.TokenEnd);
        _callers.Cookies.Should().BeEmpty("the header wins over the cookies");

        _callers.TokenAccepted = false;
        (await AuthorizeAsync(request)).Should().Be(new HandshakeDecision(true, null));
    }

    [Theory]
    [InlineData("Basic dTpw")]
    [InlineData("sk-api-key")]
    [InlineData("Bearer not-a-jwt")]
    public async Task AuthorizeAsync_OtherAuthorizationHeader_RefusesWhateverTheCookies(string authorization)
    {
        var request = Request(Cookie, Share);
        request.Request.Headers.Authorization = authorization;

        (await AuthorizeAsync(request)).Should().Be(new HandshakeDecision(true, null));
        _callers.Cookies.Should().BeEmpty();
    }

    [Fact]
    public async Task AuthorizeAsync_LegacyAndPortalCookies_UsesTheLegacyOne()
    {
        var request = Request();
        request.Request.Headers.Cookie = $"{Callers.CookieName}=own; authorization=legacy";

        var decision = await AuthorizeAsync(request);

        _callers.Cookies.Should().Equal("legacy");
        decision.State.Should().Be(Callers.User);
        decision.EndsAt.Should().BeNull();

        _callers.CookieAccepted = false;
        (await AuthorizeAsync(request)).Should().Be(new HandshakeDecision(true, null));
    }

    [Fact]
    public async Task AuthorizeAsync_VisitorAndUser_PassTheFiltersAsThemselves()
    {
        // The marks tell the two apart: an unpaid portal and one under maintenance let the user in, not the visitor.
        await AuthorizeAsync(Request(Share));
        await AuthorizeAsync(Request(Cookie));
        await AuthorizeAsync(Request(OAuth));

        _filtered.Should().Equal("visitor", "user", "user");
    }

    [Fact]
    public async Task AuthorizeAsync_Visitor_GetsNoSessionCookie()
    {
        var request = Request(Share);
        _callers.OnVisitor = () => request.Response.Headers.SetCookie = "anonymous_session_key=1";

        (await AuthorizeAsync(request)).State.Should().Be(Callers.Visitor);
        request.Response.Headers.SetCookie.Should().BeEmpty();

        _callers.VisitorAccepted = false;
        (await AuthorizeAsync(request)).Should().Be(new HandshakeDecision(true, null));
    }

    [Theory]
    [InlineData(Cookie)]
    [InlineData(OAuth)]
    [InlineData(Share)]
    public async Task AuthorizeAsync_CallerCannotBeChecked_Answers503AndWarnsOnce(string credentials)
    {
        _callers.Failure = new TimeoutException("the database is down");
        var throttle = new SocketHandshakeThrottle();

        for (var i = 0; i < 2; i++)
        {
            // Not a refusal: the client has to try again.
            (await AuthorizeAsync(Request(credentials), throttle)).Should().Be(new HandshakeDecision(false, null, Unavailable: true));
        }

        _logger.Warnings.Should().ContainSingle();
    }

    /// <summary>The API's scheme answers "failed" for both, with the cause inside.</summary>
    [Fact]
    public async Task SignInByTokenAsync_FailedOrRefused_ThrowsOrReturnsNull()
    {
        var source = new SocketCallerSource(null!, null!, null!, null!, null!, _logger);
        Exception[] refusals = [new InvalidCredentialException(), new System.Security.SecurityException(), new BillingException("no LDAP")];

        foreach (var refusal in refusals)
        {
            (await source.SignInByTokenAsync(Failing(new AuthenticationException("Unauthorized", refusal)), _jwt)).Should().BeNull();
        }
        (await source.SignInByTokenAsync(Failing(new AuthenticationException("Unauthorized")), _jwt)).Should().BeNull("the token is not valid");

        var check = () => source.SignInByTokenAsync(Failing(new AuthenticationException("Unauthorized", new TimeoutException())), _jwt);
        await check.Should().ThrowAsync<InvalidOperationException>().WithInnerException(typeof(TimeoutException));
    }

    /// <summary>The authenticator is created for each handshake: the limit of its warnings must not be.</summary>
    [Fact]
    public void SocketHandshakeThrottle_SeveralScopes_IsOneInstance()
    {
        using var services = new ServiceCollection().AddDocSpaceSocket().BuildServiceProvider();
        using var first = services.CreateScope();
        using var second = services.CreateScope();

        second.ServiceProvider.GetRequiredService<SocketHandshakeThrottle>().Should().BeSameAs(first.ServiceProvider.GetRequiredService<SocketHandshakeThrottle>());
    }

    private static DefaultHttpContext Failing(Exception failure) => new()
    {
        RequestServices = new ServiceCollection().AddSingleton<IAuthenticationService>(new FailedAuthentication(failure)).BuildServiceProvider()
    };

    private sealed class FailedAuthentication(Exception failure) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) => Task.FromResult(AuthenticateResult.Fail(failure));
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) => throw new NotSupportedException();
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();
    }

    private ValueTask<HandshakeDecision> AuthorizeAsync(HttpContext context, SocketHandshakeThrottle? throttle = null)
    {
        var options = new MvcOptions();
        options.Filters.Add(new Filter(this));
        return new SocketHandshakeAuthenticator(_callers, new GlobalFilterRunner(Options.Create(options)), throttle ?? new SocketHandshakeThrottle(), _logger)
            .AuthorizeAsync(context);
    }

    private static DefaultHttpContext Request(params string[] credentials)
    {
        var context = new DefaultHttpContext();
        if (credentials.Contains(Cookie))
        {
            context.Request.Headers.Cookie = $"{Callers.CookieName}=cookie-value";
        }
        if (credentials.Contains(OAuth))
        {
            context.Request.Headers.Authorization = "bearer " + _jwt;
        }
        if (credentials.Contains(Share))
        {
            context.Request.QueryString = new QueryString("?share=key");
        }
        return context;
    }

    private sealed class Filter(SocketHandshakeAuthenticatorTests test) : IAsyncResourceFilter
    {
        public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
        {
            test._filtered.Add(context.ActionDescriptor == SocketHandshakeAuthenticator.UserAction ? "user" :
                context.ActionDescriptor == SocketHandshakeAuthenticator.VisitorAction ? "visitor" : null);
            if (test._refuses)
            {
                context.Result = new StatusCodeResult(403);
                return;
            }
            await next();
        }
    }

    private sealed class Callers : ISocketCallerSource
    {
        public const string CookieName = "asc_auth_key";
        public static readonly DateTime TokenEnd = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        public static readonly SocketUser User = new("u1", 1);
        public static readonly SocketUser Visitor = new("link", 1, Anonymous: true);

        public bool CookieAccepted { get; set; } = true;
        public bool TokenAccepted { get; set; } = true;
        public bool VisitorAccepted { get; set; } = true;
        public Exception? Failure { get; set; }
        public Action? OnVisitor { get; set; }
        public List<string> Cookies { get; } = [];

        public string AuthCookieName => CookieName;
        public bool HasPortal { get; set; } = true;

        public Task<bool> SignInByCookieAsync(string cookie)
        {
            Cookies.Add(cookie);
            return Answer(CookieAccepted);
        }

        public Task<DateTime?> SignInByTokenAsync(HttpContext context, string token)
        {
            token.Should().Be(_jwt);
            return Answer<DateTime?>(TokenAccepted ? TokenEnd : null);
        }

        public Task<SocketUser> GetSignedInUserAsync(string share) => Answer(User);

        public Task<SocketUser> GetVisitorAsync(string share)
        {
            OnVisitor?.Invoke();
            return Answer(VisitorAccepted ? Visitor : null!);
        }

        private Task<T> Answer<T>(T value) => Failure is null ? Task.FromResult(value) : Task.FromException<T>(Failure);
    }
}
