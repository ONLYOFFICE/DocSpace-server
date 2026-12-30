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

namespace ASC.Monolith;

public static class MonolithConfiguration
{
    /// <summary>
    /// The configuration files of every service, then the environment variables and the command line. The files of
    /// ASC.ApiSystem override the others, so only the whole Monolith, which runs its controllers, reads them.
    /// </summary>
    public static ConfigurationManager AddMonolithConfiguration(this ConfigurationManager configuration, IHostEnvironment environment, string[] args)
    {
        configuration
            .AddDefaultConfiguration(environment)
            .AddFilesConfiguration(environment)
            .AddFilesServiceConfiguration(environment)
            .AddBackupConfiguration(environment)
            .AddBackupWorkerConfiguration(environment)
            .AddNotifyConfiguration(environment)
            .AddStudioNotifyConfiguration(environment)
            .AddWebStudioConfiguration()
            .AddTelegramConfiguration(environment);

        // The role comes from any of the files above, an environment variable or the command line. Decided before the files of
        // ASC.ApiSystem are added: removing a source reloads the others, and the document formats can be read only once.
        var known = new ConfigurationBuilder().AddConfiguration(configuration).AddEnvironmentVariables().AddCommandLine(args).Build();

        if (HostRoles.Read(known).IsWhole)
        {
            configuration.AddApiSystemConfiguration(environment);
        }

        configuration
            .AddAiConfiguration(environment)
            .AddAiServiceConfiguration(environment)
            .AddEnvironmentVariables()
            .AddCommandLine(args);

        return configuration;
    }
}
