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
/// The values <see cref="InstanceCrypto"/> writes for a client have a purpose of their own: the authentication cookie
/// (<see cref="CookieStorage"/>) and the profile a sign-in through an external account carries between its requests
/// (<see cref="LoginProfileTransport"/>). A value the server encrypted for anything else is refused in their place.
/// </summary>
[Trait("Category", "Crypto")]
public class InstanceCryptoClientValueTests
{
    private const int TenantId = 7;
    private const int LoginEventId = 42;

    private static readonly Guid _userId = new("66faa6e4-f133-11ea-b126-00ffeec8b4ef");
    private static readonly DateTime _expires = new(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    [Fact]
    public async Task Cookie_WrittenByTheStorage_IsReadBack()
    {
        // Arrange
        var storage = CreateCookieStorage(CreateCrypto());

        // Act
        var cookie = await storage.EncryptCookieAsync(TenantId, _userId, 3, _expires, 5, LoginEventId);
        var read = storage.DecryptCookie(cookie, out var tenant, out var userId, out var indexTenant, out var expire, out var indexUser, out var loginEventId);

        // Assert
        read.Should().BeTrue();
        (tenant, userId, indexTenant, expire, indexUser, loginEventId).Should().Be((TenantId, _userId, 3, _expires, 5, LoginEventId));
        storage.GetLoginEventIdFromCookie(cookie).Should().Be((LoginEventId, _expires));
    }

    [Fact]
    public async Task Cookie_TextEncryptedForAnotherPurpose_IsNotACookie()
    {
        // Arrange: the text of a cookie, encrypted the way a stored value and a download name are.
        var crypto = CreateCrypto();
        var storage = CreateCookieStorage(crypto);
        var text = crypto.Decrypt(await storage.EncryptCookieAsync(TenantId, _userId, 3, _expires, 5, LoginEventId), InstanceCryptoPurpose.AuthCookie);

        foreach (var purpose in Enum.GetValues<InstanceCryptoPurpose>().Where(p => p != InstanceCryptoPurpose.AuthCookie))
        {
            var forged = crypto.Encrypt(text, purpose);

            // Act
            var read = storage.DecryptCookie(forged, out _, out var userId, out _, out _, out _, out _);

            // Assert
            read.Should().BeFalse($"the value was written for {purpose}");
            userId.Should().Be(Guid.Empty);
            storage.GetLoginEventIdFromCookie(forged).loginEventId.Should().Be(0);
        }
    }

    [Fact]
    public async Task Cookie_OfTheFormerFormat_IsNotAccepted()
    {
        // Arrange: the text of a cookie in the format the version before this one issued cookies in.
        var crypto = CreateCrypto();
        var storage = CreateCookieStorage(crypto);
        var text = crypto.Decrypt(await storage.EncryptCookieAsync(TenantId, _userId, 3, _expires, 5, LoginEventId), InstanceCryptoPurpose.AuthCookie);
        var former = Convert.ToBase64String(await crypto.EncryptFormerFormatAsync(Encoding.UTF8.GetBytes(text)));

        // Act
        var read = storage.DecryptCookie(former, out _, out var userId, out _, out _, out _, out _);

        // Assert: its owner signs in again. As a stored value the same bytes are still read.
        read.Should().BeFalse();
        userId.Should().Be(Guid.Empty);
        storage.GetLoginEventIdFromCookie(former).loginEventId.Should().Be(0);
        crypto.Decrypt(former).Should().Be(text);
    }

    [Fact]
    public async Task Cookie_OfTheFormerFormat_IsRefusedWithoutAnErrorInTheLog()
    {
        // Arrange: after the update every request of a browser that was signed in before it carries such a cookie
        var crypto = CreateCrypto();
        var logger = new LevelLogger();
        var storage = new CookieStorage(crypto, null!, logger);
        var text = crypto.Decrypt(await CreateCookieStorage(crypto).EncryptCookieAsync(TenantId, _userId, 3, _expires, 5, LoginEventId), InstanceCryptoPurpose.AuthCookie);
        var former = Convert.ToBase64String(await crypto.EncryptFormerFormatAsync(Encoding.UTF8.GetBytes(text)));

        // Act
        storage.DecryptCookie(former, out _, out _, out _, out _, out _, out _).Should().BeFalse();
        storage.GetLoginEventIdFromCookie(former).loginEventId.Should().Be(0);

        // Assert
        logger.Levels.Should().Equal(LogLevel.Debug, LogLevel.Debug);
    }

    [Fact]
    public async Task LoginProfile_CarriedBetweenRequests_IsReadBackAndRefusedWhenWrittenForAnotherPurpose()
    {
        // Arrange
        var crypto = CreateCrypto();
        var transport = new LoginProfileTransport(crypto, null!);
        var profile = new LoginProfile("Id→external-id·APr→google·E→user@example.com");

        // Act
        var carried = await transport.ToStringAsync(profile, null);
        var read = await transport.FromPureTransport(carried);
        var forged = WebEncoders.Base64UrlEncode(await crypto.EncryptAsync(Encoding.UTF8.GetBytes(LoginProfileTransport.Compose(profile.ToString(), null))));
        var act = () => transport.FromPureTransport(forged);

        // Assert
        (read.Id, read.Provider, read.EMail).Should().Be(("external-id", "google", "user@example.com"));
        await act.Should().ThrowAsync<CryptographicException>();
    }

    private sealed class LevelLogger : ILogger<CookieStorage>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Levels.Add(logLevel);
        }
    }

    private static CookieStorage CreateCookieStorage(InstanceCrypto crypto)
    {
        // The settings helper is used only by the overload that reads the lifetime of the portal's cookies.
        return new CookieStorage(crypto, null!, NullLogger<CookieStorage>.Instance);
    }

    private static InstanceCrypto CreateCrypto()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = "test-machine-key-0123456789" })
            .Build();

        return new InstanceCrypto(new MachinePseudoKeys(configuration));
    }
}
