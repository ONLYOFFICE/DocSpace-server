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

/// <summary>The key the service signs access tokens with and the one it encrypts codes and refresh tokens with.</summary>
public sealed record ServerKeySet(ECDsaSecurityKey Signing, SymmetricSecurityKey Encryption)
{
    public bool IsComplete => Signing != null && Encryption != null;
}

/// <summary>
/// The keys every node of the region works with, kept in the database encrypted with the instance key, so a code
/// or a token of one node is read by another and after a restart. The oldest readable key of each use, then the lowest
/// id, is the one in use. Keys are created under the distributed lock, so one node writes them and the others read
/// them; nodes without a shared lock (the in-memory one) may each keep the key they wrote. There is no rotation; a
/// key is replaced by removing its row and restarting every node.
/// </summary>
public sealed class ServerKeys(
    IDbContextFactory<IdentityDbContext> dbContextFactory,
    IDistributedLockProvider lockProvider,
    InstanceCrypto instanceCrypto,
    ILogger<ServerKeys> logger) : IDisposable
{
    internal const string LockName = "identity:oauth:keys";
    private const int EncryptionKeySize = 32;
    internal static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private ServerKeySet _keys;

    /// <summary>The keys, read once per process; a failed read is tried again by the next call.</summary>
    public async Task<ServerKeySet> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_keys != null)
        {
            return _keys;
        }

        await _gate.WaitAsync(cancellationToken);

        try
        {
            return _keys ??= await LoadAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }

    private async Task<ServerKeySet> LoadAsync(CancellationToken cancellationToken)
    {
        var keys = await ReadAsync(cancellationToken);

        if (keys.IsComplete)
        {
            return keys;
        }

        // Two nodes that start on an empty table would each write a set; under the lock the second one finds the first's.
        await using (await lockProvider.TryAcquireLockAsync(LockName, LockTimeout, cancellationToken: cancellationToken))
        {
            keys = await ReadAsync(cancellationToken);
            var created = new List<OAuthKey>();

            if (keys.Signing == null)
            {
                using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                created.Add(NewKey(OAuthKey.Signing, ecdsa.ExportPkcs8PrivateKey()));
            }

            if (keys.Encryption == null)
            {
                created.Add(NewKey(OAuthKey.Encryption, RandomNumberGenerator.GetBytes(EncryptionKeySize)));
            }

            if (created.Count > 0)
            {
                await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);
                context.Keys.AddRange(created);
                await context.SaveChangesAsync(cancellationToken);
                logger.InformationServerKeysCreated(string.Join(", ", created.Select(k => k.Use)));
            }
        }

        // Read back, not kept from above: a node without a shared lock may have written its keys first.
        keys = await ReadAsync(cancellationToken);

        return keys.IsComplete ? keys : throw new InvalidOperationException("The keys of the identity service could not be read back after they were stored.");
    }

    private OAuthKey NewKey(string use, byte[] material)
    {
        return new OAuthKey
        {
            Id = Guid.NewGuid().ToString(),
            Use = use,
            Value = instanceCrypto.Encrypt(Convert.ToBase64String(material)),
            CreatedOn = DateTime.UtcNow
        };
    }

    private async Task<ServerKeySet> ReadAsync(CancellationToken cancellationToken)
    {
        ECDsaSecurityKey signing = null;
        SymmetricSecurityKey encryption = null;

        await using var context = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        await foreach (var row in context.KeysAsync().WithCancellation(cancellationToken))
        {
            // A key written under another instance key is of no use to this one; the Java service skips it as well.
            try
            {
                var material = Convert.FromBase64String(instanceCrypto.Decrypt(row.Value));

                if (row.Use == OAuthKey.Signing && signing == null)
                {
                    var ecdsa = ECDsa.Create();
                    ecdsa.ImportPkcs8PrivateKey(material, out _);
                    signing = new ECDsaSecurityKey(ecdsa) { KeyId = row.Id };
                }
                else if (row.Use == OAuthKey.Encryption && encryption == null && material.Length == EncryptionKeySize)
                {
                    encryption = new SymmetricSecurityKey(material) { KeyId = row.Id };
                }
            }
            catch (Exception e) when (e is CryptographicException or FormatException)
            {
                logger.WarningServerKeyUnreadable(row.Id, e);
            }
        }

        return new ServerKeySet(signing, encryption);
    }
}

/// <summary>Hands the stored keys to the OpenIddict server in place of keys of the process.</summary>
public sealed class ServerKeysSetup(ServerKeys keys) : IConfigureOptions<OpenIddictServerOptions>
{
    public void Configure(OpenIddictServerOptions options)
    {
        // Options are built synchronously. The keys are normally loaded by then (ServerKeysLoader); the wait is for
        // options that are asked for before the host has started. On the thread pool, off any caller's context.
        var set = Task.Run(() => keys.GetAsync()).GetAwaiter().GetResult();

        options.SigningCredentials.Add(new SigningCredentials(set.Signing, SecurityAlgorithms.EcdsaSha256));
        options.EncryptionCredentials.Add(new EncryptingCredentials(set.Encryption, SecurityAlgorithms.Aes256KW, SecurityAlgorithms.Aes256CbcHmacSha512));
    }
}

/// <summary>Reads or creates the keys when the host starts: a node that cannot get them does not start serving.</summary>
public sealed class ServerKeysLoader(ServerKeys keys) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await keys.GetAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
