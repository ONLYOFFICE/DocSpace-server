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
/// The host built on the built-in container with Autofac left for the JSON modules gives the components of those
/// modules, and the services around them, the way the host built on Autofac alone does. The cases that take a
/// <c>builtIn</c> flag run against both, with the real containers and a module in the shape of
/// <c>autofac.consumers.json</c>.
/// </summary>
public class BuiltInServiceProviderFactoryTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("false", false)]
    [InlineData("off", false)]
    [InlineData("true", true)]
    [InlineData("on", true)]
    [InlineData("perhaps", true)]
    public void Create_ReadsTheFlag(string? value, bool builtIn)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [BuiltInServiceProviderFactory.ConfigurationKey] = value })
            .Build();

        var factory = BuiltInServiceProviderFactory.Create(configuration, NullLogger.Instance);

        if (builtIn)
        {
            factory.Should().BeOfType<BuiltInServiceProviderFactory>();
        }
        else
        {
            factory.Should().BeOfType<AutofacServiceProviderFactory>();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ModuleComponent_GetsTheScopedServiceOfItsScope(bool builtIn)
    {
        await using var host = Build(builtIn);
        await using var first = host.Services.CreateAsyncScope();
        await using var second = host.Services.CreateAsyncScope();

        var probe = first.ServiceProvider.GetRequiredService<AlphaProbe>();

        probe.Name.Should().Be("alpha");
        probe.Order.Should().Be(7);
        probe.Props.Should().Equal(new Dictionary<string, string> { ["key"] = "value" });
        probe.Scoped.Should().BeSameAs(first.ServiceProvider.GetRequiredService<ScopedService>());
        probe.Single.Should().BeSameAs(host.Services.GetRequiredService<SingleService>());
        second.ServiceProvider.GetRequiredService<AlphaProbe>().Scoped.Should().BeSameAs(second.ServiceProvider.GetRequiredService<ScopedService>());
        second.ServiceProvider.GetRequiredService<ScopedService>().Should().NotBeSameAs(probe.Scoped);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ModuleComponent_IsOneInstancePerScope(bool builtIn)
    {
        await using var host = Build(builtIn);
        await using var first = host.Services.CreateAsyncScope();
        await using var second = host.Services.CreateAsyncScope();

        var probe = first.ServiceProvider.GetRequiredService<AlphaProbe>();

        first.ServiceProvider.GetRequiredService<AlphaProbe>().Should().BeSameAs(probe);
        first.ServiceProvider.GetServices<IProbe>().Should().Contain(probe);
        first.ServiceProvider.GetRequiredService<ILifetimeScope>().ResolveKeyed<IProbe>("alpha").Should().BeSameAs(probe);
        second.ServiceProvider.GetRequiredService<AlphaProbe>().Should().NotBeSameAs(probe);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ModuleServices_AreListedOncePerComponent(bool builtIn)
    {
        await using var host = Build(builtIn);
        await using var scope = host.Services.CreateAsyncScope();

        var lifetimeScope = scope.ServiceProvider.GetRequiredService<ILifetimeScope>();

        scope.ServiceProvider.GetServices<IProbe>().Select(r => r.GetType()).Should().Equal(typeof(AlphaProbe), typeof(BetaProbe));
        lifetimeScope.Resolve<IEnumerable<IProbe>>().Select(r => r.GetType()).Should().Equal(typeof(AlphaProbe), typeof(BetaProbe));
        scope.ServiceProvider.GetRequiredService<IProbe>().Should().BeOfType<BetaProbe>();
        lifetimeScope.Resolve<IProbe>().Should().BeOfType<BetaProbe>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LifetimeScope_KnowsTheServicesOfBothContainers(bool builtIn)
    {
        await using var host = Build(builtIn);
        await using var scope = host.Services.CreateAsyncScope();

        var lifetimeScope = scope.ServiceProvider.GetRequiredService<ILifetimeScope>();

        lifetimeScope.IsRegistered<AlphaProbe>().Should().BeTrue();
        lifetimeScope.IsRegistered<ScopedService>().Should().BeTrue();
        lifetimeScope.IsRegistered<UnknownProbe>().Should().BeFalse();
        lifetimeScope.TryResolveKeyed("gamma", typeof(IProbe), out _).Should().BeFalse();
        lifetimeScope.Resolve<ScopedService>().Should().BeSameAs(scope.ServiceProvider.GetRequiredService<ScopedService>());
        scope.ServiceProvider.GetService<UnknownProbe>().Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScopeDisposal_DisposesModuleComponentsAndScopedServices(bool builtIn)
    {
        await using var host = Build(builtIn);
        AlphaProbe probe;
        ScopedService scoped;

        await using (var scope = host.Services.CreateAsyncScope())
        {
            probe = scope.ServiceProvider.GetRequiredService<AlphaProbe>();
            scoped = scope.ServiceProvider.GetRequiredService<ScopedService>();

            probe.Disposed.Should().BeFalse();
        }

        probe.Disposed.Should().BeTrue();
        scoped.Disposals.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConsumerFactory_TakesTheLifetimeScopeOfItsScope(bool builtIn)
    {
        await using var host = Build(builtIn, services => services.AddScoped<ConsumerFactory>());
        await using var scope = host.Services.CreateAsyncScope();

        var factory = scope.ServiceProvider.GetRequiredService<ConsumerFactory>();

        factory.Builder.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<ILifetimeScope>());
        factory.Builder.ResolveKeyed<IProbe>("alpha").Scoped.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<ScopedService>());
    }

    [Fact]
    public async Task ScopeBegunFromALifetimeScope_KeepsTheProviderOfItsParent()
    {
        await using var host = Build(true);
        await using var scope = host.Services.CreateAsyncScope();

        await using var nested = scope.ServiceProvider.GetRequiredService<ILifetimeScope>().BeginLifetimeScope();

        nested.Resolve<AlphaProbe>().Scoped.Should().BeSameAs(scope.ServiceProvider.GetRequiredService<ScopedService>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RootProvider_GivesModuleComponentsToSingletons(bool builtIn)
    {
        await using var host = Build(builtIn, services => services.AddSingleton<SingleHolder>());

        var holder = host.Services.GetRequiredService<SingleHolder>();

        holder.Probe.Name.Should().Be("alpha");
        holder.Probe.Single.Should().BeSameAs(host.Services.GetRequiredService<SingleService>());
    }

    private static TestHost Build(bool builtIn, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<ScopedService>();
        services.AddSingleton<SingleService>();
        configure?.Invoke(services);

        IServiceProviderFactory<ContainerBuilder> factory = builtIn ? new BuiltInServiceProviderFactory() : new AutofacServiceProviderFactory();

        var builder = factory.CreateBuilder(services);
        builder.RegisterModule(new ConfigurationModule(new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(Module()))).Build()));

        return new TestHost(factory.CreateServiceProvider(builder));
    }

    private sealed class TestHost(IServiceProvider services) : IAsyncDisposable
    {
        public IServiceProvider Services { get; } = services;

        public ValueTask DisposeAsync()
        {
            return ((IAsyncDisposable)Services).DisposeAsync();
        }
    }

    private static string Module()
    {
        return $$"""
                 {
                   "components": [
                     {{Component(typeof(AlphaProbe), "alpha", 7)}},
                     {{Component(typeof(BetaProbe), "beta", 8)}}
                   ]
                 }
                 """;
    }

    private static string Component(Type type, string key, int order)
    {
        return $$"""
                 {
                   "type": "{{type.AssemblyQualifiedName}}",
                   "services": [
                     { "type": "{{typeof(IProbe).AssemblyQualifiedName}}" },
                     { "type": "{{type.AssemblyQualifiedName}}" },
                     { "key": "{{key}}", "type": "{{typeof(IProbe).AssemblyQualifiedName}}" }
                   ],
                   "instanceScope": "perlifetimescope",
                   "parameters": { "name": "{{key}}", "order": "{{order}}", "props": { "key": "value" } }
                 }
                 """;
    }

    public interface IProbe
    {
        ScopedService Scoped { get; }
    }

    public class AlphaProbe(ScopedService scoped, SingleService single, string name, int order, Dictionary<string, string> props) : IProbe, IDisposable
    {
        public ScopedService Scoped { get; } = scoped;
        public SingleService Single { get; } = single;
        public string Name { get; } = name;
        public int Order { get; } = order;
        public Dictionary<string, string> Props { get; } = props;
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    public sealed class BetaProbe(ScopedService scoped, SingleService single, string name, int order, Dictionary<string, string> props) : AlphaProbe(scoped, single, name, order, props);

    public sealed class UnknownProbe;

    public sealed class SingleService;

    public sealed class SingleHolder(AlphaProbe probe)
    {
        public AlphaProbe Probe { get; } = probe;
    }

    public sealed class ScopedService : IDisposable
    {
        public int Disposals { get; private set; }

        public void Dispose()
        {
            Disposals++;
        }
    }
}
