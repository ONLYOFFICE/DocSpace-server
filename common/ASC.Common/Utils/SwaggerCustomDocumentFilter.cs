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

using Microsoft.OpenApi;

using Swashbuckle.AspNetCore.SwaggerGen;

namespace ASC.Api.Core.Extensions;

public class HideRouteDocumentFilter(string routeToHide) : IDocumentFilter
{
    public void Apply(OpenApiDocument document, DocumentFilterContext context)
    {
        document.Paths.Remove(routeToHide);
    }
}

public class ErrorResponseFilter : IDocumentFilter
{
    // The body CustomExceptionHandler writes on every failure it handles: it serializes an
    // ErrorApiResponse with WriteAsJsonAsync, so an error status carries exactly this shape. Until
    // it was documented the document declared error statuses with no body at all, which left the
    // generated SDKs with no error type to deserialize into.
    private const string ErrorSchemaId = "ErrorApiResponse";

    // 502/503 are excluded on purpose: the reverse proxy sends them with a body that may be HTML
    // (their descriptions below say so). The handler also answers 502 when a service the server
    // calls fails, and 503 when a distributed lock is busy, but the generic response cannot tell
    // the two sources apart, so it gets no JSON schema.
    private static readonly string[] _handlerStatuses =
        ["400", "401", "402", "403", "404", "405", "409", "413", "415", "429", "500", "501"];

    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        swaggerDoc.Components ??= new OpenApiComponents();
        swaggerDoc.Components.Headers ??= new Dictionary<string, IOpenApiHeader>();
        swaggerDoc.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        swaggerDoc.Components.Schemas[ErrorSchemaId] = BuildErrorSchema();

        foreach (var operation in swaggerDoc.Paths.Values.Where(path => path.Operations != null).SelectMany(path => path.Operations.Values))
        {
            if (operation.Responses == null)
            {
                continue;
            }

            // Every operation can fail this way: an exception nothing maps ends up a 500 here.
            operation.Responses.TryAdd("500", new OpenApiResponse { Description = "Internal Server Error." });

            // 400, in contrast, is only reachable where there is something to reject - model binding
            // and validation run against parameters and a request body. Declaring it on an operation
            // that takes neither would document a response that cannot happen.
            if (operation.Parameters is { Count: > 0 } || operation.RequestBody != null)
            {
                operation.Responses.TryAdd("400", new OpenApiResponse { Description = "Bad Request." });
            }

            operation.Responses.TryAdd("502", new OpenApiResponse { Description = "Bad Gateway. Returned by the server when a service it depends on fails, or by the reverse proxy; a response from the proxy may have an HTML body and not JSON." });
            operation.Responses.TryAdd("503", new OpenApiResponse { Description = "Service Unavailable. Returned by the server, with a Retry-After header, when another request holds the same data, or by the reverse proxy; a response from the proxy may have an HTML body and not JSON." });

            foreach (var status in _handlerStatuses)
            {
                if (operation.Responses.TryGetValue(status, out var response) &&
                    response is OpenApiResponse { Content: null } concrete)
                {
                    concrete.Content = new Dictionary<string, IOpenApiMediaType>
                    {
                        ["application/json"] = new OpenApiMediaType { Schema = new OpenApiSchemaReference(ErrorSchemaId) }
                    };
                }
            }
        }
    }

    // Hand-built rather than reflected off ErrorApiResponse: the type lives in ASC.Api.Core, which
    // this assembly does not reference, and a generated schema would carry no prose anyway - the
    // ruleset requires a description on the component and on every property.
    private static OpenApiSchema BuildErrorSchema() => new()
    {
        Type = JsonSchemaType.Object,
        Description = "The error body returned with every failed request.",
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["status"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Description = "The response status flag. Always 1 on an error, as opposed to 0 on success." },
            ["statusCode"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Description = "The HTTP status code of the response, repeated in the body." },
            ["error"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Description = "What went wrong.",
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["message"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "The human-readable error message." },
                    ["type"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "The .NET type of the underlying exception. Only sent when stack traces are enabled." },
                    ["stack"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "The stack trace of the underlying exception. Only sent when stack traces are enabled." },
                    ["hresult"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Description = "The HRESULT of the underlying exception. Only sent when stack traces are enabled." }
                }
            }
        }
    };
}

public class DerivedSchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if(schema is not OpenApiSchema openApiSchema)
        {
            return;
        }

        var baseType = context.Type;
        var derivedTypes = baseType.GetCustomAttributes<JsonDerivedTypeAttribute>(true).Select(attr => attr.DerivedType).Distinct().ToList();
        if (derivedTypes.Count > 0)
        {
            openApiSchema.Extensions ??= new Dictionary<string, IOpenApiExtension>();
            openApiSchema.Extensions.Add("x-derived", new JsonNodeExtension(true));
            var derivedArray = new JsonArray();
            foreach (var type in derivedTypes)
            {
                var schemaId = OpenApiSchemaId.Of(type);
                derivedArray.Add(schemaId);
            }

            if (derivedArray.Any())
            {
                openApiSchema.Extensions["x-derived-types"] = new JsonNodeExtension(derivedArray);
            }

            DescribeUnion(openApiSchema, derivedTypes, context);
            DescribeDiscriminator(openApiSchema, baseType, derivedTypes);
        }
    }

    /// <summary>
    /// Publishes the type discriminator of a <see cref="JsonPolymorphicAttribute"/> base as its <c>discriminator</c>, with
    /// the value of every <see cref="JsonDerivedTypeAttribute"/> mapped to that type's schema.
    /// </summary>
    /// <remarks>
    /// A generator that sees the discriminator builds the derived model for each object of a list declared with the base
    /// type, instead of the base model, which drops every field only the derived types carry. <c>TypeDiscriminatorModifier</c>
    /// writes the property on every derived object; it is published as an optional string of the base all the same,
    /// because a response limited by the <c>fields</c> query parameter carries only the fields asked for. A mapped
    /// type the document does not contain yet is added by
    /// <see cref="DiscriminatorTargetsDocumentFilter"/>: generating it here, while the base itself is still being
    /// generated, would register the base twice.
    /// </remarks>
    private static void DescribeDiscriminator(OpenApiSchema schema, Type baseType, List<Type> derivedTypes)
    {
        var name = baseType.GetCustomAttribute<JsonPolymorphicAttribute>()?.TypeDiscriminatorPropertyName;

        if (string.IsNullOrEmpty(name) || schema.Properties is not { Count: > 0 })
        {
            return;
        }

        var mapping = new Dictionary<string, OpenApiSchemaReference>();

        foreach (var attribute in baseType.GetCustomAttributes<JsonDerivedTypeAttribute>(true))
        {
            if (attribute.TypeDiscriminator is string value && derivedTypes.Contains(attribute.DerivedType))
            {
                var schemaId = OpenApiSchemaId.Of(attribute.DerivedType);
                mapping[value] = new OpenApiSchemaReference(schemaId);
                DiscriminatorTargetsDocumentFilter.MappedTypes[schemaId] = attribute.DerivedType;
            }
        }

        if (mapping.Count == 0)
        {
            return;
        }

        schema.Discriminator = new OpenApiDiscriminator { PropertyName = name, Mapping = mapping };
        schema.Properties[name] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = $"Which concrete type the object is: {string.Join(", ", mapping.Keys.Select(k => $"`{k}`"))}. It is "
                + "what tells the types apart in a list that mixes several of them; a response limited by `fields` may leave "
                + "it out.",
            Examples = [JsonValue.Create(mapping.Keys.First())]
        };
    }

    /// <summary>
    /// Turns a base that declares nothing of its own into the union it actually is.
    /// </summary>
    /// <remarks>
    /// Such a base - a marker interface, or an abstract class holding only the <c>[JsonDerivedType]</c>
    /// list - reflects to an empty object, so the response reads as "some object with no fields" and the
    /// only hint of what can arrive is the extension above, which no generator reads. <c>oneOf</c> states
    /// it in a keyword every consumer understands, and generating each derived schema is also what puts
    /// it in the document: referencing one by name alone leaves the reference dangling. A base that does
    /// carry properties is already described by them, and its derived types point back at it through
    /// <c>allOf</c>, so it is left alone rather than described twice.
    /// </remarks>
    private static void DescribeUnion(OpenApiSchema schema, List<Type> derivedTypes, SchemaFilterContext context)
    {
        if (schema.Properties is { Count: > 0 } || schema.OneOf is { Count: > 0 } || schema.AllOf is { Count: > 0 })
        {
            return;
        }

        schema.OneOf = derivedTypes
            .Select(type => context.SchemaGenerator.GenerateSchema(type, context.SchemaRepository))
            .ToList();

        // A union is not an object in its own right, and claiming both would contradict the branches.
        schema.Type = null;
    }

}

/// <summary>
/// Adds to the document every type a <c>discriminator</c> maps to but no operation of this service returns directly,
/// so that the mapping never points at a schema the document lacks.
/// </summary>
/// <remarks>
/// The AI service, for one, returns lists of <c>FileEntryBaseDto</c> but no <c>FileDto</c> of its own. The schemas are
/// generated here, after every operation, because the base is complete by now; <see cref="DerivedSchemaFilter"/> only
/// records which type stands behind each mapped schema id.
/// </remarks>
public class DiscriminatorTargetsDocumentFilter : IDocumentFilter
{
    internal static readonly ConcurrentDictionary<string, Type> MappedTypes = new();

    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        var schemas = swaggerDoc.Components?.Schemas;

        if (schemas == null)
        {
            return;
        }

        var targets = schemas.Values
            .Select(s => s.Discriminator?.Mapping)
            .Where(m => m != null)
            .SelectMany(m => m.Values)
            .Select(r => r.Reference.Id)
            .Where(id => !schemas.ContainsKey(id))
            .Distinct()
            .ToList();

        foreach (var id in targets)
        {
            if (MappedTypes.TryGetValue(id, out var type))
            {
                context.SchemaGenerator.GenerateSchema(type, context.SchemaRepository);
            }
        }

        foreach (var (id, schema) in context.SchemaRepository.Schemas)
        {
            schemas.TryAdd(id, schema);
        }
    }
}

public class LowercaseDocumentFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        var paths = new OpenApiPaths();
        foreach (var (key, value) in swaggerDoc.Paths)
        {
            var segments = key.Split('/');

            for (var i = 0; i < segments.Length; i++)
            {
                if (!segments[i].StartsWith('{') && !segments[i].EndsWith("}"))
                {
                    segments[i] = segments[i].ToLowerInvariant();
                }
            }

            var lowerCaseKey = string.Join("/", segments);
            paths.Add(lowerCaseKey, value);
        }

        swaggerDoc.Paths = paths;
    }
}

public class TagDescriptionsDocumentFilter : IDocumentFilter
{
    // openapi-tags-alphabetical checks the order of the global tags with javascript's String.localeCompare, i.e.
    // ICU collation - so the comparison here is culture-aware, not ordinal: ordinal would sort "Settings / SSO"
    // before "Settings / Security", and the rule would still fire. InvariantCulture
    // was verified to produce the same order as localeCompare on the tag sets of all four documents.
    // A sorted set rather than a one-off sort of the sequence, so a tag added to _tagDescriptions later cannot
    // bring the finding back.
    private static readonly IComparer<string> _tagNameComparer =
        Comparer<string>.Create((x, y) => string.Compare(x, y, StringComparison.InvariantCulture));

    // The same rule lifted to the tag object. One comparison for both the global tags and the nested
    // x-tagGroups lists below, so the two orders cannot drift apart.
    private static readonly IComparer<OpenApiTag> _tagComparer =
        Comparer<OpenApiTag>.Create((x, y) => _tagNameComparer.Compare(x.Name, y.Name));

    private readonly Dictionary<string, string> _tagDescriptions = new()
    {
        { "People", "Operations for working with people" },
        { "Portal", "Operations for working with portal" },
        { "Settings", "Operations for working with settings" },
        { "Backup", "Operations for working with backup" },
        { "Docs", "Operations carried out by the document service on behalf of the portal." },
        { "Files / Files", "Operations for working with files." },
        { "Files / Folders", "Operations for working with folders." },
        { "Files / Metadata", "Operations for working with metadata templates and the metadata of files and folders." },
        { "Files / Operations", "Operations for performing actions on files and folders." },
        { "Files / Quota", "Operations for working with room quota limit." },
        { "Rooms", "Operations for working with rooms." },
        { "Rooms / Groups", "Operations for managing groups within rooms." },
        { "Files / Settings", "Operations for working with file settings." },
        { "Files / Third-party integration", "Operations for working with third-party integrations." },
        { "Files / Sharing", "Operations for working with sharing."},
        { "Rooms / Privacy room", "Operations for working with private rooms and their encryption keys." },
        { "Group", "Operations for working with groups." },
        { "Group / Rooms", "Operations for getting groups with access rights to a room." },
        { "Group / Search", "Operations for searching groups." },
        { "People / Contacts", "Operations for working with user contacts." },
        { "People / Email", "Operations for working with user email addresses." },
        { "People / Password", "Operations for working with user passwords." },
        { "People / Photos", "Operations for working with user photos." },
        { "People / Profiles", "Operations  for working with user profiles." },
        { "People / Quota", "Operations for working with user quotas." },
        { "People / Search", "Operations for searching users." },
        { "People / Theme", "Operations for working with portal theme." },
        { "People / Third-party accounts", "Operations for working with third-party accounts." },
        { "People / User data", "Operations for working with user data." },
        { "People / User status", "Operations for working with user status." },
        { "People / User type", "Operations for working with user types." },
        { "People / Guests", "Operations for workig with guests" },
        { "Authentication", "Operations for authenticating users." },
        { "Capabilities", "Operations for getting information about portal capabilities." },
        { "Apps", "Operations for working with portal applications." },
        { "Migration", "Operations for performing migration." },
        { "ThirdParty", "Operations for working with third-party." },
        { "Portal / Quota", "Operations for getting information about portal quota." },
        { "Portal / Settings", "Operations for getting information about portal settings." },
        { "Portal / Users", "Operations for getting information about portal users." },
        { "Portal / Payment", "Operations for getting information about payment."},
        { "Portal / Guests", "Operations for managing guest users in the portal." },
        { "Security / Active connections", "Operations for working with active connections." },
        { "Security / Audit trail data", "Operations for working with audit trail data." },
        { "Security / CSP", "Operations for working with CSP." },
        { "Security / OAuth2", "Operations for working with OAuth2." },
        { "Security / Firebase", "Operations for working with Firebase." },
        { "Security / Login history", "Operations for getting login history." },
        { "Security / SMTP settings", "Operations for working with SMTP settings." },
        { "Settings / Authorization", "Operations for working with authorization settings." },
        { "Security / Access to DevTools", "Operations for working with acess to devtools."},
        { "Security / Banners visibility", "Operations for managing visibility of security banners." },
        { "Settings / Common settings", "Operations for working with common settings." },
        { "Settings / Cookies", "Operations for working with cookies settings." },
        { "Settings / Custom Navigation", "Operations for working with custom navigation settings." },
        { "Settings / DocsCloud", "Operations for working with DocsCloud settings." },
        { "Settings / Encryption", "Operations for working with encryption settings." },
        { "Settings / Greeting settings", "Operations for working with greeting settings." },
        { "Settings / IP restrictions", "Operations for working with IP restriction settings." },
        { "Settings / License", "Operations for working with license settings." },
        { "Settings / Login settings", "Operations for working with login settings." },
        { "Settings / Messages", "Operations for working with message settings." },
        { "Settings / Notifications", "Operations for working with notification settings." },
        { "Settings / Owner", "Operations for working with owner settings." },
        { "Settings / Quota", "Operations for working with quota settings." },
        { "Settings / Rebranding", "Operations for working with rebranding settings." },
        { "Settings / Security", "Operations for working with security settings." },
        { "Settings / SSO", "Operations for working with SSO settings." },
        { "Settings / Statistics", "Operations for working with statistics settings." },
        { "Settings / Storage", "Operations for working with storage settings." },
        { "Settings / Team templates", "Operations for working with team template settings." },
        { "Settings / TFA settings", "Operations for working with TFA settings." },
        { "Settings / Tips", "Operations for working with tip settings." },
        { "Settings / Webhooks", "Operations for working with webhook settings." },
        { "Settings / Webplugins", "Operations for working with webplugin settings." },
        { "Settings / Access to DevTools", "Operations for working with acess to devtools." },
        { "Settings / Versions", "Operations for working with versions settings." },
        { "Settings / LDAP", "Operations for working with LDAP settings." },
        { "Settings / Banners visibility", "Operations for managing visibility of settings banners." },
        { "Settings / Telegram", "Operations for managing Telegram integration." },
        { "Api keys", "Operations for working with api keys." },
        { "API System / Portal", "Operations of the system API for working with portals." },
        { "API System / Settings", "Operations of the system API for working with the settings of a portal." },
        { "AI / Agents", "Operations for working with AI agents." },
        { "AI / Chat", "Operations for working with AI chat." },
        { "AI / Messages", "Operations for working with AI messages." },
        { "AI / Providers", "Operations for working with AI providers." },
        { "AI / Settings", "Operations for working with AI settings." },
        { "AI / MCP", "Operations for working with MCP servers." },
        { "AI / Vectorization", "Operations for working with vectorization." }
    };

    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        var customTags = new HashSet<string>();

        foreach (var path in swaggerDoc.Paths)
        {
            foreach (var operation in path.Value.Operations)
            {
                foreach (var tag in operation.Value.Tags)
                {
                    customTags.Add(tag.Name);
                }
            }
        }

        swaggerDoc.Tags = new SortedSet<OpenApiTag>(customTags
            .Where(tag => _tagDescriptions.ContainsKey(tag))
            .Select(tag =>
            {
                var tagParts = tag.Split(" / ");
                var displayName = tagParts.Length > 1 ? tagParts[1] : tagParts[0];

                var openApiTag = new OpenApiTag
                {
                    Name = tag,
                    Description = _tagDescriptions[tag]
                };
                openApiTag.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                openApiTag.Extensions.Add("x-displayName", new JsonNodeExtension(displayName));

                return openApiTag;
            }), _tagComparer);

        // Both levels ordered with the same _tagNameComparer as the global tags above: the grouping source is a
        // HashSet, so the nested lists used to come out in path traversal order while tags next to them were sorted.
        // The group order was alphabetical only by accident of that traversal - sorting it makes it a guarantee.
        var groups = customTags
            .Where(tag => _tagDescriptions.ContainsKey(tag))
            .GroupBy(tag => tag.Split(" / ")[0])
            .OrderBy(group => group.Key, _tagNameComparer)
            .Select(group => (Name: group.Key, Tags: group.OrderBy(tag => tag, _tagNameComparer)));

        var tagGroups = new JsonArray();
        foreach (var group in groups)
        {
            var groupObject = new JsonObject();
            var tagsArray = new JsonArray();

            foreach (var tag in group.Tags)
            {
                tagsArray.Add(tag);
            }

            groupObject["name"] = group.Name;
            groupObject["tags"] = tagsArray;
            tagGroups.Add(groupObject);
        }

        swaggerDoc.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        swaggerDoc.Extensions["x-tagGroups"] = new JsonNodeExtension(tagGroups);
    }
}

/// <summary>
/// Turns the <c>example</c> that Swashbuckle fills in from the <c>&lt;example&gt;</c> xml docs into the JSON Schema
/// <c>examples</c> array, which is what openapi 3.1 expects - <c>example</c> is deprecated there. A document filter
/// rather than a schema filter on purpose: schema filters only see schemas generated from a type, and would miss the
/// ones other filters assemble by hand, such as the rate limit response headers.
/// </summary>
public class OpenApi31SchemaDocumentFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);

        foreach (var schema in swaggerDoc.Components?.Schemas?.Values ?? [])
        {
            Visit(schema, visited);
        }

        foreach (var header in swaggerDoc.Components?.Headers?.Values ?? [])
        {
            Visit(header.Schema, visited);
        }

        foreach (var parameter in swaggerDoc.Components?.Parameters?.Values ?? [])
        {
            Visit(parameter.Schema, visited);
        }

        foreach (var path in swaggerDoc.Paths.Values)
        {
            foreach (var parameter in path.Parameters ?? [])
            {
                Visit(parameter.Schema, visited);
            }

            foreach (var operation in path.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>())
            {
                VisitOperation(operation, visited);
            }
        }
    }

    private static void VisitOperation(OpenApiOperation operation, HashSet<object> visited)
    {
        foreach (var parameter in operation.Parameters ?? [])
        {
            Visit(parameter.Schema, visited);
        }

        foreach (var mediaType in operation.RequestBody?.Content?.Values ?? [])
        {
            Visit(mediaType.Schema, visited);
        }

        foreach (var response in operation.Responses?.Values ?? Enumerable.Empty<IOpenApiResponse>())
        {
            foreach (var mediaType in response.Content?.Values ?? [])
            {
                Visit(mediaType.Schema, visited);
            }

            foreach (var header in response.Headers?.Values ?? [])
            {
                Visit(header.Schema, visited);
            }
        }
    }

    private static void Visit(IOpenApiSchema schema, HashSet<object> visited)
    {
        // References are reached through the component they point at, so following them would only risk cycles.
        if (schema is not OpenApiSchema concrete || !visited.Add(concrete))
        {
            return;
        }

        Rewrite(concrete);

        Visit(concrete.Items, visited);
        Visit(concrete.Not, visited);
        Visit(concrete.AdditionalProperties, visited);

        foreach (var child in concrete.Properties?.Values ?? [])
        {
            Visit(child, visited);
        }

        foreach (var child in (concrete.AllOf ?? []).Concat(concrete.AnyOf ?? []).Concat(concrete.OneOf ?? []))
        {
            Visit(child, visited);
        }
    }

    private static void Rewrite(OpenApiSchema schema)
    {
        // Swashbuckle and the OpenAPI reader still populate the singular (obsolete) "example"
        // keyword; this filter is the place that normalises it to the JSON Schema "examples"
        // array, so reading and clearing the obsolete member here is intentional.
#pragma warning disable CS0618 // Type or member is obsolete
        if (schema.Example != null)
        {
            schema.Examples = [schema.Example];
            schema.Example = null;
        }
#pragma warning restore CS0618
    }
}
