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

namespace ASC.Api.Core.Extensions;

/// <summary>
/// Builds the host's container from the service collection with the built-in container of .NET, and keeps Autofac
/// for the components of the JSON modules alone (<c>autofac.json</c> and, where the host asks for it,
/// <c>autofac.consumers.json</c>, the two files <c>AutofacExtension</c> loads): they need keyed services and
/// constructor parameters from the configuration.
/// A module component takes its own dependencies from the built-in container of the scope it is resolved in.
/// </summary>
public sealed class BuiltInServiceProviderFactory : IServiceProviderFactory<ContainerBuilder>
{
    /// <summary>A flag, on when the key is missing: <c>false</c> builds the whole host on Autofac, as before the built-in container.</summary>
    public const string ConfigurationKey = "core:di:builtIn";

    private IServiceCollection _services;

    /// <summary>The factory the configuration asks for; the built-in container unless the flag is off.</summary>
    public static IServiceProviderFactory<ContainerBuilder> Create(IConfiguration configuration, ILogger logger)
    {
        if (configuration.ReadBool(ConfigurationKey, true, logger))
        {
            return new BuiltInServiceProviderFactory();
        }

        logger.InfoAutofacContainer(ConfigurationKey);

        return new AutofacServiceProviderFactory();
    }

    public ContainerBuilder CreateBuilder(IServiceCollection services)
    {
        _services = services;

        return new ContainerBuilder();
    }

    public IServiceProvider CreateServiceProvider(ContainerBuilder containerBuilder)
    {
        var bridge = new ModuleContainerBridge();

        containerBuilder.RegisterSource(new ServiceProviderRegistrationSource(bridge));

        var container = containerBuilder.Build();
        bridge.Container = container;

        _services.AddSingleton(_ => bridge);
        _services.AddScoped(bridge.BeginScope);

        var moduleServices = container.ComponentRegistry.Registrations
            .SelectMany(registration => registration.Services.OfType<TypedService>(), (registration, service) => (registration, service))
            .Where(r => !ModuleContainerBridge.IsOwnType(r.service.ServiceType))
            .ToList();

        // all of them before the registry is asked about one: the question goes through the registration source below
        bridge.ModuleServices.UnionWith(moduleServices.Select(r => r.service.ServiceType));

        foreach (var (registration, service) in moduleServices)
        {
            // the registration of the service, not of the component alone: it is what shares the instance within a scope
            var serviceRegistration = container.ComponentRegistry.ServiceRegistrationsFor(service).First(r => r.Registration == registration);
            var request = new ResolveRequest(service, serviceRegistration, []);

            // transient on this side: Autofac decides how the instance is shared. Both containers track a disposable
            // they hand out, so one would be disposed by each of them; no component of the modules is disposable today
            _services.Add(new ServiceDescriptor(service.ServiceType, sp => sp.GetRequiredService<ILifetimeScope>().ResolveComponent(request), ServiceLifetime.Transient));
        }

        var provider = _services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = false, ValidateOnBuild = false });
        bridge.Root = provider;

        // resolved first, so that the provider owns the bridge and disposes the Autofac container last
        _ = provider.GetRequiredService<ModuleContainerBridge>();

        return provider;
    }
}

/// <summary>What ties the Autofac container of the JSON modules to the built-in container of the host.</summary>
internal sealed class ModuleContainerBridge : IDisposable
{
    private static readonly Assembly _autofacAssembly = typeof(ContainerBuilder).Assembly;
    private IServiceProviderIsService _isService;

    public IContainer Container { get; set; }
    public IServiceProvider Root { get; set; }

    /// <summary>The service types the modules register: Autofac resolves them itself.</summary>
    public HashSet<Type> ModuleServices { get; } = [];

    public static bool IsOwnType(Type type)
    {
        return type.Assembly == _autofacAssembly;
    }

    /// <summary>The Autofac scope of a scope of the built-in container; its tag carries that scope's provider.</summary>
    public ILifetimeScope BeginScope(IServiceProvider serviceProvider)
    {
        return Container.BeginLifetimeScope(new ScopeServices(serviceProvider));
    }

    /// <summary>The built-in provider of the scope a component is resolved in; a scope begun from another one takes its parent's.</summary>
    public IServiceProvider GetProvider(IComponentContext context)
    {
        for (var scope = context.Resolve<ILifetimeScope>() as ISharingLifetimeScope; scope != null; scope = scope.ParentLifetimeScope)
        {
            if (scope.Tag is ScopeServices services)
            {
                return services.Provider;
            }
        }

        return Root;
    }

    public bool IsService(Type type)
    {
        _isService ??= Root.GetRequiredService<IServiceProviderIsService>();

        return _isService.IsService(type);
    }

    public void Dispose()
    {
        Container.Dispose();
    }
}

/// <summary>The tag of an Autofac scope: the built-in provider of the scope it belongs to.</summary>
internal sealed record ScopeServices(IServiceProvider Provider);

/// <summary>Gives Autofac the services it has no registration of from the built-in container of the scope.</summary>
internal sealed class ServiceProviderRegistrationSource(ModuleContainerBridge bridge) : IRegistrationSource
{
    public bool IsAdapterForIndividualComponents => false;

    public IEnumerable<IComponentRegistration> RegistrationsFor(Service service, Func<Service, IEnumerable<ServiceRegistration>> registrationAccessor)
    {
        if (service is not TypedService typedService)
        {
            return [];
        }

        var type = typedService.ServiceType;

        // a module service is left to Autofac: a registration from here would add the same component to its lists once more
        if (ModuleContainerBridge.IsOwnType(type) || IsRelationship(type) || bridge.ModuleServices.Contains(type) || !bridge.IsService(type))
        {
            return [];
        }

        var registration = RegistrationBuilder
            .ForDelegate(type, (context, _) => bridge.GetProvider(context).GetRequiredService(type))
            .ExternallyOwned()
            .CreateRegistration();

        return [registration];
    }

    private static bool IsRelationship(Type type)
    {
        if (type.IsArray)
        {
            return true;
        }

        if (!type.IsGenericType)
        {
            return false;
        }

        var definition = type.GetGenericTypeDefinition();

        return definition == typeof(IEnumerable<>) || definition == typeof(IList<>) || definition == typeof(ICollection<>) ||
               definition == typeof(IReadOnlyCollection<>) || definition == typeof(IReadOnlyList<>) ||
               definition == typeof(Lazy<>) || definition == typeof(Func<>);
    }
}
