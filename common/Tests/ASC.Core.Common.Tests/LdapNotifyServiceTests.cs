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
/// <see cref="LdapNotifyService.ApplySchedules"/> makes the schedules of this process equal to the stored ones, which
/// another replica may have changed, and <see cref="LdapNotifyService.ReconcileAsync"/> reads those. The scheduler reads the
/// methods registered in the engine, so they are checked there.
/// </summary>
public sealed class LdapNotifyServiceTests : IDisposable
{
    private const string Hourly = "0 0 * ? * *";
    private const string Daily = "0 0 3 ? * *";

    private readonly NotifyEngine _engine = new(new Context(), NullLoggerFactory.Instance);
    private readonly RecordingLogger<LdapNotifyService> _logger = new();
    private readonly WorkContext _workContext;
    private readonly LdapNotifyService _service;

    public LdapNotifyServiceTests()
    {
        _workContext = new WorkContext(null!, null!, _engine, null!, null!, null!, null!, null!, null!, null!, null!);
        _service = new LdapNotifyService(null!, _workContext, null!, null!, _logger);
    }

    public void Dispose()
    {
        _service.Dispose();
    }

    [Fact]
    public void ApplySchedules_StoredByAnotherReplica_AreRegistered()
    {
        _service.ApplySchedules([Schedule(1, Hourly), Schedule(2, Daily)]);

        _engine.SendMethods.Should().HaveCount(2);
    }

    [Fact]
    public void ApplySchedules_Unchanged_KeepsTheRegisteredMethod()
    {
        _service.ApplySchedules([Schedule(1, Hourly)]);
        var registered = _engine.SendMethods.Single();

        _service.ApplySchedules([Schedule(1, Hourly)]);

        _engine.SendMethods.Should().ContainSingle().Which.Should().BeSameAs(registered);
    }

    [Fact]
    public void ApplySchedules_Changed_ReplacesTheRegisteredMethod()
    {
        _service.ApplySchedules([Schedule(1, Hourly)]);
        var registered = _engine.SendMethods.Single();

        _service.ApplySchedules([Schedule(1, Daily)]);

        _engine.SendMethods.Should().ContainSingle().Which.Should().NotBeSameAs(registered);
    }

    [Fact]
    public void ApplySchedules_NoLongerStored_DropsOnlyThatTenant()
    {
        _service.ApplySchedules([Schedule(1, Hourly), Schedule(2, Hourly)]);
        var second = _engine.SendMethods[1];

        _service.ApplySchedules([Schedule(2, Hourly)]);

        _engine.SendMethods.Should().ContainSingle().Which.Should().BeSameAs(second);
    }

    [Fact]
    public void ApplySchedules_UnreadableExpression_IsReportedOnceAndLeavesTheOthers()
    {
        LdapSyncSchedule[] schedules = [Schedule(1, "not a cron"), Schedule(2, Hourly)];

        _service.ApplySchedules(schedules);
        _service.ApplySchedules(schedules);

        _engine.SendMethods.Should().ContainSingle();
        _logger.Errors.Should().ContainSingle();
    }

    [Fact]
    public async Task ReconcileAsync_StoredSchedules_AreReadInOneQueryPerKindOfSettings()
    {
        await using var stored = new StoredSettings([1, 2, 3, 4]);
        for (var tenantId = 1; tenantId <= 4; tenantId++)
        {
            await stored.SaveAsync(tenantId, LdapCronSettings.ID, Cron(Hourly));
            await stored.SaveAsync(tenantId, LdapSettings.ID, Enabled(tenantId != 4));
        }
        using var service = Service(stored);

        await service.ReconcileAsync(TestContext.Current.CancellationToken);

        _logger.Errors.Should().BeEmpty();
        _engine.SendMethods.Should().HaveCount(3, "LDAP is off in the fourth portal");
        stored.ContextsCreated.Should().Be(2);
    }

    [Fact]
    public async Task ReconcileAsync_APortalThatIsNotActive_HasNoSchedule()
    {
        await using var stored = new StoredSettings([1]);
        foreach (var tenantId in (int[])[1, 2])
        {
            await stored.SaveAsync(tenantId, LdapCronSettings.ID, Cron(Hourly));
            await stored.SaveAsync(tenantId, LdapSettings.ID, Enabled(true));
        }
        using var service = Service(stored);

        await service.ReconcileAsync(TestContext.Current.CancellationToken);

        _engine.SendMethods.Should().ContainSingle();
    }

    [Fact]
    public async Task ReconcileAsync_UnreadableSettingsOfOnePortal_KeepItsScheduleAndDoNotStopTheOthers()
    {
        await using var stored = new StoredSettings([1, 2, 3]);
        foreach (var tenantId in (int[])[1, 2])
        {
            await stored.SaveAsync(tenantId, LdapCronSettings.ID, Cron(Hourly));
            await stored.SaveAsync(tenantId, LdapSettings.ID, Enabled(true));
        }
        using var service = Service(stored);
        await service.ReconcileAsync(TestContext.Current.CancellationToken);
        var (first, second) = (_engine.SendMethods[0], _engine.SendMethods[1]);

        await stored.SaveAsync(1, LdapCronSettings.ID, "{ not json");
        await stored.SaveAsync(2, LdapSettings.ID, "{ not json");
        await stored.SaveAsync(3, LdapCronSettings.ID, Cron(Daily));
        await stored.SaveAsync(3, LdapSettings.ID, Enabled(true));
        await service.ReconcileAsync(TestContext.Current.CancellationToken);
        await service.ReconcileAsync(TestContext.Current.CancellationToken);

        _engine.SendMethods.Should().HaveCount(3).And.Contain(m => ReferenceEquals(m, first)).And.Contain(m => ReferenceEquals(m, second));
        _logger.Errors.Should().HaveCount(2, "each portal is reported once, not on every pass");
    }

    [Fact]
    public async Task ReconcileAsync_StoreIsDown_KeepsTheSchedulesAndTheNextPassWorks()
    {
        await using var stored = new StoredSettings([1, 2]);
        await stored.SaveAsync(1, LdapCronSettings.ID, Cron(Hourly));
        await stored.SaveAsync(1, LdapSettings.ID, Enabled(true));
        using var service = Service(stored);
        await service.ReconcileAsync(TestContext.Current.CancellationToken);

        stored.IsDown = true;
        await service.ReconcileAsync(TestContext.Current.CancellationToken);

        _engine.SendMethods.Should().ContainSingle();
        _logger.Errors.Should().ContainSingle();

        stored.IsDown = false;
        await stored.SaveAsync(2, LdapCronSettings.ID, Cron(Daily));
        await stored.SaveAsync(2, LdapSettings.ID, Enabled(true));
        await service.ReconcileAsync(TestContext.Current.CancellationToken);

        _engine.SendMethods.Should().HaveCount(2);
    }

    private LdapNotifyService Service(StoredSettings stored)
    {
        return new LdapNotifyService(stored.Scopes, _workContext, null!, null!, _logger);
    }

    private static string Cron(string cron) => $$"""{ "Cron": "{{cron}}" }""";

    private static string Enabled(bool enabled) => $$"""{ "EnableLdapAuthentication": {{(enabled ? "true" : "false")}} }""";

    private static LdapSyncSchedule Schedule(int tenantId, string cron)
    {
        return new LdapSyncSchedule(new Tenant { Id = tenantId }, cron);
    }

    /// <summary>The settings in the database, with the services that read them; the portals in the constructor are the active ones.</summary>
    private sealed class StoredSettings : IDbContextFactory<WebstudioDbContext>, IAsyncDisposable
    {
        private readonly DbContextOptions<WebstudioDbContext> _options =
            new DbContextOptionsBuilder<WebstudioDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

        private readonly ServiceProvider _provider;

        public StoredSettings(int[] activeTenants)
        {
            using (var context = new SettingsContext(_options))
            {
                context.Tenants.AddRange(activeTenants.Select(id => new DbTenant { Id = id, Alias = $"portal{id}", Name = "", Status = TenantStatus.Active }));
                context.SaveChanges();
            }

            var tenants = new TenantManager(ActiveTenants.Create(activeTenants), null!, null!, null!, null!, null!, null!);
            var services = new ServiceCollection().AddLogging().AddSingleton<IDbContextFactory<WebstudioDbContext>>(this).AddSingleton(tenants);
            services.AddFusionCache();
            services.AddScoped(provider => new SettingsManager(provider, NullLogger<SettingsManager>.Instance, null!, tenants, this, provider.GetRequiredService<IFusionCache>()));
            _provider = services.BuildServiceProvider();
        }

        public IServiceScopeFactory Scopes => _provider.GetRequiredService<IServiceScopeFactory>();

        public bool IsDown { get; set; }

        /// <summary>Each query of the settings creates one.</summary>
        public int ContextsCreated { get; private set; }

        public WebstudioDbContext CreateDbContext()
        {
            ContextsCreated++;

            return IsDown ? throw new InvalidOperationException("the database is down") : new SettingsContext(_options);
        }

        public async Task SaveAsync(int tenantId, Guid id, string data)
        {
            await using var context = new SettingsContext(_options);
            var row = await context.WebstudioSettings.FindAsync(tenantId, id, Guid.Empty);
            if (row == null)
            {
                context.WebstudioSettings.Add(row = new DbWebstudioSettings { TenantId = tenantId, Id = id, UserId = Guid.Empty });
            }

            row.Data = data;
            await context.SaveChangesAsync();
        }

        public ValueTask DisposeAsync() => _provider.DisposeAsync();
    }

    /// <summary>The two tables the schedules are read from, without the seed rows, which the in-memory store refuses.</summary>
    private sealed class SettingsContext(DbContextOptions<WebstudioDbContext> options) : WebstudioDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Ignore<DbWebstudioIndex>().Ignore<DbAppSettings>();
            modelBuilder.Entity<DbTenant>(tenant =>
            {
                tenant.HasKey(t => t.Id);
                foreach (var property in typeof(DbTenant).GetProperties().Where(p => p.Name is not (nameof(DbTenant.Id) or nameof(DbTenant.Status))))
                {
                    tenant.Ignore(property.Name);
                }
            });
            modelBuilder.Entity<DbWebstudioSettings>().Ignore(s => s.Tenant).HasKey(s => new { s.TenantId, s.Id, s.UserId });
        }
    }

    /// <summary>Knows the active portals alone, as the store does when it is asked for portals by id.</summary>
    public class ActiveTenants : DispatchProxy
    {
        private int[] _ids = [];

        public static ITenantService Create(int[] ids)
        {
            var service = Create<ITenantService, ActiveTenants>();
            ((ActiveTenants)(object)service)._ids = ids;

            return service;
        }

        protected override object Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod!.Name == nameof(ITenantService.GetTenantsAsync) && args is [List<int> asked]
                ? Task.FromResult(asked.Intersect(_ids).Select(id => new Tenant { Id = id }))
                : throw new NotSupportedException(targetMethod.Name);
        }
    }
}
