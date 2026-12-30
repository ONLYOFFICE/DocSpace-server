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
/// Which of the configuration files wins in ASC.Monolith. The Docker entrypoint sets the values of the installation in
/// appsettings.json, while apisystem.json keeps the defaults of the ASC.ApiSystem service.
/// </summary>
public sealed class MonolithConfigurationTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("monolith-configuration").FullName;

    public MonolithConfigurationTests()
    {
        foreach (var file in (string[])["storage", "externalresources", "notify", "backup", "elastic", "appsettings.services"])
        {
            Write(file, "{}");
        }

        Write("appsettings", """{ "core": { "notify": { "postman": "services" }, "machinekey": "installation" } }""");

        // Read into a stream source, which can be loaded only once
        Directory.CreateDirectory(Path.Combine(_folder, "document-formats"));
        Write("document-formats/onlyoffice-docs-formats", """[{ "name": "docx" }]""");

        Write("apisystem", """{ "core": { "notify": { "postman": "log" }, "machinekey": "default" } }""");
    }

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    [Theory]
    [InlineData(HostRoles.Worker)]
    [InlineData(HostRoles.Api)]
    public void AddMonolithConfiguration_HostWithARole_DoesNotReadTheFileOfApiSystem(string role)
    {
        using var configuration = Read(role);

        configuration["core:notify:postman"].Should().Be("services");
        configuration["core:machinekey"].Should().Be("installation");
        configuration["FileFormats:0:Name"].Should().Be("docx");
    }

    [Fact]
    public void AddMonolithConfiguration_WholeHost_RunsApiSystemTooAndReadsItsFile()
    {
        using var configuration = Read("");

        configuration["core:machinekey"].Should().Be("default");
    }

    private ConfigurationManager Read(string role)
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection([new("pathToConf", _folder)]);

        return configuration.AddMonolithConfiguration(
            new HostingEnvironment { EnvironmentName = "unit", ContentRootPath = _folder },
            [$"--{HostRoles.ConfigurationKey}={role}"]);
    }

    private void Write(string file, string content)
    {
        File.WriteAllText(Path.Combine(_folder, file + ".json"), content);
    }
}
