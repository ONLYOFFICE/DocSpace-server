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

namespace ASC.Identity.Tests;

public class IdentitySettingsTests
{
    [Fact]
    public void MissingSection_GivesTheDefaults_WithoutWarnings()
    {
        var (settings, warnings) = Read([]);

        settings.Region.Should().Be("local");
        settings.InternalIssuer.Should().Be(new Uri(IdentitySettings.DefaultInternalIssuer));
        settings.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(60));
        settings.AuthorizationCodeLifetime.Should().Be(TimeSpan.FromMinutes(1));
        settings.RefreshTokenLifetime.Should().Be(TimeSpan.FromDays(60));
        settings.UnusedGrantLifetime.Should().Be(TimeSpan.FromDays(30));
        settings.ConsentRequestLifetime.Should().Be(TimeSpan.FromHours(1));
        settings.PrunePeriod.Should().Be(TimeSpan.FromHours(1));
        settings.RemovedClientGrace.Should().Be(TimeSpan.FromMinutes(1));
        settings.Peers.Should().BeEmpty();
        settings.JavaMigrationEnabled.Should().BeTrue();
        settings.JavaMigrationEncryption.Should().BeNull();
        warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "own", null, "own", false)]
    [InlineData(null, null, "installed", "installed", false)]
    [InlineData("aes", "own", "installed", "own", false)]
    [InlineData("rsa", null, "installed", "installed", true)]
    public void JavaMigrationEncryption_IsAesWithItsOwnSecret_OrTheOneInstalledForTheJavaService(
        string? type, string? secret, string? installed, string expected, bool warned)
    {
        var (settings, warnings) = Read(new()
        {
            ["identity:javaMigration:encryption"] = type,
            ["identity:javaMigration:encryptionSecret"] = secret,
            ["SPRING_APPLICATION_ENCRYPTION_SECRET"] = installed
        });

        settings.JavaMigrationEncryption!.Aes.Should().BeTrue();
        settings.JavaMigrationEncryption.Secret.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Fact]
    public void JavaMigration_CanBeSwitchedOff_AndTheNoopTypeNeedsNoSecret()
    {
        var (settings, warnings) = Read(new() { ["identity:javaMigration:enabled"] = "false", ["identity:javaMigration:encryption"] = "noop" });

        settings.JavaMigrationEnabled.Should().BeFalse();
        settings.JavaMigrationEncryption.Should().Be(ASC.Identity.Migration.JavaEncryption.None);
        warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("EU", "eu", false)]
    [InlineData(" us ", "us", false)]
    [InlineData("eu:west", "local", true)]
    [InlineData("eu-west", "local", true)]
    [InlineData("abcdefghijklmnopq", "local", true)]
    [InlineData("", "local", false)]
    public void Region_IsALowerCaseName_OrTheDefaultWithAWarning(string value, string expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:region"] = value });

        settings.Region.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("https://identity.example/", "https://identity.example/", false)]
    [InlineData("ftp://identity.example/", IdentitySettings.DefaultInternalIssuer, true)]
    [InlineData("identity", IdentitySettings.DefaultInternalIssuer, true)]
    public void InternalIssuer_IsAnAbsoluteHttpAddress_OrTheDefaultWithAWarning(string value, string expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:internalIssuer"] = value });

        settings.InternalIssuer.Should().Be(new Uri(expected));
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Fact]
    public void Peers_KeepValidEntries_AndLeaveOutTheOwnRegionAndBadOnes_EachWithAWarning()
    {
        var (settings, warnings) = Read(new()
        {
            ["identity:region"] = "eu",
            ["identity:peers:US"] = "http://identity.us.internal:5028",
            ["identity:peers:eu"] = "http://identity.eu.internal:5028",
            ["identity:peers:ap"] = "not an address",
            ["identity:peers:a-b"] = "http://identity.ab.internal"
        });

        settings.Peers.Should().ContainSingle();
        settings.Peers["us"].Should().Be(new Uri("http://identity.us.internal:5028"));
        warnings.Should().HaveCount(3);
    }

    [Fact]
    public void Peers_WrittenAsOneValue_AreNotAList_AndWarn()
    {
        var (settings, warnings) = Read(new() { ["identity:peers"] = "us=http://identity.us.internal" });

        settings.Peers.Should().BeEmpty();
        warnings.Should().ContainSingle();
    }

    [Fact]
    public void RefreshTokenLifetime_NeverFallsBelowTheLongestAccessToken()
    {
        var (settings, warnings) = Read(new()
        {
            ["identity:lifetime:accessToken"] = "5.00:00:00",
            ["identity:lifetime:refreshToken"] = "0.00:00:01"
        });

        settings.AccessTokenLifetime.Should().Be(TimeSpan.FromDays(1));
        settings.RefreshTokenLifetime.Should().Be(TimeSpan.FromDays(1));
        settings.RefreshTokenLifetime.Should().BeGreaterThanOrEqualTo(settings.AccessTokenLifetime);
        warnings.Should().HaveCount(2);
    }

    [Fact]
    public void ClientLimits_Are30PerPortalAnd10PerMember_WhenNotConfigured()
    {
        var (settings, warnings) = Read([]);

        settings.ClientsPerTenant.Should().Be(30);
        settings.ClientsPerUser.Should().Be(10);
        warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("5", 5, false)]
    [InlineData("1", 1, false)]
    [InlineData("10000", 10000, false)]
    [InlineData("0", 1, true)]
    [InlineData("10001", 10000, true)]
    [InlineData("many", 10, true)]
    public void ClientLimit_IsBroughtInto1To10000_AndAnUnreadableOneIsTheDefault_WithAWarning(string value, int expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:limits:clientsPerUser"] = value });

        settings.ClientsPerUser.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("0.02:00:00", 120, false)]
    [InlineData("0.00:00:59", 1, true)]
    [InlineData("1.00:00:01", 1440, true)]
    [InlineData("hourly", 60, true)]
    public void PrunePeriod_IsBroughtInto1MinuteTo1Day_AndAnUnreadableOneIsAnHour_WithAWarning(string value, int expectedMinutes, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:prune:period"] = value });

        settings.PrunePeriod.Should().Be(TimeSpan.FromMinutes(expectedMinutes));
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("0.00:00:30", 30, false)]
    [InlineData("0.00:00:29", 30, true)]
    [InlineData("0.01:00:00", 3600, false)]
    [InlineData("0.01:00:01", 3600, true)]
    [InlineData("a minute", 60, true)]
    public void RemovedClientGrace_IsBroughtInto30SecondsTo1Hour_AndAnUnreadableOneIsAMinute_WithAWarning(string value, int expectedSeconds, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:removedClientGrace"] = value });

        settings.RemovedClientGrace.Should().Be(TimeSpan.FromSeconds(expectedSeconds));
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData(null, ClientStoreKind.Database, false)]
    [InlineData("database", ClientStoreKind.Database, false)]
    [InlineData("Database", ClientStoreKind.Database, false)]
    [InlineData("dynamodb", ClientStoreKind.DynamoDb, false)]
    [InlineData("DynamoDB", ClientStoreKind.DynamoDb, false)]
    [InlineData(" dynamodb ", ClientStoreKind.DynamoDb, false)]
    public void ClientStore_IsTheDatabaseOrDynamoDb(string? value, ClientStoreKind expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:clients:store"] = value, ["identity:dynamodb:encryptionSecret"] = "s" });

        settings.ClientStore.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    /// <summary>A value that names neither store is not read as the database, where the clients of a table are not found.</summary>
    [Theory]
    [InlineData("mongo")]
    [InlineData("dynamdb")]
    [InlineData("dynamo db")]
    public void ClientStore_ThatNamesNeitherStore_StopsTheStart_NamingTheKey(string value)
    {
        var read = () => Read(new() { ["identity:clients:store"] = value, ["identity:dynamodb:encryptionSecret"] = "s" });

        read.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("identity:clients:store").And.Contain(value);
    }

    /// <summary>The cleanup after a delete waits at least as long as a node keeps a client it has read.</summary>
    [Fact]
    public void RemovedClientGrace_IsNeverShorterThanTheClientCache()
    {
        var (settings, _) = Read(new() { ["identity:removedClientGrace"] = "0.00:00:01" });

        settings.RemovedClientGrace.Should().Be(DynamoClients.CacheDuration);
    }

    [Theory]
    [InlineData(null, 5, false)]
    [InlineData("0.00:00:01", 1, false)]
    [InlineData("0.00:01:00", 60, false)]
    [InlineData("0.00:00:00", 1, true)]
    [InlineData("-0.00:00:05", 1, true)]
    [InlineData("0.00:01:01", 60, true)]
    [InlineData("soon", 5, true)]
    public void DynamoDbTimeout_IsBroughtInto1SecondTo1Minute_AndAnUnreadableOneIs5Seconds_WithAWarning(string? value, int expectedSeconds, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:timeout"] = value, ["identity:dynamodb:maxRetries"] = "0" });

        settings.DynamoDb.Timeout.Should().Be(TimeSpan.FromSeconds(expectedSeconds));
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData(null, 2, false)]
    [InlineData("0", 0, false)]
    [InlineData("10", 10, false)]
    [InlineData("-1", 0, true)]
    [InlineData("11", 10, true)]
    [InlineData("many", 2, true)]
    public void DynamoDbMaxRetries_IsBroughtInto0To10_AndAnUnreadableOneIs2_WithAWarning(string? value, int expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:maxRetries"] = value });

        settings.DynamoDb.MaxRetries.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("0.00:00:20", "2", 2, false)]
    [InlineData("0.00:00:20", "3", 2, true)]
    [InlineData("0.00:00:30", "10", 1, true)]
    [InlineData("0.00:00:31", "1", 0, true)]
    [InlineData("0.00:01:00", "0", 0, false)]
    public void DynamoDbRetries_AreReduced_SoThatTheAttemptsWaitAMinuteAtMost(string timeout, string maxRetries, int expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:timeout"] = timeout, ["identity:dynamodb:maxRetries"] = maxRetries });

        settings.DynamoDb.MaxRetries.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Fact]
    public void DynamoDbClient_IsGivenTheTimeoutAndTheRetriesOfTheSettings()
    {
        var (settings, _) = Read(new() { ["identity:dynamodb:timeout"] = "0.00:00:07", ["identity:dynamodb:maxRetries"] = "4" });

        var config = settings.DynamoDb.CreateConfig();

        config.Timeout.Should().Be(TimeSpan.FromSeconds(7));
        config.MaxErrorRetry.Should().Be(4);
    }

    [Fact]
    public void ClientStore_DynamoDbWithoutTheJavaSecret_StaysDynamoDb_AndIsReported()
    {
        var (settings, warnings) = Read(new() { ["identity:clients:store"] = "dynamodb" });

        settings.ClientStore.Should().Be(ClientStoreKind.DynamoDb, "the clients of SaaS are in the table, not in the database");
        settings.DynamoDb.Encryption.Should().BeNull();
        warnings.Should().ContainSingle().Which.Should().Contain("encryptionSecret");
    }

    [Theory]
    [InlineData(null, "s", true, false)]
    [InlineData("aes", "s", true, false)]
    [InlineData("AES", "s", true, false)]
    [InlineData("noop", null, false, false)]
    [InlineData("rsa", "s", true, true)]
    public void DynamoDbEncryption_IsTheJavaType_AesByDefault(string? type, string? secret, bool aes, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:encryption"] = type, ["identity:dynamodb:encryptionSecret"] = secret });

        settings.DynamoDb.Encryption!.Aes.Should().Be(aes);
        settings.DynamoDb.Encryption.Secret.Should().Be(aes ? secret : null);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Fact]
    public void DynamoDb_ByDefault_IsTheJavaTableInAws_WithTheSdksRegionAndCredentials()
    {
        var (settings, warnings) = Read([]);

        settings.DynamoDb.TableName.Should().Be("RegisteredClient");
        settings.DynamoDb.Region.Should().BeNull();
        settings.DynamoDb.ServiceUrl.Should().BeNull();
        settings.DynamoDb.AccessKey.Should().BeNull();
        settings.DynamoDb.SecretKey.Should().BeNull();
        settings.DynamoDb.CreateTable.Should().BeFalse();
        settings.DynamoDb.Timeout.Should().Be(TimeSpan.FromSeconds(5));
        settings.DynamoDb.MaxRetries.Should().Be(2);
        warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("main-docspace-clients", "main-docspace-clients", false)]
    [InlineData("ab", "RegisteredClient", true)]
    [InlineData("clients table", "RegisteredClient", true)]
    public void DynamoDbTable_IsADynamoDbName_OrTheJavaDefaultWithAWarning(string value, string expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:table"] = value });

        settings.DynamoDb.TableName.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("eu-central-1", "eu-central-1", false)]
    [InlineData("US-WEST-2", "us-west-2", false)]
    [InlineData("us-gov-west-1", "us-gov-west-1", false)]
    [InlineData("europe", null, true)]
    public void DynamoDbRegion_IsAnAwsRegionName_OrLeftToTheSdkWithAWarning(string value, string? expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:region"] = value });

        settings.DynamoDb.Region.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("http://localhost:8000", "http://localhost:8000/", false)]
    [InlineData("localhost:8000", null, true)]
    [InlineData("ftp://dynamo", null, true)]
    public void DynamoDbServiceUrl_IsAnAbsoluteHttpAddress_OrAwsWithAWarning(string value, string? expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:serviceUrl"] = value });

        settings.DynamoDb.ServiceUrl.Should().Be(expected == null ? null : new Uri(expected));
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("key", "secret", "key", false)]
    [InlineData("key", null, null, true)]
    [InlineData(null, "secret", null, true)]
    public void DynamoDbKeys_AreUsedTogether_OrNeitherWithAWarning(string? accessKey, string? secretKey, string? expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:accessKey"] = accessKey, ["identity:dynamodb:secretKey"] = secretKey });

        settings.DynamoDb.AccessKey.Should().Be(expected);
        settings.DynamoDb.SecretKey.Should().Be(expected == null ? null : secretKey);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Theory]
    [InlineData("http://localhost:8000", true, false)]
    [InlineData(null, false, true)]
    public void DynamoDbCreateTable_HoldsOnlyForADynamoDbAtAnAddress(string? serviceUrl, bool expected, bool warned)
    {
        var (settings, warnings) = Read(new() { ["identity:dynamodb:createTable"] = "true", ["identity:dynamodb:serviceUrl"] = serviceUrl });

        settings.DynamoDb.CreateTable.Should().Be(expected);
        warnings.Count.Should().Be(warned ? 1 : 0);
    }

    [Fact]
    public void DynamoDbClient_IsRegistered_OnlyWhenTheTableIsToBeCreated()
    {
        var without = new ServiceCollection().AddLogging().AddIdentityServices(Build([]));
        var with = new ServiceCollection().AddLogging()
            .AddIdentityServices(Build(new() { ["identity:dynamodb:createTable"] = "true", ["identity:dynamodb:serviceUrl"] = "http://localhost:8000" }));

        without.Should().NotContain(d => d.ServiceType == typeof(IAmazonDynamoDB) || d.ImplementationType == typeof(DynamoClientTableSetup));
        with.Should().ContainSingle(d => d.ServiceType == typeof(IAmazonDynamoDB));
        with.Should().ContainSingle(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(DynamoClientTableSetup));
        using var provider = with.BuildServiceProvider();
        provider.GetRequiredService<IAmazonDynamoDB>().Config.ServiceURL.Should().Be("http://localhost:8000/");
    }

    [Fact]
    public void Services_StillRegister_WithABrokenSection()
    {
        var configuration = Build(new()
        {
            ["identity:region"] = "?",
            ["identity:internalIssuer"] = "?",
            ["identity:lifetime:accessToken"] = "soon",
            ["identity:lifetime:authorizationCode"] = "-1",
            ["identity:lifetime:refreshToken"] = "",
            ["identity:lifetime:unusedGrant"] = "never",
            ["identity:peers:us"] = "?",
            // identity:clients:store is left out: a store it does not know stops the start (ClientStore_ThatNamesNeitherStore_StopsTheStart_NamingTheKey).
            ["identity:dynamodb:table"] = "?",
            ["identity:dynamodb:region"] = "?",
            ["identity:dynamodb:serviceUrl"] = "?",
            ["identity:dynamodb:accessKey"] = "?",
            ["identity:dynamodb:createTable"] = "?"
        });

        using var provider = new ServiceCollection()
            .AddLogging()
            .AddIdentityServices(configuration)
            .BuildServiceProvider();

        var settings = provider.GetRequiredService<IdentitySettings>();

        settings.Region.Should().Be("local");
        settings.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(60));
        settings.AuthorizationCodeLifetime.Should().Be(TimeSpan.FromSeconds(10));
        settings.Peers.Should().BeEmpty();
    }

    private static (IdentitySettings Settings, List<string> Warnings) Read(Dictionary<string, string?> values)
    {
        var logger = new ListLogger();

        return (IdentitySettings.Read(Build(values), logger), logger.Warnings);
    }

    private static IConfiguration Build(Dictionary<string, string?> values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private sealed class ListLogger : ILogger
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}
