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
    public async Task A_request_without_any_credentials_is_refused_with_403()
    {
        (await AuthorizeAsync(Request())).Should().Be(new HandshakeDecision(false, null));
    }

    [Theory]
    [InlineData(Cookie)]
    [InlineData(OAuth)]
    [InlineData(Share)]
    public async Task A_caller_the_filters_of_the_api_refuse_is_answered_a_connect_error(string credentials)
    {
        (await AuthorizeAsync(Request(credentials))).State.Should().BeOfType<SocketUser>();

        _refuses = true;

        (await AuthorizeAsync(Request(credentials))).Should().Be(new HandshakeDecision(true, null));
    }

    [Fact]
    public async Task A_backend_client_is_accepted_before_the_portal_and_the_filters_are_asked()
    {
        _refuses = true;
        _callers.HasPortal = false;
        _callers.Backend = "ASC socketio:1:2";
        var request = Request();
        request.Request.Headers.Authorization = _callers.Backend;

        (await AuthorizeAsync(request)).Should().Be(new HandshakeDecision(true, SystemSocketUser.Instance));
        _filtered.Should().BeEmpty();
    }

    [Theory]
    [InlineData(Cookie)]
    [InlineData(OAuth)]
    [InlineData(Share)]
    public async Task An_address_of_no_portal_is_answered_a_connect_error(string credentials)
    {
        _callers.HasPortal = false;

        (await AuthorizeAsync(Request(credentials))).Should().Be(new HandshakeDecision(true, null));
    }

    [Fact]
    public async Task An_oauth_token_opens_a_socket_of_files_only_that_ends_with_the_token()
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
    public async Task Another_authorization_header_is_refused_whatever_the_cookies_are(string authorization)
    {
        var request = Request(Cookie, Share);
        request.Request.Headers.Authorization = authorization;

        (await AuthorizeAsync(request)).Should().Be(new HandshakeDecision(true, null));
        _callers.Cookies.Should().BeEmpty();
    }

    [Fact]
    public async Task The_legacy_cookie_wins_over_the_cookie_of_the_portal()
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
    public async Task A_visitor_passes_the_filters_as_a_visitor_and_a_user_as_a_user()
    {
        // The marks tell the two apart: an unpaid portal and one under maintenance let the user in, not the visitor.
        await AuthorizeAsync(Request(Share));
        await AuthorizeAsync(Request(Cookie));
        await AuthorizeAsync(Request(OAuth));

        _filtered.Should().Equal("visitor", "user", "user");
    }

    [Fact]
    public async Task A_visitor_gets_no_session_cookie_from_the_handshake()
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
    public async Task A_caller_that_cannot_be_checked_is_answered_503_and_warned_about_once(string credentials)
    {
        _callers.Failure = new TimeoutException("the database is down");
        var throttle = new SocketHandshakeThrottle();

        for (var i = 0; i < 2; i++)
        {
            // Not a refusal: the client has to try again.
            (await AuthorizeAsync(Request(credentials), throttle)).Should().Be(new HandshakeDecision(false, null, Unavailable: true));
        }

        _logger.Warnings.Should().ContainSingle().Which.Should().NotContain("cookie-value");
    }

    /// <summary>The API's scheme answers "failed" for both, with the cause inside.</summary>
    [Fact]
    public async Task A_sign_in_that_failed_is_told_apart_from_one_that_was_refused()
    {
        var source = new SocketCallerSource(null!, null!, null!, null!, null!, null!, _logger);
        Exception[] refusals = [new InvalidCredentialException(), new System.Security.SecurityException(), new BillingException("no LDAP")];

        foreach (var refusal in refusals)
        {
            (await source.SignInByTokenAsync(Failing(new AuthenticationException("Unauthorized", refusal)), _jwt)).Should().BeNull();
        }
        (await source.SignInByTokenAsync(Failing(new AuthenticationException("Unauthorized")), _jwt)).Should().BeNull("the token is not valid");

        var check = () => source.SignInByTokenAsync(Failing(new AuthenticationException("Unauthorized", new TimeoutException())), _jwt);
        await check.Should().ThrowAsync<InvalidOperationException>().WithInnerException(typeof(TimeoutException));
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

        public string? Backend { get; set; }
        public bool CookieAccepted { get; set; } = true;
        public bool TokenAccepted { get; set; } = true;
        public bool VisitorAccepted { get; set; } = true;
        public Exception? Failure { get; set; }
        public Action? OnVisitor { get; set; }
        public List<string> Cookies { get; } = [];

        public string AuthCookieName => CookieName;
        public bool HasPortal { get; set; } = true;
        public bool IsBackend(string authorization) => authorization == Backend;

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
