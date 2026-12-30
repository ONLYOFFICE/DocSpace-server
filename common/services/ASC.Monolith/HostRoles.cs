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

/// <summary>
/// The modules this process runs. <c>core:hosting:roles</c> names them by role, one or several, as a list or separated by
/// commas; without it the host runs everything, as a single-server installation does. Hosts with different roles need
/// Redis and a message broker in common.
/// </summary>
public sealed class HostRoles
{
    public const string ConfigurationKey = "core:hosting:roles";

    public const string Api = "api";
    public const string Files = "files";
    public const string Socket = "socket";
    public const string Identity = "identity";
    public const string Worker = "worker";
    public const string FilesWorker = "files-worker";
    public const string BackupWorker = "backup-worker";

    private static readonly string[] _known = [Api, Files, Socket, Identity, Worker, FilesWorker, BackupWorker];

    private readonly string[] _roles;

    private HostRoles(string[] roles)
    {
        _roles = roles;
        Modules = [.. HostModule.All.Where(module => IsWhole || roles.Contains(module.Role))];
        Name = IsWhole ? "Monolith" : $"Monolith.{string.Join('.', roles)}";
    }

    /// <summary>No role is named: the host runs every module.</summary>
    public bool IsWhole => _roles.Length == 0;

    /// <summary>The name of the host in the logs and in the connections to the broker.</summary>
    public string Name { get; }

    public IReadOnlyList<HostModule> Modules { get; }

    /// <summary>
    /// The largest request body the host takes on every path, in bytes; null leaves the limit of Kestrel. A module that needs
    /// more on one path raises it there, as the upload of a backup does.
    /// </summary>
    public long? MaxRequestBodySize => IsWhole ? WholeHostRequestBodySize : Modules.Max(module => module.MaxRequestBodySize);

    /// <summary>1 GB, the limit ASC.Monolith had before it had roles.</summary>
    public const long WholeHostRequestBodySize = 1024 * 1024 * 1024;

    /// <summary>The key is there and names no role: the host runs every module, which may be a mistake of the installation.</summary>
    public bool IsBlank { get; private init; }

    /// <summary>
    /// The queue of the host when <c>core:eventBus:subscriptionClientName</c> is not set. Two roles on one queue would take
    /// events from each other, and an event without a handler in the host that took it is rejected.
    /// </summary>
    public string DefaultQueueName => $"asc_event_bus_{string.Join('_', _roles).Replace('-', '_')}_queue";

    public bool Runs(string role) => IsWhole || _roles.Contains(role);

    /// <exception cref="InvalidOperationException">
    /// An unknown role. The host does not start: to run every module instead would double the jobs of the other hosts.
    /// </exception>
    public static HostRoles Read(IConfiguration configuration)
    {
        var section = configuration.GetSection(ConfigurationKey);

        var names = section.GetChildren().Select(child => child.Value).Prepend(section.Value)
            .SelectMany(value => (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(name => name.ToLowerInvariant())
            .ToHashSet();

        var unknown = names.Except(_known).ToList();

        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(
                $"Unknown role in {ConfigurationKey}: {string.Join(", ", unknown)}. Known roles: {string.Join(", ", _known)}.");
        }

        return new HostRoles([.. _known.Where(names.Contains)]) { IsBlank = section.Exists() && names.Count == 0 };
    }
}
