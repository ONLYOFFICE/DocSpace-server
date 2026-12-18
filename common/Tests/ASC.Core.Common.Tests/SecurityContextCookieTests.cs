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

/// <summary>A check of the auth cookie that fails is told apart from a cookie that does not authenticate, and no log line holds the cookie.</summary>
[Trait("Category", "Socket")]
public class SecurityContextCookieTests
{
    private readonly ErrorLogger _logger = new();

    [Fact]
    public async Task AuthenticateMe_CheckFails_ThrowsOnlyWhenAskedAndLogsNoCookie()
    {
        var (context, cookies) = Create();
        // The login event is read from the database, which this context does not have.
        var cookie = await cookies.EncryptCookieAsync(1, Guid.NewGuid(), 0, DateTime.MaxValue, 0, loginEventId: 5);

        var check = () => context.AuthenticateMeOrThrowAsync(cookie);
        await check.Should().ThrowAsync<NullReferenceException>();
        _logger.Entries.Should().BeEmpty("the caller decides what is logged");

        (await context.AuthenticateMeAsync(cookie)).Should().BeFalse();
        _logger.Entries.Should().ContainSingle().Which.Should().NotContain(cookie);
    }

    [Fact]
    public async Task AuthenticateMe_CookieThatDoesNotAuthenticate_ReturnsFalseWithAndWithoutThrowing()
    {
        var (context, cookies) = Create();
        var expired = await cookies.EncryptCookieAsync(1, Guid.NewGuid(), 0, DateTime.UtcNow.AddMinutes(-1), 0, 0);
        var ofAnotherPortal = await cookies.EncryptCookieAsync(2, Guid.NewGuid(), 0, DateTime.MaxValue, 0, 0);

        foreach (var cookie in new[] { expired, ofAnotherPortal, "bm90LWEtY29va2ll" })
        {
            (await context.AuthenticateMeAsync(cookie)).Should().BeFalse();
            (await context.AuthenticateMeOrThrowAsync(cookie)).Should().BeFalse();
            cookies.GetLoginEventIdFromCookie(cookie);
        }

        _logger.Entries.Should().NotContain(line => line.Contains("bm90LWEtY29va2ll"));
    }

    [Fact]
    public async Task AuthenticateMeOrThrowAsync_UserThePlanDoesNotCover_ReturnsFalse()
    {
        var (context, cookies) = Create(new BillingException("Your tariff plan does not support this option."));
        var cookie = await cookies.EncryptCookieAsync(1, Guid.NewGuid(), 0, DateTime.MaxValue, 0, 0);

        (await context.AuthenticateMeOrThrowAsync(cookie)).Should().BeFalse();

        foreach (var failure in new Exception[] { new TimeoutException("the database is down"), new BillingTransportException("the billing service does not answer", new HttpRequestException()) })
        {
            (context, cookies) = Create(failure);
            var check = () => context.AuthenticateMeOrThrowAsync(cookie);
            (await check.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(failure);
        }
    }

    private (SecurityContext, ASC.Core.Security.Authentication.CookieStorage) Create(Exception? readingTheUser = null)
    {
        // The settings of the cookies are hidden, so none are read: every index is 0.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["core:machinekey"] = "machine-key",
            ["web:hide-settings:0"] = "CookieSettings"
        }).Build();
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal"));
        var settings = new TenantCookieSettingsHelper(new TenantCookieSettingsConfig(configuration), null!);
        var cookies = new ASC.Core.Security.Authentication.CookieStorage(new InstanceCrypto(new MachinePseudoKeys(configuration)), settings, _logger);
        var users = new UserManager(FailingUsers.Create(readingTheUser), tenantManager, null!, new UserManagerConstants(new ASC.Core.Users.Constants(configuration)), null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        return (new SecurityContext(null!, users, null!, null!, tenantManager, new UserFormatter(configuration), cookies, settings, _logger, null!), cookies);
    }

    /// <summary>Fails each read of a user with the given exception.</summary>
    public class FailingUsers : DispatchProxy
    {
        private Exception? _failure;

        public static IUserService Create(Exception? failure)
        {
            var users = Create<IUserService, FailingUsers>();
            ((FailingUsers)(object)users)._failure = failure;
            return users;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw _failure ?? new NotSupportedException();
    }

    private sealed class ErrorLogger : ILogger<SecurityContext>, ILogger<ASC.Core.Security.Authentication.CookieStorage>
    {
        public List<string> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add(formatter(state, exception));
    }
}
