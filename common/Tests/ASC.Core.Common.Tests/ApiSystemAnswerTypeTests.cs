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
/// The answers of the published actions of ASC.ApiSystem, by the 200 response each action declares. The SDKs
/// read an answer into that type, and the service also has the XML formatter, which must not take the answers over.
/// </summary>
public class ApiSystemAnswerTypeTests
{
    public static TheoryData<string, Type> Answers => new(
        new[] { typeof(PortalController), typeof(SettingsController) }
            .SelectMany(controller => controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(action => action.GetCustomAttribute<ApiExplorerSettingsAttribute>() is not { IgnoreApi: true })
            .SelectMany(action => action.GetCustomAttributes<SwaggerResponseAttribute>()
                .Where(response => response.StatusCode == StatusCodes.Status200OK)
                .Select(response => (action.Name, response.Type))));

    /// <summary>
    /// `IActionResult` or no type says nothing about the body, so an SDK would return an empty object.
    /// </summary>
    [Theory]
    [MemberData(nameof(Answers))]
    public void Action_Declares_TheApiModelItAnswersWith(string action, Type answer)
    {
        answer.Namespace.Should().Be("ASC.ApiSystem.Models", action);
    }

    /// <summary>
    /// The XML formatter of the framework skips a type without a parameterless constructor, so an answer of such a type
    /// is JSON even when the caller asks for XML. The registration answer has one and is outside of this.
    /// </summary>
    [Theory]
    [MemberData(nameof(Answers))]
    public void Answer_WithoutAParameterlessConstructor_IsJsonWhenTheCallerAsksForXml(string action, Type answer)
    {
        var expected = answer == typeof(PortalRegistrationResponseDto) ? typeof(XmlSerializerOutputFormatter) : typeof(SystemTextJsonOutputFormatter);

        SelectFormatter(answer, "application/xml").Should().BeOfType(expected, action);
        SelectFormatter(answer, "text/xml").Should().BeOfType(expected, action);
        SelectFormatter(answer, "image/png").Should().BeOfType<SystemTextJsonOutputFormatter>(action);
        SelectFormatter(answer, "application/json").Should().BeOfType<SystemTextJsonOutputFormatter>(action);
    }

    private static IOutputFormatter? SelectFormatter(Type answer, string accept)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        // the formatters of ASC.ApiSystem.Startup
        services.AddControllers().AddXmlSerializerFormatters();
        using var provider = services.BuildServiceProvider();

        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Headers.Accept = accept;

        // the formatter is chosen by the type; the object only has to exist, since a null answer has a formatter of its own
        var body = RuntimeHelpers.GetUninitializedObject(answer);

        return provider.GetRequiredService<OutputFormatterSelector>().SelectFormatter(
            new OutputFormatterWriteContext(context, (stream, encoding) => new StreamWriter(stream, encoding), answer, body), [], []);
    }
}
