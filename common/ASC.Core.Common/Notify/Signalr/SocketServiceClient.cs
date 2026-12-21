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

namespace ASC.Core.Notify.Socket;

/// <summary>
/// Queues socket events for <see cref="SocketService"/>. The caller awaits only the queueing: a slow or failing
/// delivery never holds or fails the action that caused the event.
/// </summary>
[Scope]
public class SocketServiceClient(TenantManager tenantManager, ChannelWriter<SocketData> channelWriter)
{
    protected readonly TenantManager _tenantManager = tenantManager;

    private static readonly JsonSerializerOptions _options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    protected virtual string Hub => "default";

    /// <summary>Queues the event: the method of the socket hub and its body, written as JSON.</summary>
    protected async Task MakeRequest(string method, object data)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(data, _options);

        if (await channelWriter.WaitToWriteAsync())
        {
            await channelWriter.WriteAsync(new SocketData(Hub, method, body));
        }
    }
}

/// <summary>
/// Sends the queued socket events to every process that serves sockets. A process that serves them itself
/// (<see cref="ILocalSocketHub"/>: Web.Studio, the monolith) hands the event to its hub first; then the event is
/// published through <see cref="SocketCluster"/>, and each other process with a hub hands it to its own. The hub of this
/// process gets the events in the order they were queued, whatever portal they belong to. The publishing has a queue of its
/// own (<see cref="SocketPublishQueue{T}"/>), so a slow or dead transport never delays the hub of this process.
/// </summary>
[Singleton]
public class SocketService(
    ILogger<SocketServiceClient> logger,
    ChannelReader<SocketData> channelReader,
    SocketCluster cluster,
    IServiceProvider serviceProvider
) : BackgroundService
{
    private readonly SocketPublishQueue<SocketData> _unpublished = new(data => cluster.PublishEventAsync(data.Hub, data.Method, data.Body), logger);

    // Events come by the hundred: a failure that repeats on each is logged once a minute, and a method the hub does not serve
    // once a minute per method (the integration tests read these lines, SocketHubRefusals). The methods are the names in the
    // code of the services, so the throttles are as few.
    private readonly WarningThrottle _dispatchThrottle = new();
    private readonly ConcurrentDictionary<string, WarningThrottle> _unknownMethodThrottles = new(StringComparer.Ordinal);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var localHub = serviceProvider.GetService<ILocalSocketHub>();
        if (localHub is not null)
        {
            cluster.SubscribeEvents(item => Dispatch(localHub, item.Hub, item.Method, item.Body), stoppingToken);
        }
        else if (!cluster.ReachesOtherProcesses)
        {
            logger.WarningSocketEventsReachNoHub();
        }

        var publishing = _unpublished.RunAsync(stoppingToken);

        await foreach (var socketData in channelReader.ReadAllAsync(stoppingToken))
        {
            if (localHub is not null)
            {
                Dispatch(localHub, socketData.Hub, socketData.Method, socketData.Body);
            }

            _unpublished.Add(socketData);
        }

        _unpublished.Complete();
        await publishing;
    }

    private void Dispatch(ILocalSocketHub localHub, string hub, string method, byte[] body)
    {
        try
        {
            if (!localHub.Dispatch(hub, method, body) && _unknownMethodThrottles.GetOrAdd($"{hub}/{method}", _ => new WarningThrottle()).ShouldLog())
            {
                logger.WarningUnknownSocketMethod(hub, method);
            }
        }
        catch (Exception e)
        {
            if (_dispatchThrottle.ShouldLog())
            {
                logger.ErrorSocketDispatch(hub, method, e);
            }
        }
    }
}

/// <summary>A socket event waiting to be sent: the hub method and its JSON body.</summary>
public record SocketData(string Hub, string Method, byte[] Body);
