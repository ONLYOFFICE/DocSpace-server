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

/// <summary>Keeps the document of this service to one operation per route a client calls.</summary>
public sealed class IdentityDocumentFilter : IDocumentFilter
{
    /// <summary>The routes nginx reaches after it strips <c>/oauth2</c>; clients call the long ones.</summary>
    internal static readonly string[] ShortRoutes = ["/api/2.0/clients", "/api/2.0/scopes"];

    private const string ApplicationRoutes = "/api/2.0/oauth2/";

    public void Apply(OpenApiDocument document, DocumentFilterContext context)
    {
        foreach (var path in document.Paths.Keys.Where(p => ShortRoutes.Any(r => p == r || p.StartsWith(r + "/", StringComparison.Ordinal))).ToList())
        {
            document.Paths.Remove(path);
        }

        foreach (var (path, item) in document.Paths)
        {
            if (path.StartsWith(ApplicationRoutes, StringComparison.Ordinal))
            {
                // The host adds a 401 to every operation that needs a caller; the signature scheme answers 403.
                foreach (var operation in item.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>())
                {
                    operation.Responses?.Remove("401");
                }
            }

            if (path == "/oauth2/userinfo" && item.Operations?.TryGetValue(HttpMethod.Post, out var post) == true)
            {
                post.OperationId = "postUserInfo";
            }
        }
    }
}
