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

/// <summary>A best-effort event does not hold its request for as long as the bus does not answer.</summary>
public class EventBusBestEffortTests
{
    private sealed class Bus(Task published) : IEventBus
    {
        public Task PublishAsync(IntegrationEvent @event) => published;

        public Task SubscribeAsync<T, TH>() where T : IntegrationEvent where TH : IIntegrationEventHandler<T> => throw new NotSupportedException();

        public void Unsubscribe<T, TH>() where TH : IIntegrationEventHandler<T> where T : IntegrationEvent => throw new NotSupportedException();
    }

    private static readonly AdminDemotedIntegrationEvent _event = new(Guid.NewGuid(), 1);

    [Fact]
    public async Task ABusThatDoesNotAnswer_IsWaitedForUpToTheLimit()
    {
        var bus = new Bus(new TaskCompletionSource().Task);

        var publish = bus.PublishBestEffortAsync(_event);

        var finished = await Task.WhenAny(publish, Task.Delay(EventBusExtensions.BestEffortLimit + TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        finished.Should().BeSameAs(publish, "the request goes on without the bus");
        await publish.Awaiting(p => p).Should().ThrowAsync<TimeoutException>();
    }

    [Fact]
    public async Task AFailureOfTheBus_ReachesTheCaller()
    {
        var bus = new Bus(Task.FromException(new InvalidOperationException("bus")));

        await bus.Awaiting(b => b.PublishBestEffortAsync(_event)).Should().ThrowAsync<InvalidOperationException>().WithMessage("bus");
    }
}
