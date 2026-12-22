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
/// The in-process event bus has no broker to hand a rejected event back to: an event a handler rejects (its queue is
/// busy) is delivered to that handler once more, marked as redelivered, where it used to be dropped with the
/// operation it starts.
/// </summary>
public sealed class EventBusInMemoryRejectedEventTests
{
    [Fact]
    public async Task PublishAsync_HandlerTakesTheEvent_DeliversItOnce()
    {
        var (bus, deliveries) = await CreateBus<TakingHandler>();

        await bus.PublishAsync(new TestEvent());

        deliveries.Of<TakingHandler>().Should().Equal(false);
    }

    [Fact]
    public async Task PublishAsync_HandlerRejectsTheEvent_DeliversItAgainMarkedAsRedelivered()
    {
        var (bus, deliveries) = await CreateBus<BusyHandler>();

        await bus.PublishAsync(new TestEvent());

        deliveries.Of<BusyHandler>().Should().Equal(false, true);
    }

    [Fact]
    public async Task PublishAsync_HandlerRejectsTheRedeliveredEventToo_DropsItAfterTheSecondDelivery()
    {
        var (bus, deliveries) = await CreateBus<RejectingHandler>();

        var publish = () => bus.PublishAsync(new TestEvent());

        await publish.Should().NotThrowAsync();
        deliveries.Of<RejectingHandler>().Should().Equal(false, true);
    }

    [Fact]
    public async Task PublishAsync_OneHandlerRejects_TheOtherSubscriberAndThePublisherSeeTheEventAsPublished()
    {
        var (bus, deliveries) = await CreateBus<BusyHandler>();
        await bus.SubscribeAsync<TestEvent, TakingHandler>();
        var published = new TestEvent();

        await bus.PublishAsync(published);

        deliveries.Of<BusyHandler>().Should().Equal(false, true);
        deliveries.Of<TakingHandler>().Should().Equal(false);
        published.Redelivered.Should().BeFalse();
    }

    private static async Task<(ASC.EventBus.InMemory.EventBusInMemory Bus, Deliveries Deliveries)> CreateBus<THandler>()
        where THandler : ASC.EventBus.Abstractions.IIntegrationEventHandler<TestEvent>
    {
        var deliveries = new Deliveries();
        var services = new ServiceCollection()
            .AddSingleton(deliveries)
            .AddScoped<TakingHandler>()
            .AddScoped<BusyHandler>()
            .AddScoped<RejectingHandler>()
            .BuildServiceProvider();
        var bus = new ASC.EventBus.InMemory.EventBusInMemory(
            new ASC.EventBus.InMemoryEventBusSubscriptionsManager(),
            services,
            NullLogger<ASC.EventBus.InMemory.EventBusInMemory>.Instance);

        await bus.SubscribeAsync<TestEvent, THandler>();

        return (bus, deliveries);
    }

    [ProtoBuf.ProtoContract]
    public sealed record TestEvent() : ASC.EventBus.Events.IntegrationEvent(Guid.NewGuid(), 1);

    /// <summary>
    /// The value of <see cref="ASC.EventBus.Events.IntegrationEvent.Redelivered"/> at each delivery, per handler.
    /// </summary>
    public sealed class Deliveries
    {
        private readonly List<(Type Handler, bool Redelivered)> _seen = [];

        public void Add(object handler, TestEvent @event)
        {
            _seen.Add((handler.GetType(), @event.Redelivered));
        }

        public IEnumerable<bool> Of<THandler>()
        {
            return _seen.Where(d => d.Handler == typeof(THandler)).Select(d => d.Redelivered);
        }
    }

    public sealed class TakingHandler(Deliveries deliveries) : ASC.EventBus.Abstractions.IIntegrationEventHandler<TestEvent>
    {
        public Task Handle(TestEvent @event)
        {
            deliveries.Add(this, @event);

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// What the handlers of the file operations do while their queue is busy: reject, unless the event is redelivered.
    /// </summary>
    public sealed class BusyHandler(Deliveries deliveries) : ASC.EventBus.Abstractions.IIntegrationEventHandler<TestEvent>
    {
        public async Task Handle(TestEvent @event)
        {
            deliveries.Add(this, @event);
            await Task.Yield();

            if (!@event.Redelivered)
            {
                throw new ASC.EventBus.Exceptions.IntegrationEventRejectExeption(@event.Id);
            }
        }
    }

    /// <summary>
    /// Rejects every delivery, and before its first await: the bus sees the rejection itself, not a wrapper of it.
    /// </summary>
    public sealed class RejectingHandler(Deliveries deliveries) : ASC.EventBus.Abstractions.IIntegrationEventHandler<TestEvent>
    {
        public Task Handle(TestEvent @event)
        {
            deliveries.Add(this, @event);

            throw new ASC.EventBus.Exceptions.IntegrationEventRejectExeption(@event.Id);
        }
    }
}
