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

namespace ASC.Web.Studio.Socket;

/// <summary>
/// Passes the broadcasts of this hub (the events a client relays to its room) to the hubs of the other processes, and
/// theirs to this one, through <see cref="SocketCluster"/>: the same channel that carries the server events, so it
/// works with whatever transport the cache invalidation is configured with. Each hub delivers to its own sockets at
/// once and publishes for the others, one broadcast after another, from a queue with a limit: a client causes them at will.
/// </summary>
public sealed class ClusterSocketBackplane(SocketCluster cluster, ILogger logger) : ISocketBackplane
{
    private readonly SocketPublishQueue<SocketBroadcast> _unpublished =
        new(broadcast => cluster.PublishBroadcastAsync(broadcast.Room, broadcast.EventArray, broadcast.ExceptSocketId), logger);

    public void Publish(SocketBroadcast broadcast) => _unpublished.Add(broadcast);

    /// <summary>
    /// Starts the exchange until <paramref name="stopped"/>: the broadcasts of the other processes go to the sockets of
    /// this one, and its own are published.
    /// </summary>
    public void Start(SocketRouter router, CancellationToken stopped)
    {
        cluster.SubscribeBroadcasts(item => router.Deliver(new SocketBroadcast(item.Room, item.EventArray ?? "", item.Except)), stopped);
        _ = _unpublished.RunAsync(stopped);
    }
}
