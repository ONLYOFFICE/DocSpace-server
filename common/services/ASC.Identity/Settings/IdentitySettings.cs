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

namespace ASC.Identity.Settings;

/// <summary>The settings of the identity service, read once and checked against their bounds.</summary>
public sealed class IdentitySettings
{
    public const string DefaultRegion = "local";
    public const string DefaultInternalIssuer = "https://identity.docspace.internal/";
    public const int DefaultClientsPerTenant = 30;
    public const int DefaultClientsPerUser = 10;

    /// <summary>The name of this node's region; the prefix of the codes and refresh tokens it issues.</summary>
    public string Region { get; private init; } = DefaultRegion;

    /// <summary>The issuer of the service's own codes and refresh tokens, the same on every host the service answers on.</summary>
    public Uri InternalIssuer { get; private init; } = new(DefaultInternalIssuer);

    public TimeSpan AccessTokenLifetime { get; private init; }

    public TimeSpan AuthorizationCodeLifetime { get; private init; }

    public TimeSpan RefreshTokenLifetime { get; private init; }

    /// <summary>An authorization or a consent not used for this long is removed.</summary>
    public TimeSpan UnusedGrantLifetime { get; private init; }

    /// <summary>How often a node tries to remove the unused authorizations, tokens and consents.</summary>
    public TimeSpan PrunePeriod { get; private init; }

    /// <summary>How old the grants of a client that is gone must be before this region removes them.</summary>
    public TimeSpan RemovedClientGrace { get; private init; }

    /// <summary>The user has this long on the consent page; a later decision is refused.</summary>
    public TimeSpan ConsentRequestLifetime { get; private init; }

    /// <summary>A portal holds at most this many clients.</summary>
    public int ClientsPerTenant { get; private init; } = DefaultClientsPerTenant;

    /// <summary>A member holds at most this many clients of a portal.</summary>
    public int ClientsPerUser { get; private init; } = DefaultClientsPerUser;

    /// <summary>Region name to the internal address of an identity node of that region; this node's own region is never in it.</summary>
    public IReadOnlyDictionary<string, Uri> Peers { get; private init; } = new Dictionary<string, Uri>();

    public ClientStoreKind ClientStore { get; private init; }

    public DynamoDbSettings DynamoDb { get; private init; }

    /// <summary>Whether a start moves the Java service's clients and consents (decision 10): identity:javaMigration:enabled, true by default.</summary>
    public bool JavaMigrationEnabled { get; private init; } = true;

    /// <summary>
    /// How the Java service encrypted the secrets of its MySQL tables: identity:javaMigration:encryption (aes, the Java
    /// default, or noop) and identity:javaMigration:encryptionSecret, else SPRING_APPLICATION_ENCRYPTION_SECRET, which the
    /// installations wrote for the Java service. Null for aes without a secret.
    /// </summary>
    public JavaEncryption JavaMigrationEncryption { get; private init; }

    public static IdentitySettings Read(IConfiguration configuration, ILogger logger)
    {
        var region = ReadRegion(configuration["identity:region"], logger);

        // identity:lifetime:accessToken, d.hh:mm:ss, 1 minute to 1 day, e.g. "0.01:00:00" for an hour
        var accessToken = configuration.ReadInterval("identity:lifetime:accessToken",
            TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(1), TimeSpan.FromDays(1), logger);

        // identity:lifetime:authorizationCode, d.hh:mm:ss, 10 seconds to 10 minutes, e.g. "0.00:01:00" for a minute
        var authorizationCode = configuration.ReadInterval("identity:lifetime:authorizationCode",
            TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(10), logger);

        // identity:lifetime:refreshToken, d.hh:mm:ss, 1 day to 365 days, e.g. "60.00:00:00" for 60 days.
        // The minimum is a day, the maximum of the access token, so a refresh token lasts at least as long as the token it renews.
        var refreshToken = configuration.ReadInterval("identity:lifetime:refreshToken",
            TimeSpan.FromDays(60), TimeSpan.FromDays(1), TimeSpan.FromDays(365), logger);

        // identity:lifetime:unusedGrant, d.hh:mm:ss, 1 day to 365 days, e.g. "30.00:00:00" for 30 days
        var unusedGrant = configuration.ReadInterval("identity:lifetime:unusedGrant",
            TimeSpan.FromDays(30), TimeSpan.FromDays(1), TimeSpan.FromDays(365), logger);

        // identity:prune:period, d.hh:mm:ss, 1 minute to 1 day, e.g. "0.01:00:00" for an hour, as the Java service's job
        var prunePeriod = configuration.ReadInterval("identity:prune:period",
            TimeSpan.FromHours(1), TimeSpan.FromMinutes(1), TimeSpan.FromDays(1), logger);

        // identity:removedClientGrace, d.hh:mm:ss, 30 seconds to 1 hour, e.g. "0.00:01:00" for a minute, as the Java
        // service's IDENTITY_REMOVED_CLIENT_GRACE. The minimum is how long a node keeps a client it has read: the run
        // after a delete comes once no node issues a grant from its copy.
        var removedClientGrace = configuration.ReadInterval("identity:removedClientGrace",
            TimeSpan.FromMinutes(1), DynamoClients.CacheDuration, TimeSpan.FromHours(1), logger);

        // identity:lifetime:consentRequest, d.hh:mm:ss, 1 minute to 1 day, e.g. "0.01:00:00" for an hour
        var consentRequest = configuration.ReadInterval("identity:lifetime:consentRequest",
            TimeSpan.FromHours(1), TimeSpan.FromMinutes(1), TimeSpan.FromDays(1), logger);

        // identity:limits:clientsPerTenant, a count, 1 to 10000, e.g. "30"
        var clientsPerTenant = configuration.ReadInt("identity:limits:clientsPerTenant", DefaultClientsPerTenant, 1, 10000, logger);

        // identity:limits:clientsPerUser, a count, 1 to 10000, e.g. "10"
        var clientsPerUser = configuration.ReadInt("identity:limits:clientsPerUser", DefaultClientsPerUser, 1, 10000, logger);

        var clientStore = ReadClientStore(configuration["identity:clients:store"]);
        var dynamoDb = DynamoDbSettings.Read(configuration, logger);
        if (clientStore == ClientStoreKind.DynamoDb && dynamoDb.Encryption == null)
        {
            // Not the database instead: the clients of SaaS are in the table. Secrets cannot be read or checked until it is set.
            logger.ErrorDynamoDbEncryptionSecretMissing();
        }

        return new IdentitySettings
        {
            ClientsPerTenant = clientsPerTenant,
            ClientsPerUser = clientsPerUser,
            Region = region,
            InternalIssuer = ReadInternalIssuer(configuration["identity:internalIssuer"], logger),
            AccessTokenLifetime = accessToken,
            AuthorizationCodeLifetime = authorizationCode,
            RefreshTokenLifetime = refreshToken,
            UnusedGrantLifetime = unusedGrant,
            PrunePeriod = prunePeriod,
            RemovedClientGrace = removedClientGrace,
            ConsentRequestLifetime = consentRequest,
            Peers = ReadPeers(configuration, region, logger),
            ClientStore = clientStore,
            DynamoDb = dynamoDb,
            // identity:javaMigration:enabled, a flag, true by default
            JavaMigrationEnabled = configuration.ReadBool("identity:javaMigration:enabled", true, logger),
            JavaMigrationEncryption = ReadJavaMigrationEncryption(configuration, logger)
        };
    }

    private static JavaEncryption ReadJavaMigrationEncryption(IConfiguration configuration, ILogger logger)
    {
        var type = configuration["identity:javaMigration:encryption"]?.Trim();
        if (string.Equals(type, "noop", StringComparison.OrdinalIgnoreCase))
        {
            return JavaEncryption.None;
        }

        if (!string.IsNullOrEmpty(type) && !string.Equals(type, "aes", StringComparison.OrdinalIgnoreCase))
        {
            logger.WarningJavaMigrationEncryptionInvalid(type);
        }

        var secret = configuration["identity:javaMigration:encryptionSecret"];
        if (string.IsNullOrEmpty(secret))
        {
            secret = configuration["SPRING_APPLICATION_ENCRYPTION_SECRET"];
        }

        return string.IsNullOrEmpty(secret) ? null : JavaEncryption.WithAes(secret);
    }

    /// <summary>
    /// identity:clients:store is "database" (when the key is missing as well) or "dynamodb". Any other value stops the
    /// start: the key names where the clients are, as a connection string does, and the service on the other store finds
    /// none of them and writes the new ones where the right store never reads them.
    /// </summary>
    /// <exception cref="InvalidOperationException">The value is neither of the two.</exception>
    internal static ClientStoreKind ReadClientStore(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || string.Equals(value.Trim(), "database", StringComparison.OrdinalIgnoreCase))
        {
            return ClientStoreKind.Database;
        }

        if (string.Equals(value.Trim(), "dynamodb", StringComparison.OrdinalIgnoreCase))
        {
            return ClientStoreKind.DynamoDb;
        }

        throw new InvalidOperationException($"identity:clients:store '{value}' is neither 'database' nor 'dynamodb'.");
    }

    /// <summary>A region name is 1 to 16 ASCII letters and digits, kept in lower case: it is the part of a token before the colon.</summary>
    internal static bool IsRegionName(string value)
    {
        return !string.IsNullOrEmpty(value) && value.Length <= 16 && value.All(char.IsAsciiLetterOrDigit);
    }

    private static string ReadRegion(string value, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DefaultRegion;
        }

        value = value.Trim().ToLowerInvariant();
        if (IsRegionName(value))
        {
            return value;
        }

        logger.WarningRegionInvalid(value, DefaultRegion);

        return DefaultRegion;
    }

    private static Uri ReadInternalIssuer(string value, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new Uri(DefaultInternalIssuer);
        }

        if (Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            return uri;
        }

        logger.WarningInternalIssuerInvalid(value, DefaultInternalIssuer);

        return new Uri(DefaultInternalIssuer);
    }

    /// <summary>
    /// identity:peers:{region} is the internal http(s) address of an identity node of another region,
    /// e.g. identity:peers:us = "http://identity.us.internal:5028". A bad entry is left out with a warning.
    /// </summary>
    private static Dictionary<string, Uri> ReadPeers(IConfiguration configuration, string region, ILogger logger)
    {
        var peers = new Dictionary<string, Uri>(StringComparer.OrdinalIgnoreCase);
        var section = configuration.GetSection("identity:peers");

        // One value instead of one key per region names no region.
        if (!string.IsNullOrEmpty(section.Value))
        {
            logger.WarningPeerInvalid(section.Path, section.Value);
        }

        foreach (var child in section.GetChildren())
        {
            var name = child.Key.ToLowerInvariant();
            if (name == region)
            {
                logger.WarningPeerIsOwnRegion(name);

                continue;
            }

            if (!IsRegionName(name)
                || !Uri.TryCreate(child.Value, UriKind.Absolute, out var address)
                || (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp))
            {
                logger.WarningPeerInvalid(child.Path, child.Value);

                continue;
            }

            peers[name] = address;
        }

        return peers;
    }
}
