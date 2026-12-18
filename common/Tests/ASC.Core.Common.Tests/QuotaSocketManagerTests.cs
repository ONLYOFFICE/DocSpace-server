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
/// What the tariff events hand to the socket service. The tariff service sends them from inside its own read of the
/// tariff, under the lock of that read, and from background jobs with no current tenant: the events take the portal
/// they are given and read neither the tariff nor the current tenant.
/// </summary>
/// <remarks>
/// The tenant manager is absent, and the channel is the one the socket service reads, so the test sees the queued
/// event without a socket service running.
/// </remarks>
public sealed class QuotaSocketManagerTests
{
    [Fact]
    public async Task ChangeTariffAsync_GivenThePortal_QueuesTheEventForItsQuotaRoom()
    {
        var (manager, channel) = CreateManager();

        await manager.ChangeTariffAsync(5);

        channel.Reader.TryRead(out var queued).Should().BeTrue();
        $"{queued!.Hub}/{queued.Method}".Should().Be("files/change-tariff");
        Encoding.UTF8.GetString(queued.Body).Should().Be("""{"room":"5-quota"}""");
    }

    [Theory]
    [InlineData(1024L, """{"room":"7-quota","featureId":"total_size","value":1024}""")]
    [InlineData(true, """{"room":"7-quota","featureId":"total_size","value":true}""")]
    public async Task ChangeQuotaFeatureValueAsync_GivenThePortal_QueuesTheEventForItsQuotaRoom(object value, string body)
    {
        // The quota values of a tariff write go to the portal the write names, with no current tenant (a background
        // job has none). The tariff service hands the values over boxed, as objects.
        var (manager, channel) = CreateManager();

        await manager.ChangeQuotaFeatureValueAsync(7, "total_size", value);

        channel.Reader.TryRead(out var queued).Should().BeTrue();
        $"{queued!.Hub}/{queued.Method}".Should().Be("files/change-quota-feature-value");
        Encoding.UTF8.GetString(queued.Body).Should().Be(body);
    }

    /// <summary>
    /// A notifier with no current tenant: the tenant manager is absent.
    /// </summary>
    private static (QuotaSocketManager Manager, System.Threading.Channels.Channel<SocketData> Channel) CreateManager()
    {
        var channel = System.Threading.Channels.Channel.CreateUnbounded<SocketData>();
        var manager = new QuotaSocketManager(null!, channel.Writer);

        return (manager, channel);
    }
}
