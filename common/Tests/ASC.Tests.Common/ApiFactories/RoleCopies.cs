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

namespace ASC.Tests.Common.ApiFactories;

/// <summary>
/// Stands in for the balancer of a cluster: of the requests of one client to a role that runs in two copies
/// (<see cref="ServiceLogs.ClusterCopiesVariable"/>), every second one goes to the second copy, so what a test writes
/// through one copy it reads through the other.
/// </summary>
public sealed class RoleCopies(HttpMessageHandler inner, int port, int copyPort) : DelegatingHandler(inner)
{
    private int _requests;

    // The roles whose hosts the tests call over HTTP, by the port of the first copy.
    private static readonly (string Role, int Port)[] _httpRoles =
    [
        (AppHostConstants.ApiRole, AppHostConstants.WebApiPort),
        (AppHostConstants.FilesRole, AppHostConstants.FilesPort),
        (AppHostConstants.IdentityRole, AppHostConstants.IdentityPort)
    ];

    /// <summary>The handler itself when the service at <paramref name="baseAddress"/> runs in one copy.</summary>
    public static HttpMessageHandler Over(HttpMessageHandler handler, Uri baseAddress)
    {
        foreach (var (role, port) in _httpRoles)
        {
            if (ServiceLogs.CopiedRoles.Contains(role) && HostPorts.Of(port) == baseAddress.Port)
            {
                return new RoleCopies(handler, baseAddress.Port, HostPorts.Of(AppHostConstants.SecondCopyPort(port)));
            }
        }

        return handler;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // A request to another address, such as a link of an answer, goes where it points.
        if (request.RequestUri is { } uri && uri.Port == port && Interlocked.Increment(ref _requests) % 2 == 0)
        {
            request.RequestUri = new UriBuilder(uri) { Port = copyPort }.Uri;
        }

        return base.SendAsync(request, cancellationToken);
    }
}
