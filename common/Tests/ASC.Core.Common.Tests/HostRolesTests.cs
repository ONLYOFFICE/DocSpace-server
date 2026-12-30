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
/// The tests that set up a whole host: it changes settings of the process, such as the limits of ImageMagick, so no other
/// test runs meanwhile.
/// </summary>
[CollectionDefinition(nameof(HostSetupCollection), DisableParallelization = true)]
public class HostSetupCollection;

/// <summary>What ASC.Monolith runs for each role of <c>core:hosting:roles</c>.</summary>
[Collection(nameof(HostSetupCollection))]
public class HostRolesTests
{
    private static readonly string[] _roles =
        [HostRoles.Api, HostRoles.Files, HostRoles.Socket, HostRoles.Identity, HostRoles.Worker, HostRoles.FilesWorker, HostRoles.BackupWorker];

    public static TheoryData<string> Roles => [.. _roles];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , ")]
    public void Read_NoRole_RunsEveryModule(string? value)
    {
        var roles = HostRoles.Read(Configuration((HostRoles.ConfigurationKey, value)));

        roles.IsWhole.Should().BeTrue();
        roles.Name.Should().Be("Monolith");
        roles.Modules.Should().Equal(HostModule.All);
    }

    [Fact]
    public void Read_SeveralRoles_AreTakenFromAStringAndFromAList()
    {
        var fromString = HostRoles.Read(Configuration((HostRoles.ConfigurationKey, "Worker, api")));
        var fromList = HostRoles.Read(Configuration(($"{HostRoles.ConfigurationKey}:0", "worker"), ($"{HostRoles.ConfigurationKey}:1", "api")));

        fromString.Modules.Select(module => module.Role).Distinct().Should().BeEquivalentTo(HostRoles.Api, HostRoles.Worker);
        fromList.Modules.Should().Equal(fromString.Modules);
        fromString.Name.Should().Be("Monolith.api.worker");
    }

    [Theory]
    [InlineData("workers")]
    [InlineData("worker,apisystem")]
    public void Read_UnknownRole_Throws(string value)
    {
        var read = () => HostRoles.Read(Configuration((HostRoles.ConfigurationKey, value)));

        read.Should().Throw<InvalidOperationException>().WithMessage($"*{HostRoles.ConfigurationKey}*Known roles*{HostRoles.Worker}*");
    }

    [Fact]
    public void Modules_EveryOneHasARole_ExceptApiSystem()
    {
        var inRoles = _roles.SelectMany(role => HostRoles.Read(Role(role)).Modules).ToList();

        inRoles.Should().OnlyHaveUniqueItems();
        HostModule.All.Except(inRoles).Select(module => module.Startup.Assembly.GetName().Name).Should().Equal("ASC.ApiSystem");
    }

    [Theory]
    [InlineData(HostRoles.Api, null)]
    [InlineData(HostRoles.Worker, null)]
    [InlineData("api,files", 100L * 1024 * 1024)]
    [InlineData("", 1024L * 1024 * 1024)]
    public void MaxRequestBodySize_OnlyTheWholeHostTakesTheBackupLimitOnEveryPath(string roles, long? expected)
    {
        HostRoles.Read(Role(roles)).MaxRequestBodySize.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Roles))]
    [InlineData("")]
    public async Task QuotaCheckers_AreRegisteredOnce(string role)
    {
        var builder = await ConfigureAsync(role);

        builder.Services.Where(d => d.ServiceType == typeof(ITenantQuotaFeatureChecker)).Select(d => d.ImplementationType)
            .Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(HostRoles.Worker, "asc_event_bus_worker_queue")]
    [InlineData(HostRoles.FilesWorker, "asc_event_bus_files_worker_queue")]
    public void Startup_Role_HasAQueueAndAClientNameOfItsOwn(string role, string queue)
    {
        var configuration = Configuration((HostRoles.ConfigurationKey, role), ("RabbitMQ:HostName", "rabbit"));

        _ = new MonolithStartup(configuration, HostRoles.Read(configuration));

        configuration["core:eventBus:subscriptionClientName"].Should().Be(queue);
        configuration["RabbitMQ:ClientProvidedName"].Should().Be($"Monolith.{role}");
    }

    [Fact]
    public void Startup_ConfiguredQueue_IsKept_AndTheWholeHostSetsNone()
    {
        var configured = Configuration((HostRoles.ConfigurationKey, "worker"), ("core:eventBus:subscriptionClientName", "queue"));
        var whole = Configuration();

        _ = new MonolithStartup(configured, HostRoles.Read(configured));
        _ = new MonolithStartup(whole, HostRoles.Read(whole));

        configured["core:eventBus:subscriptionClientName"].Should().Be("queue");
        whole["core:eventBus:subscriptionClientName"].Should().BeNull();
    }

    [Theory]
    [InlineData(HostRoles.Api, "ASC.AI", "ASC.Data.Backup", "ASC.People", "ASC.Web.Api")]
    [InlineData(HostRoles.Files, "ASC.Files")]
    [InlineData(HostRoles.Identity, "ASC.Identity")]
    [InlineData(HostRoles.Socket)]
    [InlineData(HostRoles.Worker)]
    [InlineData(HostRoles.FilesWorker)]
    [InlineData(HostRoles.BackupWorker)]
    [InlineData("", "ASC.AI", "ASC.ApiSystem", "ASC.Data.Backup", "ASC.Files", "ASC.Identity", "ASC.People", "ASC.Web.Api")]
    public async Task Controllers_AreThoseOfTheRole(string role, params string[] assemblies)
    {
        var builder = await ConfigureAsync(role);

        var manager = (ApplicationPartManager)builder.Services.Last(d => d.ServiceType == typeof(ApplicationPartManager)).ImplementationInstance!;
        var feature = new ControllerFeature();
        manager.PopulateFeature(feature);

        // TenantQuotaController of ASC.Data.Storage is a service without actions: MVC takes it for a controller by its name
        feature.Controllers.Select(controller => controller.Assembly.GetName().Name).Distinct().Order()
            .Where(name => name != "ASC.Data.Storage").Should().Equal(assemblies);
    }

    [Fact]
    public async Task HostedServices_OfTheRoles_AreThoseOfTheWholeHost()
    {
        var whole = HostedServices(await ConfigureAsync(""));
        var inRoles = new HashSet<Type>();

        foreach (var role in _roles)
        {
            inRoles.UnionWith(HostedServices(await ConfigureAsync(role)));
        }

        inRoles.Should().BeEquivalentTo(whole);
    }

    [Fact]
    public async Task HostedServices_OfTheWorker_AreItsOwn()
    {
        // What every host runs, whatever its role
        var common = HostedServices(await ConfigureAsync(HostRoles.Files))
            .Intersect(HostedServices(await ConfigureAsync(HostRoles.Identity)));

        var worker = HostedServices(await ConfigureAsync(HostRoles.Worker))
            .Except(common).Select(Name).Where(name => !name.StartsWith("RegisterInstanceWorkerService"));

        worker.Should().BeEquivalentTo(
            "NotifySenderService", "NotifyCleanerService",
            "ServiceLauncher", "NotifySchedulerService",
            "TelegramListenerService",
            "ClearEventsService",
            "WorkerService", "MessageSenderService",
            "DistributedTaskQueueService<RemovePortalOperation>", "DistributedTaskQueueService<MigrationOperation>",
            "MigrationFolderCleanerService", "TopUpWalletService", "RenewSubscriptionService");
    }

    [Fact]
    public async Task Events_EachHasOneRole_AndNoneIsLost()
    {
        var whole = await SubscriptionsAsync("");
        var inRoles = new List<(Type Event, Type Handler)>();

        foreach (var role in _roles)
        {
            inRoles.AddRange(await SubscriptionsAsync(role));
        }

        inRoles.Should().OnlyHaveUniqueItems().And.BeEquivalentTo(whole);
        inRoles.GroupBy(s => s.Event).Where(g => g.Count() > 1).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public async Task Role_ResolvesItsBackgroundServicesAndEventHandlers(string role)
    {
        var builder = await ConfigureAsync(role);
        // Without the modules of autofac.json, which belongs to the installation
        builder.Host.UseServiceProviderFactory(new AutofacServiceProviderFactory());

        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();

        var resolve = () => app.Services.GetServices<IHostedService>().ToList();
        resolve.Should().NotThrow();

        foreach (var (_, handler) in await SubscriptionsAsync(role))
        {
            var resolveHandler = () => scope.ServiceProvider.GetRequiredService(handler);
            resolveHandler.Should().NotThrow(handler.Name);
        }
    }

    private static async Task<WebApplicationBuilder> ConfigureAsync(string role)
    {
        // The name decides which controllers MVC finds by itself: those of the assemblies the Monolith references
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = "ASC.Monolith" });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(
        [
            new(HostRoles.ConfigurationKey, role),
            // Nothing here connects to it: port 1. A MySQL one would be asked for its version as soon as a context is created
            new("ConnectionStrings:default:name", "default"),
            new("ConnectionStrings:default:connectionString", "Host=localhost;Port=1;Database=none;Username=none;Password=none"),
            new("ConnectionStrings:default:providerName", "Npgsql"),
            // The sections the services of the roles cannot be created without
            new("ai:vectorization:chunkSize", "512"),
            new("notify:process:maxThreads", "1"),
            new("notify:senders:0:name", "none"),
            new("webhooks:retryIntervals:0", "00:01:00"),
            new("backup:Service:WorkerCount", "1"),
            new("backup:Scheduler:Period", "00:15:00"),
            new("backup:Cleaner:Period", "00:15:00")
        ]);

        var startup = new MonolithStartup(builder.Configuration, HostRoles.Read(builder.Configuration));
        await startup.ConfigureServices(builder);

        return builder;
    }

    private static HashSet<Type> HostedServices(WebApplicationBuilder builder)
    {
        return builder.Services.Where(d => d.ServiceType == typeof(IHostedService))
            .Select(d => d.ImplementationType ?? d.ImplementationFactory!.Method.ReturnType)
            .ToHashSet();
    }

    private static string Name(Type type)
    {
        return type.IsGenericType ? $"{type.Name.Split('`')[0]}<{string.Join(",", type.GetGenericArguments().Select(Name))}>" : type.Name;
    }

    private static async Task<List<(Type Event, Type Handler)>> SubscriptionsAsync(string role)
    {
        var eventBus = new RecordingEventBus();
        await using var provider = new ServiceCollection().AddSingleton<IEventBus>(eventBus).BuildServiceProvider();

        await MonolithStartup.SubscribeEventHandlers(provider, HostRoles.Read(Role(role)));

        return eventBus.Subscriptions;
    }

    private static IConfiguration Role(string role) => Configuration((HostRoles.ConfigurationKey, role));

    private static IConfiguration Configuration(params (string Key, string? Value)[] values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value)).Build();
    }

    private sealed class RecordingEventBus : IEventBus
    {
        public List<(Type Event, Type Handler)> Subscriptions { get; } = [];

        public Task PublishAsync(IntegrationEvent @event) => Task.CompletedTask;

        public Task SubscribeAsync<T, TH>() where T : IntegrationEvent where TH : IIntegrationEventHandler<T>
        {
            Subscriptions.Add((typeof(T), typeof(TH)));

            return Task.CompletedTask;
        }

        public void Unsubscribe<T, TH>() where TH : IIntegrationEventHandler<T> where T : IntegrationEvent
        {
        }
    }
}
