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

/// <summary>Where the clients are kept (decision 25): the region's database, or in SaaS the Java service's DynamoDB table.</summary>
public enum ClientStoreKind
{
    Database,
    DynamoDb
}

/// <summary>The DynamoDB table of the clients, read from identity:dynamodb:*.</summary>
public sealed partial class DynamoDbSettings
{
    /// <summary>The Java service's default, spring.cloud.aws.dynamodb.tables.registeredClient.</summary>
    public const string DefaultTableName = "RegisteredClient";

    /// <summary>The region requests are signed for when <see cref="ServiceUrl"/> names a local DynamoDB.</summary>
    public const string DefaultLocalRegion = "us-east-1";

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
    public const int DefaultMaxRetries = 2;

    /// <summary>
    /// How long the attempts of one request may take together, counted at their timeouts: a sign-in waits for them all.
    /// The back-off of the SDK between attempts comes on top.
    /// </summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(1);

    public string TableName { get; private init; } = DefaultTableName;

    /// <summary>The AWS region of the table; null leaves it to the SDK (AWS_REGION, the instance profile), as the Java service's region.auto.</summary>
    public string Region { get; private init; }

    /// <summary>The address of a DynamoDB other than AWS, such as DynamoDB local; null is AWS.</summary>
    public Uri ServiceUrl { get; private init; }

    /// <summary>The access key and its secret, both or neither; neither leaves the credentials to the SDK.</summary>
    public string AccessKey { get; private init; }

    public string SecretKey { get; private init; }

    /// <summary>Create the table with the Java schema when it is missing; only for a DynamoDB at <see cref="ServiceUrl"/>.</summary>
    public bool CreateTable { get; private init; }

    /// <summary>
    /// How the Java service encrypts the secrets of the table: identity:dynamodb:encryption (aes, the Java default, or
    /// noop) and identity:dynamodb:encryptionSecret, its spring.application.encryption.secret. Null for aes without a secret.
    /// </summary>
    public JavaEncryption Encryption { get; private init; }

    /// <summary>The timeout the client of the table is given, <c>AmazonDynamoDBConfig.Timeout</c>.</summary>
    public TimeSpan Timeout { get; private init; } = DefaultTimeout;

    /// <summary>The retries the client of the table is allowed, <c>AmazonDynamoDBConfig.MaxErrorRetry</c>.</summary>
    public int MaxRetries { get; private init; } = DefaultMaxRetries;

    internal static DynamoDbSettings Read(IConfiguration configuration, ILogger logger)
    {
        var tableName = configuration["identity:dynamodb:table"]?.Trim();
        if (string.IsNullOrEmpty(tableName))
        {
            tableName = DefaultTableName;
        }
        else if (!TableNameRegex().IsMatch(tableName))
        {
            logger.WarningDynamoDbTableInvalid(tableName, DefaultTableName);
            tableName = DefaultTableName;
        }

        var region = configuration["identity:dynamodb:region"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(region))
        {
            region = null;
        }
        else if (!RegionRegex().IsMatch(region))
        {
            logger.WarningDynamoDbRegionInvalid(region);
            region = null;
        }

        var serviceUrlValue = configuration["identity:dynamodb:serviceUrl"]?.Trim();
        Uri serviceUrl = null;
        if (!string.IsNullOrEmpty(serviceUrlValue))
        {
            if (Uri.TryCreate(serviceUrlValue, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            {
                serviceUrl = uri;
            }
            else
            {
                logger.WarningDynamoDbServiceUrlInvalid(serviceUrlValue);
            }
        }

        var accessKey = configuration["identity:dynamodb:accessKey"];
        var secretKey = configuration["identity:dynamodb:secretKey"];
        if (string.IsNullOrEmpty(accessKey) != string.IsNullOrEmpty(secretKey))
        {
            logger.WarningDynamoDbKeyWithoutSecret();
            accessKey = null;
            secretKey = null;
        }

        // identity:dynamodb:createTable, a flag, false by default; never against AWS itself
        var createTable = configuration.ReadBool("identity:dynamodb:createTable", false, logger);
        if (createTable && serviceUrl == null)
        {
            logger.WarningDynamoDbCreateTableWithoutServiceUrl();
            createTable = false;
        }

        var encryptionType = configuration["identity:dynamodb:encryption"]?.Trim();
        var encryptionSecret = configuration["identity:dynamodb:encryptionSecret"];
        JavaEncryption encryption;
        if (string.Equals(encryptionType, "noop", StringComparison.OrdinalIgnoreCase))
        {
            encryption = JavaEncryption.None;
        }
        else
        {
            if (!string.IsNullOrEmpty(encryptionType) && !string.Equals(encryptionType, "aes", StringComparison.OrdinalIgnoreCase))
            {
                logger.WarningDynamoDbEncryptionInvalid(encryptionType);
            }

            encryption = string.IsNullOrEmpty(encryptionSecret) ? null : JavaEncryption.WithAes(encryptionSecret);
        }

        // identity:dynamodb:timeout, d.hh:mm:ss, 1 second to 1 minute, e.g. "0.00:00:05" for 5 seconds. A sign-in waits
        // for the table, so neither bound leaves the client without a limit.
        var timeout = configuration.ReadInterval("identity:dynamodb:timeout",
            DefaultTimeout, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1), logger);

        // identity:dynamodb:maxRetries, a count, 0 to 10, e.g. "2"; 0 allows no retry
        var maxRetries = configuration.ReadInt("identity:dynamodb:maxRetries", DefaultMaxRetries, 0, 10, logger);

        // The timeout is at most MaxWait, so one attempt always fits.
        var attempts = (int)(MaxWait.Ticks / timeout.Ticks);
        if (maxRetries + 1 > attempts)
        {
            logger.WarningDynamoDbRetriesReduced(maxRetries, timeout, attempts - 1);
            maxRetries = attempts - 1;
        }

        return new DynamoDbSettings
        {
            Timeout = timeout,
            MaxRetries = maxRetries,
            TableName = tableName,
            Region = region,
            ServiceUrl = serviceUrl,
            AccessKey = string.IsNullOrEmpty(accessKey) ? null : accessKey,
            SecretKey = string.IsNullOrEmpty(secretKey) ? null : secretKey,
            CreateTable = createTable,
            Encryption = encryption
        };
    }

    /// <summary>The client of the table: AWS in <see cref="Region"/>, or the DynamoDB at <see cref="ServiceUrl"/>.</summary>
    public IAmazonDynamoDB CreateClient()
    {
        var config = CreateConfig();

        return AccessKey == null
            ? new AmazonDynamoDBClient(config)
            : new AmazonDynamoDBClient(new BasicAWSCredentials(AccessKey, SecretKey), config);
    }

    internal AmazonDynamoDBConfig CreateConfig()
    {
        var config = new AmazonDynamoDBConfig { Timeout = Timeout, MaxErrorRetry = MaxRetries };
        if (ServiceUrl != null)
        {
            config.ServiceURL = ServiceUrl.ToString();
            config.AuthenticationRegion = Region ?? DefaultLocalRegion;
        }
        else if (Region != null)
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(Region);
        }

        return config;
    }

    // The DynamoDB rule for a table name.
    [GeneratedRegex("^[A-Za-z0-9_.-]{3,255}$")]
    private static partial Regex TableNameRegex();

    // An AWS region name such as eu-central-1 or us-gov-west-1.
    [GeneratedRegex("^[a-z]{2}(-[a-z]+)+-[0-9]{1,2}$")]
    private static partial Regex RegionRegex();
}
