using ASC.Common.Logging;
using ASC.Identity.Core.EF;
using ASC.Identity.Extensions;

using FluentAssertions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ASC.Identity.Tests.Stores;

/// <summary>The context the OpenIddict stores get from a scope, and what the pool does with it afterwards. No database.</summary>
public class ScopedContextTests
{
    [Fact]
    public async Task ScopedContext_Tracks_AndThePoolHandsTheSameContextOutUntrackedAgain()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:default:name"] = "default",
                ["ConnectionStrings:default:connectionString"] = "Server=127.0.0.1;Port=1;Database=none",
                ["ConnectionStrings:default:providerName"] = "MySql.Data.MySqlClient",
                ["mysqlServerVersion"] = "8.0.36"
            })
            .Build();

        await using var provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<EFLoggerFactory>()
            .AddIdentityServices(configuration)
            .BuildServiceProvider();

        IdentityDbContext scoped;

        await using (var scope = provider.CreateAsyncScope())
        {
            scoped = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            scoped.ChangeTracker.QueryTrackingBehavior.Should().Be(QueryTrackingBehavior.TrackAll);
        }

        await using var pooled = await provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);

        pooled.Should().BeSameAs(scoped, "the scope returned its context to the pool");
        pooled.ChangeTracker.QueryTrackingBehavior.Should().Be(QueryTrackingBehavior.NoTracking);
    }
}
