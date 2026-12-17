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
/// Which error responses <see cref="ErrorResponseFilter"/> adds to an operation. It declares no 500 of its own: an
/// operation has a 500 only when its action declares one, and the filter keeps that one's text. The generic 400, 502
/// and 503 stay.
/// </summary>
public class ErrorResponseFilterTests
{
    [Fact]
    public void Filter_AddsNo500ToAnOperationThatDeclaresNone()
    {
        var operation = Apply(declared500: null);

        operation.Responses!.Should().NotContainKey("500");
    }

    [Fact]
    public void Filter_KeepsTheTextOfADeclared500()
    {
        var operation = Apply(declared500: "The settings could not be saved.");

        operation.Responses!["500"].Description.Should().Be("The settings could not be saved.");
    }

    [Fact]
    public void Filter_StillAddsTheGeneric400_502And503()
    {
        var operation = Apply(declared500: null);

        operation.Responses!.Keys.Should().Contain(["400", "502", "503"]);
    }

    // Runs the filter on a document of one GET operation with a path parameter and a 200 response, plus a 500 with the
    // given text when one is passed, and returns the operation afterwards.
    private static OpenApiOperation Apply(string? declared500)
    {
        var operation = new OpenApiOperation
        {
            Parameters = [new OpenApiParameter { Name = "id", In = ParameterLocation.Path }],
            Responses = new OpenApiResponses { ["200"] = new OpenApiResponse { Description = "OK" } }
        };
        if (declared500 != null)
        {
            operation.Responses["500"] = new OpenApiResponse { Description = declared500 };
        }

        var document = new Microsoft.OpenApi.OpenApiDocument
        {
            Paths = new OpenApiPaths
            {
                ["/probe/{id}"] = new OpenApiPathItem { Operations = new Dictionary<HttpMethod, OpenApiOperation> { [HttpMethod.Get] = operation } }
            }
        };

        new ErrorResponseFilter().Apply(document, null!);

        return operation;
    }
}
