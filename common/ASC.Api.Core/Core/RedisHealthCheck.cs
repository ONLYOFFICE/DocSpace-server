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

namespace ASC.Api.Core.Core;

/// <summary>
/// Pings Redis with ordinary commands only, so the check also passes on a Redis Cluster. The check of
/// AspNetCore.HealthChecks.Redis sends CLUSTER INFO to a cluster node, and StackExchange.Redis 3 refuses it
/// as an admin command unless AllowAdmin is set: every service then reported itself unhealthy and was never
/// taken into service. A cluster that cannot serve its slots is caught by a keyed read instead of cluster_state,
/// which also needs CLUSTER INFO.
/// </summary>
public class RedisHealthCheck : IHealthCheck
{
    private readonly Func<IConnectionMultiplexer> _connectionFactory;

    public RedisHealthCheck(IConnectionMultiplexer connection)
    {
        _connectionFactory = () => connection;
    }

    /// <summary>
    /// The connection is asked for inside the check, so a connection that cannot be had (Redis was down at start and
    /// none was registered) gives the failure status, not an exception, as with AspNetCore.HealthChecks.Redis before.
    /// </summary>
    public RedisHealthCheck(Func<IConnectionMultiplexer> connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var connection = _connectionFactory();
            var database = connection.GetDatabase();
            await database.PingAsync();

            // a node answers PING even while its cluster is down; a keyed command is refused with CLUSTERDOWN then
            // (cluster_state:fail, with the default cluster-require-full-coverage) and needs no admin mode
            await database.KeyExistsAsync("health:redis");

            // the configured hosts only, as before: a lost replica or a node found by discovery does not fail every service
            foreach (var endPoint in connection.GetEndPoints(configuredOnly: true))
            {
                await connection.GetServer(endPoint).PingAsync();
            }

            return HealthCheckResult.Healthy();
        }
        catch (Exception exception)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, exception: exception);
        }
    }
}
