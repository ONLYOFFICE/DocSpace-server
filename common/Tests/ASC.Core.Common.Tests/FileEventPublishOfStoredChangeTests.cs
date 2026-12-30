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
/// The publish of an event that follows a stored change of a file (<c>FileDao.TryPublishAsync</c>): whatever the bus
/// throws comes back as the failure to log, so the method that has committed the change does not fail on it.
/// </summary>
public class FileEventPublishOfStoredChangeTests
{
    private static FileIndexIntegrationEvent SomeEvent()
    {
        return new FileIndexIntegrationEvent(Guid.NewGuid(), 1) { FileId = 7, Action = FileIndexAction.UpdateFolders };
    }

    [Fact]
    public async Task TryPublish_TheBusTakesTheEvent_ReturnsNoFailure()
    {
        var bus = new ScriptedEventBus(null);

        var failure = await FileDao.TryPublishAsync(bus, SomeEvent());

        failure.Should().BeNull();
        bus.Published.Should().Be(1);
    }

    [Fact]
    public async Task TryPublish_TheBusThrows_ReturnsThatFailure()
    {
        var thrown = new InvalidOperationException("the broker is not reachable");

        var failure = await FileDao.TryPublishAsync(new ScriptedEventBus(thrown), SomeEvent());

        failure.Should().BeSameAs(thrown);
    }

    /// <summary>
    /// The publish takes no token of the caller, so a cancellation is the bus's own: a wait of its own that ran out.
    /// Thrown on, it failed a move to the trash after its commit.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TryPublish_TheBusThrowsACancellationOfItsOwn_ReturnsItAsAFailure(bool asTaskCanceled)
    {
        Exception thrown = asTaskCanceled ? new TaskCanceledException("the answer of the broker did not come") : new OperationCanceledException("the answer of the broker did not come");

        var failure = await FileDao.TryPublishAsync(new ScriptedEventBus(thrown), SomeEvent());

        failure.Should().BeSameAs(thrown);
    }

    private sealed class ScriptedEventBus(Exception? toThrow) : IEventBus
    {
        public int Published { get; private set; }

        public Task PublishAsync(IntegrationEvent @event)
        {
            if (toThrow != null)
            {
                return Task.FromException(toThrow);
            }

            Published++;

            return Task.CompletedTask;
        }

        public Task SubscribeAsync<T, TH>()
            where T : IntegrationEvent
            where TH : ASC.EventBus.Abstractions.IIntegrationEventHandler<T>
        {
            return Task.CompletedTask;
        }

        public void Unsubscribe<T, TH>()
            where TH : ASC.EventBus.Abstractions.IIntegrationEventHandler<T>
            where T : IntegrationEvent
        {
        }
    }
}
