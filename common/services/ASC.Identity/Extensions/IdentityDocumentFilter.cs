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

/// <summary>
/// Keeps the document of this service to one operation per route a client calls, with the bodies the service sends,
/// under the tags, the security scheme and the parameters of the document the Java service published: the SDKs are
/// generated from it. Runs after the host's filters (Startup adds it after the base services).
/// </summary>
public sealed class IdentityDocumentFilter : IDocumentFilter
{
    /// <summary>The routes nginx reaches after it strips <c>/oauth2</c>; clients call the long ones.</summary>
    internal static readonly string[] ShortRoutes = ["/api/2.0/clients", "/api/2.0/scopes"];

    private const string ApplicationRoutes = "/api/2.0/oauth2/";
    private const string WrapperSuffix = "Wrapper";
    private const string WrappedProperty = "response";
    private const string HostErrorSchema = "ErrorApiResponse";
    private const string RateLimited = "429";

    internal const string SignatureScheme = "x-signature";
    internal const string BearerScheme = "Bearer";
    internal const string MetadataRoute = "/.well-known/oauth-authorization-server";
    internal const string AuthorizationTag = "OAuth 2.0 / Authorization";
    internal const string DiscoveryTag = "OAuth 2.0 / Discovery";
    internal const string ManagementTag = "OAuth 2.0 / Client Management";
    internal const string QueryingTag = "OAuth 2.0 / Client Querying";
    internal const string ScopesTag = "OAuth 2.0 / Scope Management";

    private const string DisplayName = "x-displayName";
    private const string PublicInfoSuffix = "/public/info";
    private const string LimitParameter = "limit";

    // PageRequest.Limit refuses a request without the limit on these two; the clients list has a default.
    private static readonly string[] _limitRequired = ["/api/2.0/oauth2/clients/info", "/api/2.0/oauth2/clients/consents"];

    public void Apply(OpenApiDocument document, DocumentFilterContext context)
    {
        foreach (var path in document.Paths.Keys.Where(p => ShortRoutes.Any(r => p == r || p.StartsWith(r + "/", StringComparison.Ordinal))).ToList())
        {
            document.Paths.Remove(path);
        }

        var unwrapped = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (path, item) in document.Paths)
        {
            var application = path.StartsWith(ApplicationRoutes, StringComparison.Ordinal);
            foreach (var operation in item.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>())
            {
                // Every controller of the service has [DisableResponseWrapper]: the body is not in the host's envelope.
                Unwrap(document, operation, unwrapped);

                if (application)
                {
                    // The host adds a 401 to every operation that needs a caller; the signature scheme answers 403.
                    operation.Responses?.Remove("401");

                    // IdentityProblemFilterAttribute writes every failure of the application API as application/problem+json;
                    // the rate limiter runs before it.
                    foreach (var (code, response) in operation.Responses ?? [])
                    {
                        if (code != RateLimited && response is OpenApiResponse concrete &&
                            (ReferencesSchema(concrete, HostErrorSchema) || ReferencesSchema(concrete, nameof(ProblemDto))))
                        {
                            concrete.Content = new Dictionary<string, IOpenApiMediaType>
                            {
                                [IdentityProblem.ContentType] = new OpenApiMediaType { Schema = new OpenApiSchemaReference(nameof(ProblemDto), document) }
                            };
                        }
                    }
                }
            }

            if (path == "/oauth2/userinfo" && item.Operations?.TryGetValue(HttpMethod.Post, out var post) == true)
            {
                post.OperationId = "postUserInfo";
            }
        }

        foreach (var id in unwrapped)
        {
            document.Components?.Schemas?.Remove(id);
        }

        MatchPublished(document);
    }

    private static void MatchPublished(OpenApiDocument document)
    {
        document.Components ??= new OpenApiComponents();
        var schemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            [SignatureScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Cookie,
                Name = SignatureScheme,
                Description = "JWT signature used for authentication. The token must be obtained via the `api/2.0/security/oauth2/token` endpoint. It is passed as a cookie with the name `x-signature`."
            }
        };
        if (document.Components.SecuritySchemes?.TryGetValue(BearerScheme, out var bearer) == true)
        {
            schemes[BearerScheme] = bearer;
        }

        document.Components.SecuritySchemes = schemes;

        document.Tags = new HashSet<OpenApiTag>
        {
            Tag(AuthorizationTag, "Authorization", "The OAuth2 authorization flow: the authorization request, the consent submission and the exchange of an authorization code for tokens."),
            Tag(DiscoveryTag, "Discovery", "The OAuth 2.0 Authorization Server metadata endpoint a client probes before it starts a flow."),
            Tag(ManagementTag, "Client Management", "APIs for managing OAuth2 clients including creation, updates, deletion and activation"),
            Tag(QueryingTag, "Client Querying", "APIs for retrieving OAuth2 client information and user consents"),
            Tag(ScopesTag, "Scope Management", "APIs for retrieving OAuth2 scopes and their permissions")
        };

        foreach (var (path, item) in document.Paths)
        {
            var application = path.StartsWith(ApplicationRoutes, StringComparison.Ordinal);
            foreach (var (method, operation) in item.Operations ?? [])
            {
                operation.Tags = new HashSet<OpenApiTagReference> { new(TagOf(path, method, application), document) };
                operation.Security = SchemeOf(path, application) is { } scheme
                    ? [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(scheme, document)] = [] }]
                    : null;

                // The authorization request is also sent without a signature: the user is then sent to the login page.
                if (path == "/oauth2/authorize" && method == HttpMethod.Get)
                {
                    operation.Security?.Add(new OpenApiSecurityRequirement());
                }

                foreach (var limit in (operation.Parameters ?? []).OfType<OpenApiParameter>().Where(p => p.Name == LimitParameter))
                {
                    limit.Required = _limitRequired.Contains(path);
                    limit.Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Integer,
                        Format = "int32",
                        Minimum = PageRequest.MinLimit.ToString(CultureInfo.InvariantCulture),
                        Maximum = PageRequest.MaxLimit.ToString(CultureInfo.InvariantCulture)
                    };
                }

                if (path == "/oauth2/authorize" && method == HttpMethod.Get && operation.Parameters is not { Count: > 0 })
                {
                    // OpenIddict reads the request itself, so the action declares none of its parameters.
                    operation.Parameters =
                    [
                        Query("response_type", "code", "The OAuth 2.0 response type. Only code is supported: this server issues an authorization code, never a token, from this endpoint.", required: true),
                        Query("client_id", "6c7cf17b-1bd3-47d5-94c6-be2d3570e168", "The identifier the client was given when it was registered. It selects both the client shown on the consent screen and the set of redirect URIs the request is checked against.", required: true),
                        Query("redirect_uri", "https://example.com", "Where to send the user once authorization is complete. It has to be one of the redirect URIs registered for the client, otherwise the request is refused. It can be left out when the client has one redirect URI.", required: false),
                        Query("scope", "files:read", "The permissions being asked for, as a space-separated list. Every scope has to be one the client is registered for. Without it, the request asks for every scope of the client.", required: false)
                    ];
                }
            }
        }

        // OpenIddict answers the bare OPTIONS of the metadata document (AnswerMetadataOptions); no action declares it.
        document.Paths.TryAdd(MetadataRoute, new OpenApiPathItem
        {
            Operations = new Dictionary<HttpMethod, OpenApiOperation>
            {
                [HttpMethod.Options] = new()
                {
                    OperationId = "handleOptions",
                    Summary = "Probe the discovery endpoint",
                    Description = "Answers a bare OPTIONS request of the OAuth 2.0 Authorization Server metadata endpoint. The endpoint needs no authentication and reads nothing from the request. It answers 200 with an empty body and changes no state. To get the metadata document, send a GET to the same path.",
                    Tags = new HashSet<OpenApiTagReference> { new(DiscoveryTag, document) },
                    Responses = new OpenApiResponses { ["200"] = new OpenApiResponse { Description = "Request accepted; the response carries no body" } }
                }
            }
        });
    }

    private static string TagOf(string path, HttpMethod method, bool application)
    {
        if (!application)
        {
            return AuthorizationTag;
        }

        if (path.StartsWith(ApplicationRoutes + "scopes", StringComparison.Ordinal))
        {
            return ScopesTag;
        }

        return method == HttpMethod.Get ? QueryingTag : ManagementTag;
    }

    /// <summary>The scheme an operation asks for; null for the ones anyone may call.</summary>
    private static string SchemeOf(string path, bool application)
    {
        if (application)
        {
            return path.EndsWith(PublicInfoSuffix, StringComparison.Ordinal) ? null : SignatureScheme;
        }

        return path switch
        {
            "/oauth2/authorize" => SignatureScheme,
            "/oauth2/userinfo" => BearerScheme,
            _ => null
        };
    }

    private static OpenApiTag Tag(string name, string displayName, string description)
    {
        return new OpenApiTag
        {
            Name = name,
            Description = description,
            Extensions = new Dictionary<string, IOpenApiExtension> { [DisplayName] = new JsonNodeExtension(displayName) }
        };
    }

    private static OpenApiParameter Query(string name, string example, string description, bool required)
    {
        return new OpenApiParameter
        {
            Name = name,
            In = ParameterLocation.Query,
            Required = required,
            Description = description,
            Example = example,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String }
        };
    }

    private static void Unwrap(OpenApiDocument document, OpenApiOperation operation, HashSet<string> unwrapped)
    {
        foreach (var (code, response) in operation.Responses ?? [])
        {
            if (!code.StartsWith('2') || response.Content == null)
            {
                continue;
            }

            foreach (var mediaType in response.Content.Values.OfType<OpenApiMediaType>())
            {
                if (mediaType.Schema is OpenApiSchemaReference { Reference.Id: { } id } && id.EndsWith(WrapperSuffix, StringComparison.Ordinal) &&
                    document.Components?.Schemas?.TryGetValue(id, out var wrapper) == true &&
                    wrapper.Properties?.TryGetValue(WrappedProperty, out var payload) == true)
                {
                    // The wrapper's text about its own property goes with the wrapper.
                    if (payload is OpenApiSchema concrete)
                    {
                        concrete.Description = null;
                    }

                    mediaType.Schema = payload is OpenApiSchemaReference { Reference.Id: { } payloadId } ? new OpenApiSchemaReference(payloadId, document) : payload;
                    unwrapped.Add(id);
                }
            }
        }
    }

    private static bool ReferencesSchema(OpenApiResponse response, string id)
    {
        return response.Content?.Values.Any(m => m.Schema is OpenApiSchemaReference reference && reference.Reference.Id == id) == true;
    }
}
