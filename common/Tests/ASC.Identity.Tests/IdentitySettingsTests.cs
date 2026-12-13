using ASC.Identity.Extensions;
using ASC.Identity.Settings;

using FluentAssertions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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
        settings.Peers.Should().BeEmpty();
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
    public void Peers_WrittenAsOneValue_AreNotAList()
    {
        var (settings, _) = Read(new() { ["identity:peers"] = "us=http://identity.us.internal" });

        settings.Peers.Should().BeEmpty();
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
            ["identity:peers:us"] = "?"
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
