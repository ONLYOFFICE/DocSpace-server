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
/// Keeps the document of this service to one operation per route a client calls, with the bodies the service sends.
/// Runs after the host's filters (Startup adds it after the base services).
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
