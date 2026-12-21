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
/// <c>SmsKeyStorage</c> keeps the keys sent to a phone and the count of their checks in the default cache, so a key
/// one process sent is checked by another: before, each process kept its own, and a check that reached another
/// process found no key.
/// </summary>
public class SmsKeyStorageTests
{
    private const string Phone = "+10000000000";

    [Fact]
    public async Task ValidateKeyAsync_KeyGeneratedByAnotherProcess_IsAccepted()
    {
        // Arrange
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var sender = CreateStorage(first);
        var checker = CreateStorage(second);

        // Act
        var (generated, key) = await sender.GenerateKeyAsync(Phone);
        var exists = await checker.ExistsKeyAsync(Phone);
        var result = await checker.ValidateKeyAsync(Phone, key);

        // Assert
        generated.Should().BeTrue();
        key.Should().HaveLength(6);
        exists.Should().BeTrue();
        result.Should().Be(SmsKeyStorage.Result.Ok);
    }

    [Fact]
    public async Task ValidateKeyAsync_KeyAlreadyAccepted_IsGoneForEveryProcess()
    {
        // Arrange
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var sender = CreateStorage(first);
        var checker = CreateStorage(second);
        var (_, key) = await sender.GenerateKeyAsync(Phone);
        (await checker.ValidateKeyAsync(Phone, key)).Should().Be(SmsKeyStorage.Result.Ok);

        // Act
        var again = await sender.ValidateKeyAsync(Phone, key);

        // Assert
        again.Should().Be(SmsKeyStorage.Result.Timeout);
        (await sender.ExistsKeyAsync(Phone)).Should().BeFalse();
    }

    [Fact]
    public async Task ValidateKeyAsync_WrongKeys_AreCountedAcrossProcessesUpToTheLimit()
    {
        // Arrange: sms:keycount attempts are allowed, whichever process takes them
        const int attempts = 3;
        var level = new SharedCacheLevel();
        await using var first = SharedCacheLevel.BuildCache(level);
        await using var second = SharedCacheLevel.BuildCache(level);
        var one = CreateStorage(first, attempts);
        var other = CreateStorage(second, attempts);
        var (_, key) = await one.GenerateKeyAsync(Phone);
        var wrong = key == "000000" ? "111111" : "000000";

        // Act
        var results = new List<SmsKeyStorage.Result>();
        for (var i = 0; i < attempts; i++)
        {
            results.Add(await (i % 2 == 0 ? one : other).ValidateKeyAsync(Phone, wrong));
        }

        var overTheLimit = await other.ValidateKeyAsync(Phone, key);

        // Assert
        results.Should().OnlyContain(r => r == SmsKeyStorage.Result.Invalide);
        overTheLimit.Should().Be(SmsKeyStorage.Result.TooMuch);
    }

    [Fact]
    public async Task GenerateKeyAsync_KeySent_IsNotInWhatTheSharedLevelKeeps()
    {
        // Arrange
        var level = new SharedCacheLevel();
        await using var provider = SharedCacheLevel.BuildCache(level);
        var storage = CreateStorage(provider);

        // Act
        var (_, key) = await storage.GenerateKeyAsync(Phone);

        // Assert: the entry of the phone is there, and it does not hold the key
        var stored = level.WrittenValues.Should().ContainSingle().Which;
        stored.Should().NotBeEmpty().And.NotContain(key);
    }

    [Fact]
    public async Task ValidateKeyAsync_NoKeyWasGenerated_IsTimeout()
    {
        await using var provider = SharedCacheLevel.BuildCache(null);

        (await CreateStorage(provider).ValidateKeyAsync(Phone, "123456")).Should().Be(SmsKeyStorage.Result.Timeout);
    }

    [Fact]
    public async Task GenerateKeyAsync_CacheWithoutADistributedLevel_KeepsTheKeyInTheProcess()
    {
        // Arrange: Redis:Enabled=false
        await using var provider = SharedCacheLevel.BuildCache(null);
        var storage = CreateStorage(provider);

        // Act
        var (_, key) = await storage.GenerateKeyAsync(Phone);

        // Assert
        (await storage.ValidateKeyAsync(Phone, key)).Should().Be(SmsKeyStorage.Result.Ok);
    }

    private static SmsKeyStorage CreateStorage(ServiceProvider provider, int attempts = 5)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["sms:keycount"] = attempts.ToString(CultureInfo.InvariantCulture) })
            .Build();

        // no portal is current, as for a request the tenant of which is not resolved: the keys go under the default tenant
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, new InMemoryLockProvider());

        var machineKeys = new MachinePseudoKeys(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = "test-machine-key" })
            .Build());

        return new SmsKeyStorage(tenantManager, configuration, provider.GetRequiredService<IFusionCache>(), machineKeys);
    }
}
