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

using System.Text.Json.Nodes;
using System.Xml.XPath;

using Microsoft.AspNetCore.Mvc.ApiExplorer;

using Scalar.AspNetCore;

using Swashbuckle.AspNetCore.Swagger;

namespace ASC.Api.Core.Extensions;

public static class OpenApiExtension
{
    private const string BinaryContentMediaType = "application/octet-stream";

    public static IServiceCollection AddOpenApi(this IServiceCollection services, IConfiguration configuration, string docVersion = "2.0")
    {
        // Drives the documents written at build time, which read SwaggerOptions from DI and never touch the
        // middleware. Not a duplicate of the version set in UseOpenApi: that one only serves the http endpoint.
        services.Configure<SwaggerOptions>(o => o.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1);

        // Registered as one more ApiExplorer provider, not a Swashbuckle filter: the third-party twin of a
        // generic action has to be told apart before Swashbuckle resolves the two identical routes to one.
        services.TryAddEnumerable(ServiceDescriptor.Transient<IApiDescriptionProvider, ThirdPartyVariantApiDescriptionProvider>());

        return services.AddSwaggerGen(c =>
        {
            var entryAssembly = Assembly.GetEntryAssembly();
            if (entryAssembly == null)
            {
                return;
            }
            var assemblyName = entryAssembly.FullName?.Split(',').First();
            c.ResolveConflictingActions(a => a.First());
            c.CustomOperationIds(r =>
            {
                return r.ActionDescriptor.RouteValues.TryGetValue("action", out var actionName)
                    ? char.ToLower(actionName[0]) + actionName.Substring(1)
                    : string.Empty;
            });

            c.CustomSchemaIds(CustomSchemaId);

            // Query models bound with [FromQuery] and no explicit Name surfaced their C# property names
            // (`IsDark`, `ServiceName`, `Userid`). Binding is case-insensitive, so documenting the
            // camelCase spelling every other parameter uses changes nothing on the wire.
            c.DescribeAllParametersInCamelCase();

            var openApiInfo = new OpenApiInfo
            {
                Title = "ONLYOFFICE DocSpace API",
                Version = "4.1.0",
                // One Info object serves every service document (a single AddOpenApi call site in
                // BaseStartup), so the text has to hold for all of them - do not make it service-specific.
                Description = "REST API of ONLYOFFICE DocSpace - a multi-tenant platform for document management, " +
                              "collaboration and file sharing. Requests are authenticated with the portal session " +
                              "cookie, an API key, Basic credentials, or an OAuth 2.0 / OpenID Connect token; see the " +
                              "security schemes of this document.",
                Contact = new OpenApiContact
                {
                    Name = "API Support",
                    Email = "support@onlyoffice.com",
                    Url = new Uri("https://helpdesk.onlyoffice.com/hc/en-us")
                },
                // The whole product is AGPL-3.0-only (see the header of this file). `Url` rather than the
                // 3.1-only `Identifier`: the two are mutually exclusive and the url is what SDK generators
                // and the api reference render.
                License = new OpenApiLicense
                {
                    Name = "AGPL-3.0-only",
                    Url = new Uri("https://www.gnu.org/licenses/agpl-3.0.html")
                }
            };

            openApiInfo.Extensions ??= new Dictionary<string, IOpenApiExtension>();
            openApiInfo.Extensions["x-scalar-sdk-installation"] = new JsonNodeExtension(new JsonArray
            {
                new JsonObject
                {
                    ["lang"] = ScalarTarget.Node.ToStringFast(),
                    ["description"] = "Install our **ONLYOFFICE SDK** for Node.js from npm:",
                    ["source"] = "npm install @onlyoffice/docspace-api-sdk"
                },
                new JsonObject
                {
                    ["lang"] = ScalarTarget.Python.ToStringFast(),
                    ["description"] = "Install our **ONLYOFFICE SDK** for Python app from pip:",
                    ["source"] = "pip install docspace-api-sdk"
                },
                new JsonObject
                {
                    ["lang"] = ScalarTarget.CSharp.ToStringFast(),
                    ["description"] = "Install our **ONLYOFFICE SDK** for .Net from nuget:",
                    ["source"] = "dotnet add package DocSpace.API.SDK"
                }
            });

            c.SwaggerDoc(docVersion, openApiInfo);

            c.AddScalarFilters();
            c.SchemaFilter<SwaggerSchemaCustomFilter>();
            c.DocumentFilter<LowercaseDocumentFilter>();
            c.DocumentFilter<ErrorResponseFilter>();
            c.SchemaFilter<DerivedSchemaFilter>();
            c.DocumentFilter<DiscriminatorTargetsDocumentFilter>();
            c.DocumentFilter<HideRouteDocumentFilter>("/api/2.0/capabilities.json");
            c.DocumentFilter<HideRouteDocumentFilter>("/api/2.0/files/@recent");
            c.DocumentFilter<TagDescriptionsDocumentFilter>();
            c.OperationFilter<SwaggerCustomOperationFilter>();
            c.OperationFilter<SwaggerPathParameterFilter>();
            c.OperationFilter<ContentTypeOperationFilter>();
            c.OperationFilter<AllowAnonymousFilter>();
            c.OperationFilter<ApiDateTimeParameterFilter>();
            c.OperationFilter<FlattenObjectQueryParameterFilter>();
            c.OperationFilter<AcronymQueryParameterNameFilter>();
            c.OperationFilter<RequestBodyNameOperationFilter>();
            c.OperationFilter<RateLimitOperationFilter>();
            c.DocumentFilter<RateLimitDocumentFilter>();
            c.OperationFilter<SwaggerSuccessApiResponseFilter>();
            c.DocumentFilter<SwaggerSuccessApiResponseFilter>();
            // Must stay after every filter that produces content: it rewrites what the filters above have
            // produced into openapi 3.1 form.
            c.DocumentFilter<OpenApi31SchemaDocumentFilter>();
            // Reads the examples the filter above has just moved into `examples`.
            c.DocumentFilter<IntegerOrStringParameterFilter>();
            // Last of all: it only moves the finished third-party operations into the real ones, and has to
            // see them in their final 3.1 form.
            c.DocumentFilter<ThirdPartyVariantDocumentFilter>();
            // In openapi 3.1 `format` no longer affects the encoding - the content type does, so a file part is
            // described by `contentMediaType` alone, without `type`.
            c.MapType<IFormFile>(() => new OpenApiSchema
            {
                Extensions = new Dictionary<string, IOpenApiExtension>
                {
                    ["contentMediaType"] = new JsonNodeExtension(JsonValue.Create(BinaryContentMediaType))
                }
            });
            // Reflecting IFormCollection leaks its dictionary shape into the contract as an array of
            // KeyValuePair<string, StringValues>, which describes ASP.NET internals rather than the wire.
            // A multipart body is a set of parts under caller-chosen field names, so document it as that.
            c.MapType<IFormCollection>(() => new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Description = "The multipart form parts sent with the request. The field names are not fixed.",
                AdditionalProperties = new OpenApiSchema
                {
                    Description = "A single form part carrying the file content.",
                    Extensions = new Dictionary<string, IOpenApiExtension>
                    {
                        ["contentMediaType"] = new JsonNodeExtension(JsonValue.Create(BinaryContentMediaType))
                    }
                }
            });
            c.EnableAnnotations();
            c.SchemaFilter<CustomInheritanceSchemaFilter>();
            c.SchemaFilter<OpenObjectSchemaFilter>();

            var serverTemplate = configuration.GetValue<string>("openApi:server") ?? "";

            var defaultUrl = configuration.GetValue<string>("openApi:url:default") ?? "";
            var urlDescription = configuration.GetValue<string>("openApi:url:description") ?? "";

            // The description names the environment on purpose (`server-environment-described` in
            // SDK/.spectral.yaml): `{baseUrl}` resolves to the customer's own portal, so this is the
            // public production surface, not an internal or staging one, and a reader of the
            // reference should not have to guess which.
            c.AddServer(new OpenApiServer
            {
                Url = serverTemplate,
                Description = "The production DocSpace portal, at the customer's own domain.",
                Variables = new Dictionary<string, OpenApiServerVariable>
                {
                    ["baseUrl"] = new()
                    {
                        Default = defaultUrl,
                        Description = urlDescription
                    }
                }
            });

            // ToDo: add security definitions
            c.AddSecurityDefinition(CookiesManager.AuthCookiesName, new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Cookie,
                Name = CookiesManager.AuthCookiesName,
                Description = "Use Cookie authentication"
            });

            // Basic Authentication
            c.AddSecurityDefinition("Basic", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                In = ParameterLocation.Header,
                Scheme = "basic",
                Description = "Enter your username and password"
            });

            // JWT Authentication
            c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                In = ParameterLocation.Header,
                Scheme = "bearer",
                BearerFormat = "JWT",
                // The RFC8725 sentence is not decoration: OWASP API2:2023 reads the description of
                // every JWT-bearing scheme to check the API states which JWT practices it follows,
                // and a consumer picking an auth method has nowhere else to learn it.
                Description =
                    "Enter 'Bearer {JWT Token}'. Tokens are validated per RFC8725 (JSON Web Token "
                    + "Best Current Practices): signatures are required and checked against a "
                    + "server-side algorithm allow-list (ES256, RS256) rather than the token header, "
                    + "and issuer, audience and expiry are all verified."
            });

            // API Key Authentication
            c.AddSecurityDefinition("ApiKeyBearer", new OpenApiSecurityScheme
            {
                Name = "ApiKeyBearer",
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Description = "Authentication is determined by the 'Authorization' header"
            });

            var authorizationUrl = configuration.GetValue<string>("openApi:oauth2:authorizationUrl");
            var tokenUrl = configuration.GetValue<string>("openApi:oauth2:tokenUrl");
            // OAuth2
            c.AddSecurityDefinition("OAuth2", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.OAuth2,
                In = ParameterLocation.Header,
                Flows = new OpenApiOAuthFlows
                {
                    AuthorizationCode = new OpenApiOAuthFlow
                    {
                        AuthorizationUrl = string.IsNullOrEmpty(authorizationUrl) ? new Uri(string.Empty, UriKind.RelativeOrAbsolute) : new Uri(authorizationUrl),
                        TokenUrl = string.IsNullOrEmpty(tokenUrl) ? new Uri(string.Empty, UriKind.RelativeOrAbsolute) : new Uri(tokenUrl),
                        Scopes = new Dictionary<string, string>
                        {
                            { "read", "Read access to protected resources" },
                            { "write", "Write access to protected resources" }
                        }
                    }
                },
                Description =
                    "OAuth2 flow with Authorization Code. The access tokens it issues are JWTs, "
                    + "validated per RFC8725 exactly as the Bearer scheme describes."
            });

            var openIdConnectUrl = configuration.GetValue<string>("openApi:openId:openIdConnectUrl");
            // OpenId Connect
            c.AddSecurityDefinition("OpenId", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.OpenIdConnect,
                In = ParameterLocation.Header,
                OpenIdConnectUrl = string.IsNullOrEmpty(openIdConnectUrl) ? new Uri(string.Empty, UriKind.RelativeOrAbsolute) : new Uri(openIdConnectUrl),
                Description = "OpenID Connect authentication"
            });

            string xmlPath = null;
            var assemblyLocation = entryAssembly.Location;
            if (!string.IsNullOrEmpty(assemblyLocation))
            {
                var assemblyDirectoryLocation = Path.GetDirectoryName(assemblyLocation);
                if (!string.IsNullOrEmpty(assemblyDirectoryLocation))
                {
                    xmlPath = Path.Combine(assemblyDirectoryLocation, $"{assemblyName}.xml");
                    if (File.Exists(xmlPath))
                    {
                        var doc = new XPathDocument(xmlPath);

                        c.IncludeXmlComments(() => doc);
                    }
                }
            }

            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            foreach (var assembly in assemblies)
            {
                var xmlFileName = $"{assembly.GetName().Name}.xml";
                var xmlPathOther = Path.Combine(AppContext.BaseDirectory, xmlFileName);

                if (File.Exists(xmlPathOther) && xmlPathOther != xmlPath)
                {
                    var doc = new XPathDocument(xmlPathOther);

                    c.IncludeXmlComments(() => doc);
                }
            }

            // after the XML comments: their filter sets the description this one appends to
            c.OperationFilter<WebhookOperationFilter>();
        });
    }

    extension(IApplicationBuilder app)
    {
        public IApplicationBuilder UseOpenApi()
        {
            var entryAssembly = Assembly.GetEntryAssembly();
            if (entryAssembly == null)
            {
                throw new InvalidOperationException("Entry assembly is null. Cannot configure OpenAPI.");
            }

            var assemblyName = entryAssembly.FullName.Split(',').First();

            // The middleware of the documents takes the generator as an argument of its Invoke, so ASP.NET Core
            // resolves the generator for every request that reaches the middleware, whatever its path, and the
            // first of them runs its configuration (OpenApiDocumentRequestsTests). Only a path under the prefix of
            // the route template below can be a document, so only those go there.
            app.UseWhen(
                context => context.Request.Path.StartsWithSegments(DocumentPathPrefix, StringComparison.OrdinalIgnoreCase),
                documents => documents.UseSwagger(options =>
                {
                    options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
                    options.RouteTemplate = $"{DocumentRoutePrefix}/{assemblyName.ToLower()}/{{documentName}}.{{extension:regex(^(json|ya?ml)$)}}";
                }));

            return app;
        }

        public IApplicationBuilder UseOpenApiUI(Dictionary<string, string> endpoints)
        {
            app.UseSwaggerUI(o =>
            {
                o.RoutePrefix = "openapi";
                o.DocumentTitle = "DocSpace API";

                foreach (var (name, route) in endpoints)
                {
                    o.SwaggerEndpoint(route, name);
                }
            });

            app.UseEndpoints(endpointRouteBuilder =>
            {
                endpointRouteBuilder.MapSwagger();

                endpointRouteBuilder.MapScalarApiReference(((options, context) =>
                {
                    options.Servers = [];
                    options.EnabledTargets = [ScalarTarget.Node, ScalarTarget.CSharp, ScalarTarget.Python];
                    options.EnabledClients = [ScalarClient.Axios, ScalarClient.Fetch, ScalarClient.Python3, ScalarClient.HttpClient];
                    options.WithDefaultHttpClient(ScalarTarget.Node, ScalarClient.Axios);
                    // The concrete types behind a polymorphic schema. x-thirdparty-variant stays hidden: Scalar renders
                    // it as a raw tree of the whole twin operation; the other x- keys are for the SDK generator only.
                    options.WithShowExtensions("x-derived-types");
                    // Several request bodies have more than the 12 properties Scalar shows before "show more".
                    options.WithMaxVisibleRequestBodyProperties(0);
                    options.AddDocuments(endpoints.Select(r=> new ScalarDocument(r.Key)
                    {
                        RoutePattern = r.Value.ToLower(),
                        IsDefault = r.Key == "asc.files"
                    }));

                    var authCookie = context.Request.Cookies[CookiesManager.AuthCookiesName]?.ToString();
                    if (!string.IsNullOrEmpty(authCookie))
                    {
                        options.Authentication = new ScalarAuthenticationOptions
                        {
                            PreferredSecuritySchemes = [CookiesManager.AuthCookiesName]
                        };

                        options.AddApiKeyAuthentication(CookiesManager.AuthCookiesName, scheme =>
                        {
                            scheme.Name = CookiesManager.AuthCookiesName;
                            scheme.Value = authCookie;
                        });
                    }
                }));
            });

            return app;
        }
    }

    /// <summary>The first segment of the route every OpenAPI document of a service is served at.</summary>
    private const string DocumentRoutePrefix = "openapi";

    private const string DocumentPathPrefix = "/" + DocumentRoutePrefix;

    public static string CustomSchemaId(Type type)
    {
        return OpenApiSchemaId.Of(type);
    }

    private class AllowAnonymousFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            var allowAnonymous = context.MethodInfo.DeclaringType.GetCustomAttributes(true)
                .Union(context.MethodInfo.GetCustomAttributes(true))
                .OfType<AllowAnonymousAttribute>();

            //var authorizeAttribute = context.MethodInfo.DeclaringType.GetCustomAttributes(true)
            //    .Union (context.MethodInfo.GetCustomAttributes(true)) .OfType<AuthorizeAttribute>();


            operation.Security =
            [
                new OpenApiSecurityRequirement
                {
                    [ new OpenApiSecuritySchemeReference(CookiesManager.AuthCookiesName, context.Document)] = []
                },
                new OpenApiSecurityRequirement
                {
                    [ new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
                },
                new OpenApiSecurityRequirement
                {
                    [ new OpenApiSecuritySchemeReference("ApiKeyBearer", context.Document)] = []
                },
                new OpenApiSecurityRequirement
                {
                    [ new OpenApiSecuritySchemeReference("Basic", context.Document)] = []
                },
                new OpenApiSecurityRequirement
                {
                    [ new OpenApiSecuritySchemeReference("OAuth2", context.Document)] = ["read", "write"]
                },
                new OpenApiSecurityRequirement
                {
                    [ new OpenApiSecuritySchemeReference("OpenId", context.Document)] = []
                }
            ];

            if (allowAnonymous.Any())
            {
                // [AllowAnonymous] makes authentication optional, not absent: the server still reads the caller
                // (a rename, a version restore or a room read of a private entry needs one). The empty requirement
                // is what says so in OpenAPI - with no security at all the generated clients would never attach
                // the credentials they were configured with.
                operation.Security.Add(new OpenApiSecurityRequirement());
            }
            else
            {
                // An action may declare its own 401 through [SwaggerResponse]; its text is more precise than this one.
                operation.Responses ??= new OpenApiResponses();
                operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Unauthorized" });
            }

            //if(authorizeAttribute.Any())
            //{
            //    var authorizationDescription = new StringBuilder(" (Auth:");
            //    var policySelector = authorizeAttribute.Where(a => !string.IsNullOrEmpty(a.Policy)).Select(a => a.Policy);
            //    var schemaSelector = authorizeAttribute.Where(a => !string.IsNullOrEmpty(a.AuthenticationSchemes)).Select(a => a.AuthenticationSchemes);
            //    var rolesSelector = authorizeAttribute.Where(a => !string.IsNullOrEmpty(a.Roles)).Select(a => a.Roles);
            //    ApplyAuthorizeAttribute(authorizationDescription, policySelector, schemaSelector, rolesSelector);
            //    operation.Summary += authorizationDescription.ToString().TrimEnd(';') + ")";
            //}
        }

        private void ApplyAuthorizeAttribute(StringBuilder authorizationDescription, List<string> policySelector, List<string> schemaSelector, List<string> rolesSelector)
        {
            if (policySelector.Count != 0)
            {
                authorizationDescription.Append($" Policy: {string.Join(", ", policySelector)};");
            }
            if (schemaSelector.Count != 0)
            {
                authorizationDescription.Append($" Schema: {string.Join(", ", schemaSelector)};");
            }
            if (rolesSelector.Count != 0)
            {
                authorizationDescription.Append($" Roles: {string.Join(", ", rolesSelector)};");
            }
        }
    }


    /// <summary>
    /// Describes an <see cref="ApiDateTime"/> carried in a query, path or header as the ISO-8601 string it
    /// actually is. ApiDateTimeTypeConverter binds such a value from a single string, so pointing the parameter
    /// at the object component would both misdescribe the wire and make the string `example` invalid against
    /// it. Request and response bodies keep the component: there the json converter round-trips the whole type.
    /// </summary>
    private class ApiDateTimeParameterFilter : IOperationFilter
    {
        private static readonly string _apiDateTimeSchemaId = CustomSchemaId(typeof(ApiDateTime));

        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            foreach (var parameter in operation.Parameters ?? [])
            {
                if (parameter is OpenApiParameter openApiParameter &&
                    (openApiParameter.Schema as OpenApiSchemaReference)?.Reference.Id == _apiDateTimeSchemaId)
                {
                    openApiParameter.Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Format = "date-time"
                    };
                }
            }
        }
    }

    /// <summary>
    /// Spells a whole request model bound from the query string out as one query parameter per property.
    /// </summary>
    /// <remarks>
    /// A model with a custom binder (<c>BatchModelBinder</c> behind <c>GET files/fileops/move</c>) is described
    /// as a single object parameter named after the C# argument, <c>inDto</c>. Serialized as a form query it
    /// already sends the flat <c>folderIds=..&amp;destFolderId=..</c> the binder reads, so the wire does not
    /// change; what does is the SDK method, which no longer takes an argument called <c>inDto</c> and names
    /// every field an agent has to fill instead.
    /// </remarks>
    /// <summary>
    /// Fixes the camel case of query parameter names that start with an acronym.
    /// </summary>
    /// <remarks>
    /// <c>DescribeAllParametersInCamelCase</c> only lowers the first letter, so <c>AWSRegion</c> is published as
    /// <c>aWSRegion</c>; this spells it the way System.Text.Json does, <c>awsRegion</c>. Query binding ignores case,
    /// so the request that reaches the server is the same. The name cannot be fixed with <c>[FromQuery(Name)]</c> on
    /// the model property instead: the same model is bound from the body elsewhere, and a binding-source attribute on
    /// one of its properties turns off the body inference of <c>[ApiController]</c>.
    /// </remarks>
    private class AcronymQueryParameterNameFilter : IOperationFilter
    {
        private static readonly Regex _acronymStart = new("^[a-z][A-Z]{2}", RegexOptions.Compiled);

        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            foreach (var parameter in operation.Parameters ?? [])
            {
                if (parameter is OpenApiParameter { In: ParameterLocation.Query, Name: { } name } concrete && _acronymStart.IsMatch(name))
                {
                    concrete.Name = JsonNamingPolicy.CamelCase.ConvertName(char.ToUpperInvariant(name[0]) + name[1..]);
                }
            }
        }
    }

    /// <summary>
    /// Describes an id that is "an integer or a string" (a <see cref="JsonElement"/>) as a plain string when it travels
    /// in a query, path or header.
    /// </summary>
    /// <remarks>
    /// There the value is text either way, and the binder (<c>ParseQueryParam</c>) reads a numeric text as a number
    /// and anything else as a string, so <c>type: string</c> describes the wire exactly. The <c>oneOf</c> that suits a
    /// JSON body made every generator build a wrapper class for the parameter and put that wrapper's
    /// <c>toString()</c> on the query (<c>destFolderId=class ... { ActualInstance: 5 }</c>), so the generated methods
    /// of <c>GET files/fileops/move</c> and <c>GET files/fileops/checkdestfolder</c> could not send a valid request.
    /// It runs on the finished 3.1 document, where every example already sits in <c>examples</c>. The flattened query
    /// parameters share their schema objects with the body component, so the schemas are replaced, never changed in
    /// place.
    /// </remarks>
    private class IntegerOrStringParameterFilter : IDocumentFilter
    {
        public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
        {
            var operations = (swaggerDoc.Paths ?? []).Values.SelectMany(path => path.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>());

            foreach (var parameter in operations.SelectMany(operation => operation.Parameters ?? []))
            {
                if (parameter is not OpenApiParameter { In: not ParameterLocation.Cookie, Schema: OpenApiSchema schema } concrete)
                {
                    continue;
                }

                if (IsIntegerOrString(schema.OneOf) || IsIntegerOrString(schema.AnyOf))
                {
                    concrete.Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Description = schema.Description,
                        Examples = ToStringExamples(schema.Examples)
                    };
                }
                else if (schema.Items is OpenApiSchema items && (IsIntegerOrString(items.OneOf) || IsIntegerOrString(items.AnyOf)))
                {
                    concrete.Schema = new OpenApiSchema
                    {
                        Type = schema.Type,
                        Description = schema.Description,
                        Examples = ToStringExamples(schema.Examples),
                        Items = new OpenApiSchema { Type = JsonSchemaType.String }
                    };
                }
            }
        }

        /// <summary>
        /// The two variants a <see cref="JsonElement"/> id is described with. An enum is described by a string and an
        /// integer variant too, but each of those lists its members, and a query enum keeps its schema.
        /// </summary>
        private static bool IsIntegerOrString(IList<IOpenApiSchema> variants)
        {
            return variants is { Count: 2 } &&
                   variants.All(v => v.Enum is not { Count: > 0 }) &&
                   variants.Any(v => v.Type == JsonSchemaType.Integer) &&
                   variants.Any(v => v.Type == JsonSchemaType.String);
        }

        private static List<JsonNode> ToStringExamples(IList<JsonNode> examples)
        {
            return examples?.Select(ToStringExample).ToList();
        }

        private static JsonNode ToStringExample(JsonNode example)
        {
            return example switch
            {
                JsonArray array => new JsonArray([.. array.Select(ToStringExample)]),
                JsonValue value => JsonValue.Create(value.ToJsonString().Trim('"')),
                _ => example?.DeepClone()
            };
        }
    }

    private class FlattenObjectQueryParameterFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            if (operation.Parameters is not { Count: > 0 } parameters)
            {
                return;
            }

            for (var i = parameters.Count - 1; i >= 0; i--)
            {
                if (parameters[i] is not OpenApiParameter { In: ParameterLocation.Query, Schema: OpenApiSchemaReference reference })
                {
                    continue;
                }

                var properties = new Dictionary<string, IOpenApiSchema>();
                CollectProperties(reference.Reference.Id, context.SchemaRepository, properties);

                if (properties.Count == 0)
                {
                    // An enum or any other schema without members of its own stays a single parameter.
                    continue;
                }

                parameters.RemoveAt(i);

                var index = i;
                foreach (var (name, schema) in properties)
                {
                    parameters.Insert(index++, new OpenApiParameter
                    {
                        Name = name,
                        In = ParameterLocation.Query,
                        Description = schema.Description,
                        Schema = schema
                    });
                }
            }
        }

        private static void CollectProperties(string schemaId, SchemaRepository repository, Dictionary<string, IOpenApiSchema> properties)
        {
            if (!repository.Schemas.TryGetValue(schemaId, out var schema))
            {
                return;
            }

            foreach (var part in schema.AllOf ?? [])
            {
                if (part is OpenApiSchemaReference partReference)
                {
                    CollectProperties(partReference.Reference.Id, repository, properties);
                }
                else
                {
                    AddProperties(part, properties);
                }
            }

            AddProperties(schema, properties);
        }

        private static void AddProperties(IOpenApiSchema schema, Dictionary<string, IOpenApiSchema> properties)
        {
            foreach (var (name, property) in schema.Properties ?? new Dictionary<string, IOpenApiSchema>())
            {
                properties.TryAdd(name, property);
            }
        }
    }

    /// <summary>
    /// Publishes the webhooks an action declares with <see cref="RaisesWebhookAttribute"/>: each trigger with its
    /// condition in <c>x-docspace-webhooks</c>, and one sentence per attribute at the end of the description.
    /// </summary>
    /// <remarks>
    /// The sentence is for everything that only shows the description - Scalar, the SDK doc comments, an agent's tool
    /// definition. The extension is what the webhooks contract is built from: ASC.Webhooks.Contract reads it from the
    /// generated documents and lists, under every trigger, the operations that raise it. The trigger names are the
    /// ones a receiver sees in <c>event.trigger</c>, not the enum member names.
    /// </remarks>
    private class WebhookOperationFilter : IOperationFilter
    {
        private const string ExtensionName = "x-docspace-webhooks";

        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            var raises = context.MethodInfo.GetCustomAttributes<RaisesWebhookAttribute>().ToList();
            if (raises.Count == 0)
            {
                return;
            }

            var entries = raises
                .SelectMany(r => r.Triggers.Select(t => (Trigger: t, r.When)))
                .OrderBy(e => e.Trigger.GetOrder())
                .Select(e =>
                {
                    var entry = new JsonObject { ["trigger"] = e.Trigger.ToCustomString() };

                    if (e.When is not null)
                    {
                        entry["when"] = e.When;
                    }

                    return (JsonNode)entry;
                })
                .ToArray();

            operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
            operation.Extensions[ExtensionName] = new JsonNodeExtension(new JsonArray(entries));

            var sentences = string.Join(" ", raises.Select(Describe));

            operation.Description = string.IsNullOrWhiteSpace(operation.Description)
                ? sentences
                : $"{operation.Description.TrimEnd()}\n\n{sentences}";
        }

        private static string Describe(RaisesWebhookAttribute raises)
        {
            var names = raises.Triggers.OrderBy(t => t.GetOrder()).Select(t => $"`{t.ToCustomString()}`").ToList();
            var list = names.Count == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
            var noun = names.Count == 1 ? "webhook" : "webhooks";

            return raises.When is null
                ? $"Raises the {list} {noun}."
                : $"Raises the {list} {noun} {raises.When}.";
        }
    }

    /// <summary>
    /// Names a request body that has no model of its own after the request model that carries it.
    /// </summary>
    /// <remarks>
    /// A request model whose <c>[FromBody]</c> property is a bare array of numbers or enum values
    /// (<c>DeleteTemplateFilesRequestDto.FileIds</c>) puts an inline array schema on the operation. The SDK
    /// generators find no model name in it and call the argument <c>request_body</c>, where every other body is
    /// named after its model. The extension names only that argument: the body on the wire is still the bare
    /// array. A body that references a model, directly or through its array items, already gets that model's
    /// name and is left alone, and so is a body bound straight to an action parameter, which has no request
    /// model to be named after.
    /// </remarks>
    private class RequestBodyNameOperationFilter : IOperationFilter
    {
        private const string BodyNameExtension = "x-codegen-request-body-name";

        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            if (operation.RequestBody is not OpenApiRequestBody { Content: { Count: > 0 } content } requestBody ||
                content.Values.Any(media => media.Schema is null or OpenApiSchemaReference || media.Schema.Items is OpenApiSchemaReference))
            {
                return;
            }

            var body = context.ApiDescription.ParameterDescriptions.FirstOrDefault(p => p.Source == BindingSource.Body);
            var model = body?.ParameterDescriptor?.ParameterType;
            if (model == null || model == body.Type)
            {
                return;
            }

            requestBody.Extensions ??= new Dictionary<string, IOpenApiExtension>();
            requestBody.Extensions[BodyNameExtension] = new JsonNodeExtension(JsonValue.Create(CustomSchemaId(model)));
        }
    }

    /// <summary>
    /// Drops the <c>additionalProperties: false</c> the generator puts on every object schema, keeping it only
    /// where the type really refuses unmapped members.
    /// </summary>
    /// <remarks>
    /// The keyword does not compose: inside an <c>allOf</c> branch - and <see cref="CustomInheritanceSchemaFilter"/>
    /// turns every derived type into one - it sees that branch's own <c>properties</c> alone and rejects every
    /// field the sibling branches contribute, so a closed base or a closed composite documents a model with no
    /// fields at all. Whether a schema ends up in an <c>allOf</c> depends on which derived types a given service
    /// happens to generate, so the decision cannot be made there: a base left closed in one document and opened
    /// in another is the same component described two ways, which the joiner rejects outright. Hence the rule is
    /// a property of the type and nothing else.
    /// </remarks>
    private class OpenObjectSchemaFilter : ISchemaFilter
    {
        public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
        {
            // A dictionary carries its value schema in `additionalProperties` and leaves the flag alone; only the
            // `false` written by the object generator is up for removal.
            if (schema is not OpenApiSchema { AdditionalPropertiesAllowed: false, AdditionalProperties: null } openApiSchema)
            {
                return;
            }

            if (context.Type.GetCustomAttribute<JsonUnmappedMemberHandlingAttribute>()?.UnmappedMemberHandling
                == JsonUnmappedMemberHandling.Disallow)
            {
                return;
            }

            openApiSchema.AdditionalPropertiesAllowed = true;
        }
    }

    private class CustomInheritanceSchemaFilter : ISchemaFilter
    {
        public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
        {
            var type = context.Type;

            if (type.IsEnum || !type.IsClass || type == typeof(object) || IsSystemType(type))
            {
                return;
            }

            var baseType = type.BaseType;
            if (baseType == null || baseType == typeof(object) || IsSystemType(baseType) || baseType == typeof(BaseEntity))
            {
                return;
            }

            var baseProperties = GetAllBaseTypeProperties(type);
            if (baseProperties.Count == 0)
            {
                return;
            }

            if (schema is not OpenApiSchema openApiSchema)
            {
                return;
            }

            var originalProperties = schema.Properties;
            var originalRequired = schema.Required;

            var derivedPropertiesSchema = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Properties = new Dictionary<string, IOpenApiSchema>(),
                Required = new HashSet<string>()
            };

            foreach (var prop in originalProperties ?? Enumerable.Empty<KeyValuePair<string, IOpenApiSchema>>())
            {
                if (!baseProperties.Contains(prop.Key.ToLowerInvariant()))
                {
                    derivedPropertiesSchema.Properties.Add(prop.Key, prop.Value);
                    if (originalRequired?.Contains(prop.Key) == true)
                    {
                        derivedPropertiesSchema.Required.Add(prop.Key);
                    }
                }
            }

            if (derivedPropertiesSchema.Properties.Count == 0)
            {
                // The derived type adds nothing of its own. Emitting `allOf: [$ref base, {}]` here produces
                // an empty child schema, and code generators then build a model with no properties and no
                // parameterized constructor. Keep the flattened schema instead.
                return;
            }

            var baseTypeSchema = context.SchemaGenerator.GenerateSchema(baseType, context.SchemaRepository);

            var schemaId = CustomSchemaId(baseType);

            context.SchemaRepository.Schemas.TryAdd(schemaId, baseTypeSchema);

            openApiSchema.AllOf = new List<IOpenApiSchema>
            {
                new OpenApiSchemaReference(schemaId),
                derivedPropertiesSchema
            };

            openApiSchema.Properties = null;
            openApiSchema.Required = null;
            openApiSchema.Type = null;
        }

        private HashSet<string> GetAllBaseTypeProperties(Type type)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var currentType = type.BaseType;

            while (currentType != null && currentType != typeof(object))
            {
                foreach (var prop in currentType.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    var propName = char.ToLowerInvariant(prop.Name[0]) + prop.Name.Substring(1);
                    result.Add(propName);
                }

                currentType = currentType.BaseType;
            }

            return result;
        }

        private static bool IsSystemType(Type type)
        {
            return type.Namespace != null && type.Namespace.StartsWith("System");
        }
    }
}
