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

using System.Security.Cryptography;

using ASC.Common.Logging;
using ASC.Common.Threading.DistributedLock.Abstractions;
using ASC.Common.Threading.DistributedLock.InMemoryLock;
using ASC.Identity.Authorization;
using ASC.Identity.Core.EF;
using ASC.Identity.Core.EF.Model;
using ASC.Identity.Extensions;
using ASC.Security.Cryptography;

using FluentAssertions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ASC.Identity.Tests.Stores;

/// <summary>
/// Each test works under an instance key of its own, so the keys other hosts keep in the same table are
/// unreadable to it and its table is empty as far as it can tell. The rows it writes are removed after it.
/// </summary>
[Collection(IdentityDatabase.Collection)]
public sealed class ServerKeysTests : IAsyncDisposable
{
    private readonly List<ServiceProvider> _nodes = [];
    private readonly string _machineKey = "identity-keys-tests-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4));

    [Fact]
    public async Task NodesThatStartTogetherOnNoKeys_StoreOneSigningAndOneEncryptionKey_TheSameForAll()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var nodes = Enumerable.Range(0, 4).Select(_ => Node(_machineKey)).ToList();

        var sets = await Task.WhenAll(nodes.Select(n => Task.Run(() => n.GetAsync(TestContext.Current.CancellationToken))));

        sets.Select(s => s.Signing.KeyId).Distinct().Should().ContainSingle();
        sets.Select(s => s.Encryption.KeyId).Distinct().Should().ContainSingle();
        (await OwnRowsAsync()).Select(r => r.Use).Should().BeEquivalentTo(OAuthKey.Signing, OAuthKey.Encryption);
    }

    [Fact]
    public async Task NodeThatStartsLater_ReadsTheStoredKeys_WithTheSamePrivateKey_AndWritesNone()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var first = await Node(_machineKey).GetAsync(TestContext.Current.CancellationToken);

        var later = await Node(_machineKey).GetAsync(TestContext.Current.CancellationToken);

        later.Signing.KeyId.Should().Be(first.Signing.KeyId);
        later.Encryption.KeyId.Should().Be(first.Encryption.KeyId);
        later.Encryption.Key.Should().Equal(first.Encryption.Key).And.HaveCount(32);
        var data = RandomNumberGenerator.GetBytes(16);
        later.Signing.ECDsa.VerifyData(data, first.Signing.ECDsa.SignData(data, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256).Should().BeTrue();
        (await OwnRowsAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task StoredKey_IsEncryptedWithTheInstanceKey_AndANodeWithAnotherOneSkipsItAndMakesItsOwn()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var first = await Node(_machineKey).GetAsync(TestContext.Current.CancellationToken);
        var rows = await OwnRowsAsync();

        var other = await Node(_otherMachineKey).GetAsync(TestContext.Current.CancellationToken);

        var stored = rows.Single(r => r.Use == OAuthKey.Encryption).Value;
        stored.Should().NotBe(Convert.ToBase64String(first.Encryption.Key));
        Convert.FromBase64String(Crypto(_machineKey).Decrypt(stored)).Should().Equal(first.Encryption.Key);
        other.Signing.KeyId.Should().NotBe(first.Signing.KeyId);
        other.Encryption.KeyId.Should().NotBe(first.Encryption.KeyId);
    }

    /// <summary>Nodes that each wrote a key agree on one of them only if all take the same: the oldest, then the lowest id.</summary>
    [Fact]
    public async Task OfSeveralStoredKeys_TheOldestOfEachUse_IsTheOneInUse()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var first = await Node(_machineKey).GetAsync(TestContext.Current.CancellationToken);
        var own = await OwnRowsAsync();
        var crypto = Crypto(_machineKey);
        var rows = new List<OAuthKey>();

        foreach (var row in own)
        {
            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var material = row.Use == OAuthKey.Signing ? ecdsa.ExportPkcs8PrivateKey() : RandomNumberGenerator.GetBytes(32);
            rows.Add(new OAuthKey { Id = "older-" + Guid.NewGuid().ToString("N")[..20], Use = row.Use, Value = crypto.Encrypt(Convert.ToBase64String(material)), CreatedOn = row.CreatedOn.AddDays(-1) });
            rows.Add(new OAuthKey { Id = "newer-" + Guid.NewGuid().ToString("N")[..20], Use = row.Use, Value = crypto.Encrypt(Convert.ToBase64String(material)), CreatedOn = row.CreatedOn.AddDays(1) });
        }

        await using (var context = await _nodes[0].GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            context.Keys.AddRange(rows);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var later = await Node(_machineKey).GetAsync(TestContext.Current.CancellationToken);

        later.Signing.KeyId.Should().StartWith("older-").And.NotBe(first.Signing.KeyId);
        later.Encryption.KeyId.Should().StartWith("older-");
    }

    private readonly string _otherMachineKey = "identity-keys-tests-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4));

    private ServerKeys Node(string machineKey)
    {
        var configuration = Configuration(machineKey);
        var provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddSingleton<IDistributedLockProvider, InMemoryLockProvider>()
            .AddIdentityServices(configuration)
            .BuildServiceProvider();
        _nodes.Add(provider);

        return provider.GetRequiredService<ServerKeys>();
    }

    private static IConfiguration Configuration(string machineKey)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                ["ConnectionStrings:default:connectionString"] = IdentityDatabase.ConnectionString,
                ["ConnectionStrings:default:providerName"] = "MySql.Data.MySqlClient",
                ["core:machinekey"] = machineKey
            })
            .Build();
    }

    private static InstanceCrypto Crypto(string machineKey)
    {
        return new InstanceCrypto(new MachinePseudoKeys(Configuration(machineKey)));
    }

    /// <summary>The rows this test's instance keys read: the ones it wrote.</summary>
    private async Task<List<OAuthKey>> OwnRowsAsync(params string[] machineKeys)
    {
        var cryptos = (machineKeys.Length == 0 ? [_machineKey] : machineKeys).Select(Crypto).ToList();
        await using var context = await _nodes[0].GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
        var rows = await context.Keys.ToListAsync(TestContext.Current.CancellationToken);

        return [.. rows.Where(r => cryptos.Any(c => Readable(c, r.Value)))];
    }

    public async ValueTask DisposeAsync()
    {
        if (_nodes.Count > 0)
        {
            var rows = await OwnRowsAsync(_machineKey, _otherMachineKey);
            await using var context = await _nodes[0].GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync();
            context.Keys.RemoveRange(rows);
            await context.SaveChangesAsync();
        }

        foreach (var node in _nodes)
        {
            await node.DisposeAsync();
        }
    }

    private static bool Readable(InstanceCrypto crypto, string value)
    {
        try
        {
            Convert.FromBase64String(crypto.Decrypt(value));

            return true;
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return false;
        }
    }
}
