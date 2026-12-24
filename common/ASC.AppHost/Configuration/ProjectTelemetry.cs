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

namespace ASC.AppHost.Configuration;

/// <summary>Telemetry settings of the resources Aspire starts with <c>dotnet run</c>.</summary>
public static class ProjectTelemetry
{
    private static readonly string[] _dashboardEndpoints =
    [
        "DOTNET_DASHBOARD_OTLP_ENDPOINT_URL",
        "ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL",
        "OtlpEndpoint"
    ];

    /// <summary>
    /// Keeps <c>dotnet run</c> from outliving the project it runs. The CLI reads the <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>
    /// meant for the project and sends its own telemetry there on exit; with nobody listening it waits 10 seconds (seen
    /// with SDK 11.0.101: 10.5 s instead of 0.5 s). Every service waits for the migration runner to exit, and the stack
    /// waits for every service to stop. The variable concerns the CLI alone, the project's telemetry stays.
    /// </summary>
    public static IResourceBuilder<ProjectResource> WithoutCliTelemetry(this IResourceBuilder<ProjectResource> project)
    {
        return project.WithEnvironment("DOTNET_CLI_TELEMETRY_OPTOUT", "1");
    }

    /// <summary>
    /// Takes the OTLP endpoint away from a project of a stack that has no dashboard, as in the tests, so it does not
    /// collect and retry telemetry for an address nobody listens on. The file exporter has an endpoint of its own.
    /// </summary>
    public static IResourceBuilder<ProjectResource> WithoutUnreachableOtlp(this IResourceBuilder<ProjectResource> project)
    {
        // read when the resource starts: the test fixture blanks the addresses after the graph is built
        return project.WithEnvironment(context =>
        {
            var configuration = project.ApplicationBuilder.Configuration;

            if (_dashboardEndpoints.All(key => string.IsNullOrWhiteSpace(configuration[key])))
            {
                context.EnvironmentVariables.Remove("OTEL_EXPORTER_OTLP_ENDPOINT");
            }
        });
    }
}
