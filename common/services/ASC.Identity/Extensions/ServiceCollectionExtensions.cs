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

namespace ASC.Identity.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Read once, when the settings are first asked for: the values and their warnings do not change under a running host.
        services.AddSingleton(provider => IdentitySettings.Read(configuration, provider.GetRequiredService<ILogger<IdentitySettings>>()));

        services.AddIdentityStores(IdentitySettings.Read(configuration, NullLogger.Instance).ClientStore)
            .AddServer(options => ConfigureServer(options, IdentitySettings.Read(configuration, NullLogger.Instance)));

        services.AddSingleton<ServerKeys>();
        services.AddSingleton<IConfigureOptions<OpenIddictServerOptions>, ServerKeysSetup>();
        services.AddHostedService<ServerKeysLoader>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<GrantPruner>();
        services.AddSingleton<RemovedClientCleaner>();
        services.AddHostedService<GrantPruningService>();

        // The factory only: the named client the forwarding takes comes from AddStandardHttpClients of the host.
        services.AddHttpClient();
        services.AddHttpForwarder();
        services.AddTransient<IStartupFilter, RegionForwardingStartupFilter>();

        services.AddSignatureAuthentication();
        services.AddClientTable(IdentitySettings.Read(configuration, NullLogger.Instance));

        services.TryAddSingleton<InstanceCrypto>();
        services.AddSingleton<ClientSecrets>();
        services.TryAddSingleton<ClientAuditQueue>();
        services.AddHostedService(provider => provider.GetRequiredService<ClientAuditQueue>());
        services.TryAddScoped<IClientAudit, ClientAudit>();
        services.AddScoped<ClientDtoHelper>();
        services.AddScoped<ClientService>();
        services.AddScoped<ConsentService>();
        services.AddScoped<ScopeService>();
        services.AddSingleton<ConsentState>();
        services.AddScoped<AuthorizeService>();

        services.TryAddEnumerable(ServiceDescriptor.Transient<IActionDescriptorProvider, PortalFilterRemover>());
        services.Configure<SwaggerGenOptions>(options => options.DocumentFilter<IdentityDocumentFilter>());
        services.AddScoped<IJavaDataSource, MySqlJavaDataSource>();
        services.AddScoped<JavaDataMigrator>();
        services.AddHostedService<JavaDataMigrationService>();

        return services;
    }

    /// <summary>The DynamoDB client of the client table, registered only when something uses it.</summary>
    private static void AddClientTable(this IServiceCollection services, IdentitySettings settings)
    {
        if (settings.ClientStore != ClientStoreKind.DynamoDb && !settings.DynamoDb.CreateTable)
        {
            return;
        }

        services.TryAddSingleton(provider => provider.GetRequiredService<IdentitySettings>().DynamoDb.CreateClient());

        if (settings.DynamoDb.CreateTable)
        {
            services.AddHostedService<DynamoClientTableSetup>();
        }
    }

    private static ValueTask RequireClient(ValidateTokenRequestContext context)
    {
        if (string.IsNullOrEmpty(context.Transaction.Request?.ClientId))
        {
            context.Reject(Errors.InvalidClient);
        }

        return default;
    }

    // The code always comes back in the query of the redirect, as from the Java service: a response_mode is not read.
    private static ValueTask IgnoreResponseMode(ExtractAuthorizationRequestContext context)
    {
        if (context.Request != null)
        {
            context.Request.ResponseMode = null;
        }

        return default;
    }

    private static ValueTask ProtectAuthorizationResponse(ExtractAuthorizationRequestContext context)
    {
        var response = context.Transaction.GetHttpRequest()?.HttpContext.Response;
        if (response != null)
        {
            AuthorizeFlow.SetSecurityHeaders(response);
        }

        return default;
    }

    private const string AuthorizationServerMetadata = "/.well-known/oauth-authorization-server";

    // As the Java service: a bare OPTIONS of the metadata document answers 200 with no body.
    private static ValueTask AnswerMetadataOptions(ExtractConfigurationRequestContext context)
    {
        var request = context.Transaction.GetHttpRequest();
        if (request != null && HttpMethods.IsOptions(request.Method) && request.Path.Equals(AuthorizationServerMetadata, StringComparison.OrdinalIgnoreCase))
        {
            context.HandleRequest();
        }

        return default;
    }

    internal static void ConfigureServer(OpenIddictServerBuilder options, IdentitySettings settings)
    {
        options.SetAuthorizationEndpointUris("oauth2/authorize")
            .SetTokenEndpointUris("oauth2/token")
            .SetIntrospectionEndpointUris("oauth2/introspect")
            .SetRevocationEndpointUris("oauth2/revoke")
            .SetUserInfoEndpointUris("oauth2/userinfo")
            .SetJsonWebKeySetEndpointUris("oauth2/jwks")
            .SetConfigurationEndpointUris(
                "oauth2/.well-known/openid-configuration",
                ".well-known/openid-configuration",
                ".well-known/oauth-authorization-server");

        // Introspection is asked by the portal API with the token alone; the other endpoints refuse a request without a client.
        options.AcceptAnonymousClients();

        options.AllowAuthorizationCodeFlow()
            .AllowRefreshTokenFlow()
            .AllowCustomFlow(ClientService.PersonalAccessTokenGrant);

        // A code challenge is S256, as in the Java service: OpenIddict takes a plain one too unless told otherwise.
        options.Configure(server => server.CodeChallengeMethods.Remove(CodeChallengeMethods.Plain));

        // A refresh token works once, as in the Java service.
        options.SetRefreshTokenReuseLeeway(TimeSpan.Zero);

        // One issuer for every portal and host: a code issued on a portal's host is exchanged on any other.
        options.SetIssuer(settings.InternalIssuer);

        options.SetAccessTokenLifetime(settings.AccessTokenLifetime)
            .SetAuthorizationCodeLifetime(settings.AuthorizationCodeLifetime)
            .SetRefreshTokenLifetime(settings.RefreshTokenLifetime);

        // The keys come from the database (ServerKeysSetup).
        options.DisableAccessTokenEncryption();

        // The service is reached over HTTP behind the router.
        options.UseAspNetCore()
            .EnableAuthorizationEndpointPassthrough()
            .EnableTokenEndpointPassthrough()
            .EnableUserInfoEndpointPassthrough()
            .DisableTransportSecurityRequirement();

        options.RemoveEventHandler(OpenIddictServerHandlers.ValidateClientType.Descriptor);
        options.RemoveEventHandler(OpenIddictServerHandlers.ValidateClientSecret.Descriptor);
        options.AddEventHandler(ClientAuthenticationHandler.Descriptor);
        options.AddEventHandler(RemovedClientLookupHandler.Descriptor);

        // OpenIddict does not authenticate a token request that names no client.
        options.AddEventHandler<ValidateTokenRequestContext>(builder => builder.UseInlineHandler(RequireClient).SetOrder(int.MinValue + 1000));
        options.AddEventHandler(TokenRegionStripHandler.TokenDescriptor);
        options.AddEventHandler(TokenRegionStripHandler.IntrospectionDescriptor);
        options.AddEventHandler(TokenRegionStripHandler.RevocationDescriptor);
        options.AddEventHandler(TokenRegionPrefixHandler.Descriptor);
        options.AddEventHandler(TokenPortalHandler.Descriptor);
        options.AddEventHandler(AccessTokenHandler.Descriptor);
        options.AddEventHandler(TokenResponseHandler.Descriptor);
        options.AddEventHandler(CodeAuditHandler.Descriptor);
        options.AddEventHandler(DeveloperTokenAuditHandler.Descriptor);
        options.AddEventHandler(AccessTokenIssuerHandler.Descriptor);
        options.AddEventHandler(TokenReplayHandler.Descriptor);
        options.AddEventHandler(IntrospectionHandler.Descriptor);
        options.AddEventHandler(DiscoveryHandler.Descriptor);

        // First of the handlers that extract the request: an answer given after it carries the headers.
        options.AddEventHandler<ExtractAuthorizationRequestContext>(builder => builder.UseInlineHandler(ProtectAuthorizationResponse).SetOrder(int.MinValue + 1000));
        options.AddEventHandler(ConsentSubmissionHandler.Descriptor);
        options.AddEventHandler<ExtractConfigurationRequestContext>(builder => builder.UseInlineHandler(AnswerMetadataOptions)
            .SetOrder(OpenIddictServerAspNetCoreHandlers.ExtractGetRequest<ExtractConfigurationRequestContext>.Descriptor.Order - 1000));
        options.AddEventHandler<ExtractAuthorizationRequestContext>(builder => builder.UseInlineHandler(IgnoreResponseMode)
            .SetOrder(OpenIddictServerAspNetCoreHandlers.ExtractGetOrPostRequest<ExtractAuthorizationRequestContext>.Descriptor.Order + 1));
        options.AddEventHandler(AuthorizeSignatureHandler.Descriptor);
        options.AddEventHandler(AuthorizeResponseHandler.Descriptor);
    }

    /// <summary>The context and the OpenIddict stores, without the server: the characterization tests take them too.</summary>
    /// <param name="services">The services.</param>
    /// <param name="clientStore">Where the clients are kept; authorizations, tokens and scopes are in the database either way.</param>
    public static OpenIddictBuilder AddIdentityStores(this IServiceCollection services, ClientStoreKind clientStore = ClientStoreKind.Database)
    {
        if (clientStore == ClientStoreKind.DynamoDb)
        {
            services.TryAddSingleton(provider => provider.GetRequiredService<IdentitySettings>().DynamoDb.CreateClient());
            services.TryAddSingleton(provider => new DynamoClients(
                provider.GetRequiredService<IAmazonDynamoDB>(),
                provider.GetRequiredService<IdentitySettings>().DynamoDb.TableName,
                provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache(),
                provider.GetRequiredService<ILogger<DynamoClients>>()));
            services.TryAddScoped<IClientDirectory, DynamoClientDirectory>();
        }
        else
        {
            services.TryAddScoped<IClientDirectory, DatabaseClientDirectory>();
        }

        services.AddBaseDbContextPool<IdentityDbContext>();

        // The pool hands contexts out through its factory only; the OpenIddict stores take theirs from the scope.
        // They also need tracking, which DocSpace contexts switch off: a store attaches the application it has just
        // read to a new authorization, and an untracked one is inserted a second time
        // (EfStoreCharacterizationTests). The pool resets the behaviour when the context comes back.
        services.AddScoped(provider =>
        {
            var context = provider.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContext();
            context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;

            return context;
        });

        return services.AddOpenIddict()
            .AddCore(options =>
            {
                options.UseEntityFrameworkCore()
                    .UseDbContext<IdentityDbContext>()
                    .ReplaceDefaultEntities<OAuthApplication, OAuthAuthorization, OAuthScope, OAuthToken, string>();

                // Authorizations and tokens hold their application by id, with no relationship to load.
                if (clientStore == ClientStoreKind.DynamoDb)
                {
                    // The secret is kept as the Java service keeps it, encrypted, not as an OpenIddict hash.
                    options.ReplaceApplicationStore<OAuthApplication, DynamoApplicationStore>()
                        .ReplaceApplicationManager<OAuthApplication, IdentityApplicationManager>();
                }
                else
                {
                    options.ReplaceApplicationStore<OAuthApplication, IdentityApplicationStore>();
                }

                options.ReplaceAuthorizationStore<OAuthAuthorization, IdentityAuthorizationStore>()
                    .ReplaceTokenStore<OAuthToken, IdentityTokenStore>();
            });
    }

    /// <summary>Registers the scheme that authenticates a request by its <c>x-signature</c>; see <see cref="SignatureAuthorizeAttribute"/>.</summary>
    public static IServiceCollection AddSignatureAuthentication(this IServiceCollection services)
    {
        services.TryAddSingleton<MachinePseudoKeys>();
        services.TryAddSingleton<SignatureReader>();

        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, SignatureAuthenticationHandler>(SignatureDefaults.AuthenticationScheme, _ => { });

        return services;
    }
}
