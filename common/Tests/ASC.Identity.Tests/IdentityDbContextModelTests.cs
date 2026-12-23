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

/// <summary>
/// The EF model of the identity tables on both providers, checked without a database: the options point at a
/// port nothing listens on, so building the model and translating a query work and executing one cannot.
/// </summary>
public partial class IdentityDbContextModelTests
{
    private static readonly Type[] _entities = [typeof(OAuthApplication), typeof(OAuthAuthorization), typeof(OAuthScope), typeof(OAuthToken)];

    public static TheoryData<Provider> Providers => [Provider.MySql, Provider.PostgreSql];

    [Theory]
    [MemberData(nameof(Providers))]
    public void EveryTableColumnAndIndex_HasALowerCaseName(Provider provider)
    {
        using var context = Create(provider);

        foreach (var entity in _entities.Select(t => context.Model.FindEntityType(t)!))
        {
            entity.GetTableName().Should().StartWith("identity_oauth_");

            // A property OpenIddict adds in a later version arrives with its PascalCase name and fails here.
            foreach (var property in entity.GetProperties())
            {
                property.GetColumnName().Should().MatchRegex(LowerCaseName(), $"{entity.ClrType.Name}.{property.Name}");
            }

            foreach (var index in entity.GetIndexes())
            {
                index.GetDatabaseName().Should().MatchRegex(LowerCaseName(), $"index of {entity.ClrType.Name}");

                // PostgreSQL cuts an identifier at 63 bytes without an error; MySQL allows 64.
                index.GetDatabaseName()!.Length.Should().BeLessThanOrEqualTo(63, index.GetDatabaseName());
            }
        }
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void EveryForeignKey_Cascades_SoAPortalIsRemovedWithItsRows(Provider provider)
    {
        using var context = Create(provider);

        var foreignKeys = _entities.SelectMany(t => context.Model.FindEntityType(t)!.GetForeignKeys()).ToList();

        foreignKeys.Should().HaveCount(3, "application and authorization to the tenant, token to its authorization");
        foreignKeys.Should().OnlyContain(f => f.DeleteBehavior == DeleteBehavior.Cascade);
    }

    /// <summary>In SaaS the applications are not kept in this database (design decision 25).</summary>
    [Theory]
    [MemberData(nameof(Providers))]
    public void AuthorizationsAndTokens_HoldTheApplicationByItsId_WithoutAForeignKey(Provider provider)
    {
        using var context = Create(provider);

        foreach (var type in new[] { typeof(OAuthAuthorization), typeof(OAuthToken) })
        {
            var entity = context.Model.FindEntityType(type)!;

            entity.GetForeignKeys().Should().NotContain(f => f.PrincipalEntityType.ClrType == typeof(OAuthApplication));
            entity.FindProperty(nameof(OAuthAuthorization.ApplicationId))!.GetColumnName().Should().Be("application_id");
        }
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void OpenIddictConfiguration_IsKept(Provider provider)
    {
        using var context = Create(provider);

        var application = context.Model.FindEntityType(typeof(OAuthApplication))!;
        application.FindProperty(nameof(OAuthApplication.ConcurrencyToken))!.IsConcurrencyToken.Should().BeTrue();
        application.GetIndexes().Should().Contain(i => i.IsUnique && i.Properties.Single().Name == nameof(OAuthApplication.ClientId));

        var scope = context.Model.FindEntityType(typeof(OAuthScope))!;
        scope.GetIndexes().Should().Contain(i => i.IsUnique && i.Properties.Single().Name == nameof(OAuthScope.Name));

        var token = context.Model.FindEntityType(typeof(OAuthToken))!;
        token.GetIndexes().Should().Contain(i => i.IsUnique && i.Properties.Single().Name == nameof(OAuthToken.ReferenceId));
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void CreateScript_IsGenerated_WithTheFourTables(Provider provider)
    {
        using var context = Create(provider);

        var script = context.Database.GenerateCreateScript();

        script.Should().Contain("identity_oauth_applications")
            .And.Contain("identity_oauth_authorizations")
            .And.Contain("identity_oauth_scopes")
            .And.Contain("identity_oauth_tokens")
            .And.Contain("identity_oauth_keys");
    }

    /// <summary>The lookup of the Java tables is raw SQL, and each database has its own function for the current schema.</summary>
    [Theory]
    [InlineData(Provider.MySql, "DATABASE()", "current_schema()")]
    [InlineData(Provider.PostgreSql, "current_schema()", "DATABASE()")]
    public void JavaTablesPresent_AsksWithTheFunctionOfItsDatabase(Provider provider, string expected, string other)
    {
        using var context = Create(provider);

        context.JavaTablesPresent().ToQueryString().Should().Contain(expected).And.NotContain(other);
    }

    /// <summary>
    /// A compiled query is bound to the first model it runs against, so one test process translates the queries
    /// for one provider: MySQL, or PostgreSQL when IDENTITY_TESTS_QUERY_PROVIDER=PostgreSql.
    /// </summary>
    private static readonly Provider _queryProvider =
        Enum.TryParse<Provider>(Environment.GetEnvironmentVariable("IDENTITY_TESTS_QUERY_PROVIDER"), true, out var provider) ? provider : Provider.MySql;

    /// <summary>The catalogue of the Java service: the rows of identity_scopes after its migrations V1_3 and V1_10.</summary>
    [Theory]
    [MemberData(nameof(Providers))]
    public void ScopeCatalogue_IsSeededWithTheElevenScopesOfTheJavaService(Provider provider)
    {
        using var context = Create(provider);
        var model = context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;

        var seeded = model.FindEntityType(typeof(OAuthScope))!.GetSeedData()
            .Select(r => $"{r["Name"]}|{r["Group"]}|{r["Type"]}");

        seeded.Should().BeEquivalentTo(
            "accounts:read|accounts|read", "accounts:write|accounts|write",
            "accounts.self:read|profiles|read", "accounts.self:write|profiles|write",
            "ai:read|ai|read", "ai:write|ai|write",
            "files:read|files|read", "files:write|files|write",
            "rooms:read|rooms|read", "rooms:write|rooms|write",
            "openid|openid|openid");
    }

    public static TheoryData<string> Queries => [.. QueryMethods().Select(m => m.Name)];

    [Fact]
    public void QueryMethods_AreFound()
    {
        QueryMethods().Select(m => m.Name).Should().BeEquivalentTo(
            "ApplicationAsync", "ApplicationsAsync", "ApplicationsCountAsync", "ApplicationIdsAsync", "DeleteApplicationsAsync", "ConsentsAsync",
            "DeleteAuthorizationsAsync", "DeleteApplicationAuthorizationsAsync", "AuthorizationAsync", "AuthorizationsAsync",
            "DeleteSubjectAuthorizationsAsync", "DeleteApplicationTokensAsync",
            "TokenAsync", "TokenByReferenceIdAsync", "TokensAsync", "KeysAsync", "ScopeNamesAsync", "ScopesAsync",
            "LastApplicationAuthorizationWriteAsync", "LastApplicationTokenWriteAsync", "ApplicationsByIdAsync", "DeleteTenantAuthorizationsAsync",
            "UnusedTokenIdsAsync", "DeleteUnusedTokenBatchAsync", "UnusedAuthorizationIdsAsync", "DeleteUnusedAuthorizationBatchAsync",
            "UnusedConsentIdsAsync", "DeleteUnusedConsentBatchAsync",
            "JavaClientsAsync", "JavaClientRedirectUrisAsync", "JavaClientAllowedOriginsAsync", "JavaClientScopesAsync",
            "JavaClientAuthenticationMethodsAsync", "JavaConsentsAsync", "JavaConsentScopesAsync", "JavaPortalStartsAsync",
            "ActiveUserTenantAsync", "IsRemovedUserOfTenantAsync", "ActivePortalOwnerAsync", "DecidedJavaClientSecretsAsync");
    }

    /// <summary>
    /// Runs every compiled query the way the warmup does. A query that cannot be translated fails with an
    /// InvalidOperationException before any connection is opened; one that translates gets as far as the
    /// connection, where <see cref="NoConnection"/> ends it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Queries))]
    public async Task CompiledQuery_Translates(string methodName)
    {
        // A compiled query stays bound to the model of the first context that runs it, and with a database
        // the API tests run these queries on the service's own model in the same process.
        Assert.SkipUnless(string.IsNullOrEmpty(IdentityDatabase.ConnectionString), "IDENTITY_TESTS_MYSQL is set");

        await using var context = Create(_queryProvider, new NoConnection());

        var method = QueryMethods().Single(m => m.Name == methodName);
        var arguments = method.GetParameters()
            .Select(p => p.ParameterType == typeof(string) ? "x"
                : p.ParameterType == typeof(string[]) ? new[] { "x" }
                : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null)
            .ToArray();

        var act = async () =>
        {
            var result = method.Invoke(context, arguments)!;

            if (result is Task task)
            {
                await task;
            }
            else
            {
                var enumerator = ((IAsyncEnumerable<object>)result).GetAsyncEnumerator(TestContext.Current.CancellationToken);
                await enumerator.MoveNextAsync();
            }
        };

        var exception = (await act.Should().ThrowAsync<Exception>()).Which;

        Chain(exception).Should().Contain(e => e is ConnectionReachedException, exception.ToString());
    }

    private static IEnumerable<MethodInfo> QueryMethods()
    {
        return typeof(IdentityDbContext)
            .GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public)
            .Where(m => !m.IsSpecialName && m.IsDefined(typeof(PreCompileQuery), false));
    }

    private static IEnumerable<Exception> Chain(Exception? exception)
    {
        for (; exception != null; exception = exception.InnerException)
        {
            yield return exception;
        }
    }

    private static IdentityDbContext Create(Provider provider, params IInterceptor[] interceptors)
    {
        var builder = new DbContextOptionsBuilder<IdentityDbContext>().AddInterceptors(interceptors);

        if (provider == Provider.MySql)
        {
            builder.UseMySql("Server=127.0.0.1;Port=1;Database=none;Connection Timeout=2", new MySqlServerVersion(new Version(8, 0, 36)));
        }
        else
        {
            builder.UseNpgsql("Host=127.0.0.1;Port=1;Database=none;Timeout=2");
        }

        return new IdentityDbContext(builder.Options);
    }

    /// <summary>Ends a query where it would open its connection: a refused one takes Windows two seconds.</summary>
    private sealed class NoConnection : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
        {
            throw new ConnectionReachedException();
        }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            throw new ConnectionReachedException();
        }
    }

    private sealed class ConnectionReachedException : Exception;

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex LowerCaseName();
}
