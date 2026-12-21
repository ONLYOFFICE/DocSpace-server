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

namespace ASC.Identity.Tests.Clients;

/// <summary>Who reaches a client, the JSON of the application API and the host filters the service drops. No host, no database.</summary>
public class ClientAccessTests
{
    private const string ClientId = "6c7cf17b-1bd3-47d5-94c6-be2d3570e168";

    private static readonly Guid _creator = Guid.NewGuid();
    private static readonly Guid _other = Guid.NewGuid();

    [Theory]
    [InlineData(SignatureRole.Admin, false, 7, true)]
    [InlineData(SignatureRole.Admin, true, 7, true)]
    [InlineData(SignatureRole.Admin, true, 8, false)]
    [InlineData(SignatureRole.User, true, 7, true)]
    [InlineData(SignatureRole.User, false, 7, false)]
    [InlineData(SignatureRole.User, true, 8, false)]
    [InlineData(SignatureRole.Guest, true, 7, false)]
    public void Client_IsReached_ByAnAdminOfItsPortal_AndByTheUserWhoCreatedIt(SignatureRole role, bool isCreator, int clientTenant, bool reached)
    {
        var caller = Caller(role, isCreator ? _creator : _other);
        var application = new OAuthApplication { TenantId = clientTenant, CreatedBy = _creator };

        var act = () => ClientService.Visible(caller, ClientId, application);

        if (reached)
        {
            act().Should().BeSameAs(application);
        }
        else
        {
            act.Should().Throw<IdentityProblemException>().Which.Status.Should().Be(404);
        }
    }

    [Fact]
    public void UnknownClient_IsTheSame404_AsAClientOutOfReach()
    {
        var user = Caller(SignatureRole.User, _other);

        var unknown = Problem(() => ClientService.Visible(user, ClientId, null!));
        var foreign = Problem(() => ClientService.Visible(user, ClientId, new OAuthApplication { TenantId = 7, CreatedBy = _creator }));
        var admin = Problem(() => ClientService.Visible(Caller(SignatureRole.Admin, _other), ClientId, null!));

        unknown.Status.Should().Be(404);
        foreign.Message.Should().Be(unknown.Message);
        unknown.Message.Should().Be($"Client with id {ClientId} for tenant 7 and user user@example.com was not found");
        admin.Message.Should().Be($"Client with id {ClientId} for tenant 7 was not found");
    }

    [Fact]
    public void ClientId_IsAGuid_ReadInAnyCase()
    {
        ClientService.NormalizeClientId(ClientId.ToUpperInvariant()).Should().Be(ClientId);

        var problem = Problem(() => ClientService.NormalizeClientId("not-an-id"));
        problem.Status.Should().Be(404);
        problem.Message.Should().Be("Client with id not-an-id was not found. Invalid client id format");
    }

    [Fact]
    public void Json_WritesNulls_UtcDatesWithZ_AndLeavesOutAMissingSecret()
    {
        var dto = new ClientDto
        {
            Name = "Test client",
            CreatedOn = new DateTime(2026, 12, 11, 14, 30, 0, DateTimeKind.Unspecified),
            ModifiedOn = new DateTime(2026, 12, 11, 14, 30, 0, 500, DateTimeKind.Utc)
        };

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(dto, IdentityJson.Options));
        var root = json.RootElement;

        root.GetProperty("description").ValueKind.Should().Be(JsonValueKind.Null);
        root.TryGetProperty("client_secret", out _).Should().BeFalse();
        root.GetProperty("created_on").GetString().Should().Be("2026-12-11T14:30:00Z");
        root.GetProperty("modified_on").GetString().Should().Be("2026-12-11T14:30:00.5Z");
        root.GetProperty("is_public").GetBoolean().Should().BeFalse();
    }

    /// <summary>The monolith hosts this service next to every other API: the portal filters leave its actions only.</summary>
    [Fact]
    public void PortalFilters_LeaveTheActionsOfThisService_AndNoOther_AndTheAuthenticatedCallerFilterStays()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddMvcCore(options =>
            {
                options.Filters.Add(new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
                foreach (var type in PortalFilterRemover.PortalFilters)
                {
                    options.Filters.Add(new TypeFilterAttribute(type));
                }
            })
            .ConfigureApplicationPartManager(manager =>
            {
                manager.ApplicationParts.Clear();
                manager.ApplicationParts.Add(new AssemblyPart(typeof(ClientsController).Assembly));
                manager.ApplicationParts.Add(new AssemblyPart(typeof(PortalFilterProbeController).Assembly));
            });
        var registered = new ServiceCollection().AddIdentityServices(new ConfigurationBuilder().Build());
        foreach (var descriptor in registered.Where(d => d.ServiceType == typeof(IActionDescriptorProvider)))
        {
            builder.Services.Add(descriptor);
        }

        using var app = builder.Build();
        var actions = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items.OfType<ControllerActionDescriptor>().ToList();
        var ours = actions.Where(a => a.ControllerTypeInfo.Assembly == typeof(ClientsController).Assembly).ToList();
        var other = actions.Single(a => a.ControllerTypeInfo.AsType() == typeof(PortalFilterProbeController));

        ours.Should().NotBeEmpty();
        ours.Should().AllSatisfy(a =>
        {
            PortalFilterTypes(a).Should().BeEmpty();
            a.FilterDescriptors.Select(f => f.Filter).OfType<AuthorizeFilter>().Should().ContainSingle();
        });
        PortalFilterTypes(other).Should().BeEquivalentTo(PortalFilterRemover.PortalFilters);
    }

    /// <summary>The document lists the routes clients call once, without the host's 401 the signature never answers.</summary>
    [Fact]
    public void Document_DropsTheShortRoutes_AndTheHostsUnauthorized_AndNamesTheTwoUserInfoOperations()
    {
        static OpenApiPathItem Item(params HttpMethod[] methods)
        {
            var item = new OpenApiPathItem { Operations = [] };
            foreach (var method in methods)
            {
                item.Operations[method] = new OpenApiOperation
                {
                    OperationId = "getUserInfo",
                    Responses = new OpenApiResponses { ["200"] = new OpenApiResponse(), ["401"] = new OpenApiResponse() }
                };
            }

            return item;
        }

        var document = new OpenApiDocument
        {
            Paths = new OpenApiPaths
            {
                ["/api/2.0/clients"] = Item(HttpMethod.Get),
                ["/api/2.0/clients/{clientId}"] = Item(HttpMethod.Get),
                ["/api/2.0/scopes"] = Item(HttpMethod.Get),
                ["/api/2.0/clientsettings"] = Item(HttpMethod.Get),
                ["/api/2.0/oauth2/clients/{clientId}"] = Item(HttpMethod.Get),
                ["/oauth2/userinfo"] = Item(HttpMethod.Get, HttpMethod.Post),
                ["/oauth2/token"] = Item(HttpMethod.Post)
            }
        };

        new IdentityDocumentFilter().Apply(document, null!);

        document.Paths.Keys.Should().BeEquivalentTo(
            "/api/2.0/clientsettings", "/api/2.0/oauth2/clients/{clientId}", "/oauth2/userinfo", "/oauth2/token", IdentityDocumentFilter.MetadataRoute);
        document.Paths["/api/2.0/oauth2/clients/{clientId}"].Operations![HttpMethod.Get].Responses!.Keys.Should().Equal("200");
        document.Paths["/oauth2/token"].Operations![HttpMethod.Post].Responses!.Keys.Should().BeEquivalentTo("200", "401");
        var userInfo = document.Paths["/oauth2/userinfo"].Operations!;
        userInfo[HttpMethod.Get].OperationId.Should().Be("getUserInfo");
        userInfo[HttpMethod.Post].OperationId.Should().Be("postUserInfo");
        userInfo[HttpMethod.Get].Responses!.Keys.Should().BeEquivalentTo("200", "401");
    }

    /// <summary>
    /// The SDKs are generated from the document the Java service published: the tags, the signature scheme, the
    /// parameters of the authorization request, the required limit and the OPTIONS of the metadata are the same here.
    /// Two differ, as the service answers: <c>redirect_uri</c> and <c>scope</c> may be left out of the authorization
    /// request, and the request may come without a signature.
    /// </summary>
    [Fact]
    public void Document_KeepsTheTagsTheSchemeAndTheParametersOfThePublishedOne()
    {
        static OpenApiPathItem Item(params (HttpMethod Method, string[] Parameters)[] operations)
        {
            return new OpenApiPathItem
            {
                Operations = operations.ToDictionary(o => o.Method, o => new OpenApiOperation
                {
                    Parameters = [.. o.Parameters.Select(IOpenApiParameter (name) => new OpenApiParameter { Name = name, In = ParameterLocation.Query })],
                    Security = [new OpenApiSecurityRequirement()]
                })
            };
        }

        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
                {
                    ["Bearer"] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http },
                    ["Basic"] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http }
                }
            },
            Paths = new OpenApiPaths
            {
                ["/api/2.0/oauth2/clients"] = Item((HttpMethod.Get, ["limit"]), (HttpMethod.Post, [])),
                ["/api/2.0/oauth2/clients/info"] = Item((HttpMethod.Get, ["limit"])),
                ["/api/2.0/oauth2/clients/consents"] = Item((HttpMethod.Get, ["limit"])),
                ["/api/2.0/oauth2/clients/{clientId}/revoke"] = Item((HttpMethod.Delete, [])),
                ["/api/2.0/oauth2/clients/{clientId}/public/info"] = Item((HttpMethod.Get, [])),
                ["/api/2.0/oauth2/scopes"] = Item((HttpMethod.Get, [])),
                ["/oauth2/authorize"] = Item((HttpMethod.Get, []), (HttpMethod.Post, [])),
                ["/oauth2/token"] = Item((HttpMethod.Post, [])),
                ["/oauth2/userinfo"] = Item((HttpMethod.Get, []))
            }
        };

        new IdentityDocumentFilter().Apply(document, null!);

        OpenApiOperation Of(string path, HttpMethod method) => document.Paths[path].Operations![method];
        static string TagOf(OpenApiOperation operation) => operation.Tags!.Single().Reference.Id!;
        static string? SchemeOf(OpenApiOperation operation) => operation.Security?.Single().Keys.Single().Reference.Id;

        document.Components.SecuritySchemes.Keys.Should().BeEquivalentTo(IdentityDocumentFilter.SignatureScheme, IdentityDocumentFilter.BearerScheme);
        document.Tags!.Select(t => t.Name).Should().BeEquivalentTo(
            IdentityDocumentFilter.AuthorizationTag, IdentityDocumentFilter.DiscoveryTag, IdentityDocumentFilter.ManagementTag,
            IdentityDocumentFilter.QueryingTag, IdentityDocumentFilter.ScopesTag);

        TagOf(Of("/api/2.0/oauth2/clients", HttpMethod.Get)).Should().Be(IdentityDocumentFilter.QueryingTag);
        TagOf(Of("/api/2.0/oauth2/clients", HttpMethod.Post)).Should().Be(IdentityDocumentFilter.ManagementTag);
        TagOf(Of("/api/2.0/oauth2/clients/consents", HttpMethod.Get)).Should().Be(IdentityDocumentFilter.QueryingTag);
        TagOf(Of("/api/2.0/oauth2/clients/{clientId}/revoke", HttpMethod.Delete)).Should().Be(IdentityDocumentFilter.ManagementTag);
        TagOf(Of("/api/2.0/oauth2/clients/{clientId}/public/info", HttpMethod.Get)).Should().Be(IdentityDocumentFilter.QueryingTag);
        TagOf(Of("/api/2.0/oauth2/scopes", HttpMethod.Get)).Should().Be(IdentityDocumentFilter.ScopesTag);
        TagOf(Of("/oauth2/token", HttpMethod.Post)).Should().Be(IdentityDocumentFilter.AuthorizationTag);

        SchemeOf(Of("/api/2.0/oauth2/clients", HttpMethod.Post)).Should().Be(IdentityDocumentFilter.SignatureScheme);
        SchemeOf(Of("/oauth2/authorize", HttpMethod.Post)).Should().Be(IdentityDocumentFilter.SignatureScheme);
        SchemeOf(Of("/oauth2/userinfo", HttpMethod.Get)).Should().Be(IdentityDocumentFilter.BearerScheme);
        Of("/api/2.0/oauth2/clients/{clientId}/public/info", HttpMethod.Get).Security.Should().BeNull();
        Of("/oauth2/token", HttpMethod.Post).Security.Should().BeNull();

        var authorize = Of("/oauth2/authorize", HttpMethod.Get);
        authorize.Parameters!.Should().OnlyContain(p => p.In == ParameterLocation.Query)
            .And.Subject.Select(p => (p.Name, p.Required)).Should().Equal(("response_type", true), ("client_id", true), ("redirect_uri", false), ("scope", false));
        authorize.Security!.Select(r => r.Keys.SingleOrDefault()?.Reference.Id).Should().Equal(IdentityDocumentFilter.SignatureScheme, null);
        Of("/oauth2/authorize", HttpMethod.Post).Parameters.Should().BeEmpty();

        Of("/api/2.0/oauth2/clients", HttpMethod.Get).Parameters!.Single().Required.Should().BeFalse("the clients list has a default page size");
        foreach (var path in new[] { "/api/2.0/oauth2/clients/info", "/api/2.0/oauth2/clients/consents" })
        {
            var limit = Of(path, HttpMethod.Get).Parameters!.Single();
            limit.Required.Should().BeTrue();
            limit.Schema!.Type.Should().Be(JsonSchemaType.Integer);
            limit.Schema.Minimum.Should().Be("1");
            limit.Schema.Maximum.Should().Be("50");
        }

        var options = Of(IdentityDocumentFilter.MetadataRoute, HttpMethod.Options);
        options.OperationId.Should().Be("handleOptions");
        TagOf(options).Should().Be(IdentityDocumentFilter.DiscoveryTag);
        options.Responses!.Keys.Should().Equal("200");
    }

    /// <summary>The service answers without the host's envelope, and the application API fails with its own problem body.</summary>
    [Fact]
    public void Document_UnwrapsTheSuccessBodies_AndDeclaresTheProblemBodyForTheApplicationErrors()
    {
        static OpenApiMediaType Json(string id) => new() { Schema = new OpenApiSchemaReference(id) };

        static OpenApiOperation Operation() => new()
        {
            Responses = new OpenApiResponses
            {
                ["200"] = new OpenApiResponse { Content = new Dictionary<string, IOpenApiMediaType> { ["application/json"] = Json("ClientWrapper") } },
                ["404"] = new OpenApiResponse { Content = new Dictionary<string, IOpenApiMediaType> { ["application/json"] = Json(nameof(ProblemDto)) } },
                ["429"] = new OpenApiResponse { Content = new Dictionary<string, IOpenApiMediaType> { ["application/json"] = Json("ErrorApiResponse") } },
                ["500"] = new OpenApiResponse { Content = new Dictionary<string, IOpenApiMediaType> { ["application/json"] = Json("ErrorApiResponse") } }
            }
        };

        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["ClientWrapper"] = new OpenApiSchema
                    {
                        Properties = new Dictionary<string, IOpenApiSchema> { ["response"] = new OpenApiSchemaReference(nameof(ClientDto)), ["count"] = new OpenApiSchema() }
                    },
                    [nameof(ClientDto)] = new OpenApiSchema(),
                    [nameof(ProblemDto)] = new OpenApiSchema(),
                    ["ErrorApiResponse"] = new OpenApiSchema()
                }
            },
            Paths = new OpenApiPaths
            {
                ["/api/2.0/oauth2/clients/{clientId}"] = new OpenApiPathItem { Operations = new() { [HttpMethod.Get] = Operation() } },
                ["/oauth2/token"] = new OpenApiPathItem { Operations = new() { [HttpMethod.Post] = Operation() } }
            }
        };

        new IdentityDocumentFilter().Apply(document, null!);

        document.Components.Schemas.Keys.Should().BeEquivalentTo(nameof(ClientDto), nameof(ProblemDto), "ErrorApiResponse");
        var application = document.Paths["/api/2.0/oauth2/clients/{clientId}"].Operations![HttpMethod.Get].Responses!;
        var token = document.Paths["/oauth2/token"].Operations![HttpMethod.Post].Responses!;
        foreach (var responses in new[] { application, token })
        {
            ((OpenApiSchemaReference)responses["200"].Content!["application/json"].Schema!).Reference.Id.Should().Be(nameof(ClientDto));
            ((OpenApiSchemaReference)responses["429"].Content!["application/json"].Schema!).Reference.Id.Should().Be("ErrorApiResponse");
        }

        foreach (var code in new[] { "404", "500" })
        {
            application[code].Content!.Keys.Should().Equal(IdentityProblem.ContentType);
            ((OpenApiSchemaReference)application[code].Content![IdentityProblem.ContentType].Schema!).Reference.Id.Should().Be(nameof(ProblemDto));
        }

        ((OpenApiSchemaReference)token["500"].Content!["application/json"].Schema!).Reference.Id.Should().Be("ErrorApiResponse");
    }

    private static List<Type> PortalFilterTypes(ControllerActionDescriptor action)
    {
        return [.. action.FilterDescriptors.Select(f => f.Filter).OfType<TypeFilterAttribute>().Select(f => f.ImplementationType)];
    }

    private static SignatureCaller Caller(SignatureRole role, Guid userId)
    {
        return new SignatureCaller(userId, "Test User", "user@example.com", 7, "https://portal.example", role);
    }

    private static IdentityProblemException Problem(Action action)
    {
        return action.Should().Throw<IdentityProblemException>().Which;
    }
}

/// <summary>A controller of another assembly, as the monolith has many: the portal filters stay on it.</summary>
[Route("identityTests/portalFilterProbe")]
public sealed class PortalFilterProbeController : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        return Ok();
    }
}
