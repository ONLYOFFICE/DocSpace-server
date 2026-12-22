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
/// A recovery call that hands something out answers only after its audit event is stored, and 500 with nothing handed
/// out when the event was not stored; the events of the recovery key are stored in the call.
/// </summary>
public class RecoveryAuditOrderTests
{
    private static readonly MessageAction[] _actionsOfTheKey =
    [
        MessageAction.RecoveryKeyCreated,
        MessageAction.RecoveryKeyReplaced,
        MessageAction.RecoveryKeyAdminsChanged,
        MessageAction.RecoveryKeyWrapsIssued,
        MessageAction.RecoveryKeyAccessRestored,
        MessageAction.RoomUserAddedByOrganization,
        MessageAction.RecoveryKeyRoomOwnerAssigned,
        MessageAction.RecoveryKeyHeadersRead,
        MessageAction.RecoveryKeyWrapsDeleted,
        MessageAction.RecoveryKeyVerified,
        MessageAction.RecoveryKeyRoomWrapsRead,
        MessageAction.RecoveryKeyPasswordRefused,
        MessageAction.RecoveryKeyDisabled,
        MessageAction.RecoveryKeyEnabled,
        MessageAction.RecoveryKeyDeleted,
        MessageAction.RecoveryKeyPhraseConfirmed,
        MessageAction.RecoveryKeyRoomWrapsStored,
        MessageAction.RecoveryKeyFormerWrapsDeleted
    ];

    [Fact]
    public async Task AnEventThatIsNotStored_HandsNothingOut()
    {
        List<int> wraps = [1, 2];
        List<int>? handedOut = null;

        var call = async () => handedOut = await RecoveryAudit.AfterStoredAsync(() => Task.FromResult<int?>(null), wraps);

        var refusal = (await call.Should().ThrowAsync<CustomHttpException>()).Which;
        refusal.StatusCode.Should().Be((int)HttpStatusCode.InternalServerError);
        handedOut.Should().BeNull();
    }

    [Theory]
    [InlineData(17)]
    [InlineData(0)]
    public async Task AStoredEvent_OrNothingToStore_GivesTheAnswer(int id)
    {
        List<int> wraps = [1, 2];

        (await RecoveryAudit.AfterStoredAsync(() => Task.FromResult<int?>(id), wraps)).Should().BeSameAs(wraps);
    }

    /// <summary>
    /// The action is one that goes to the queue, so the event bus shows what was sent and no database is needed; the id of
    /// a queued event is not known, so the answer is null in both cases.
    /// </summary>
    [Theory]
    [InlineData(MessageInitiator.AutoCleanUp)]
    [InlineData(null)]
    public async Task OutsideARequest_AnEventIsSentOnlyWithAnInitiator(MessageInitiator? initiator)
    {
        var bus = new EventBusStub();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["messaging:enabled"] = "true" }).Build();
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(7, "autotest"));
        var accessor = new HttpContextAccessor();
        var service = new MessageService(configuration, accessor,
            new MessageFactory(new AuthContext(accessor), tenantManager, NullLogger<MessageFactory>.Instance, accessor),
            new DbMessageSender(configuration, new MessagesRepository(null!, NullLogger<MessagesRepository>.Instance, null!, null!, bus, null!),
                new AuditLogSender(NullLoggerFactory.Instance, NullLogger<AuditLogSender>.Instance), NullLoggerFactory.Instance),
            new MessagePolicy(configuration), NullLogger<MessageService>.Instance);

        await service.SendStoredAsync(MessageAction.RecoveryKeyWrapsStored, MessageTarget.Create(Guid.NewGuid()), ["autotest"], initiator: initiator);

        bus.Sent.Select(m => (m.TenantId, m.Initiator)).Should().Equal(initiator == null ? [] : [(7, nameof(MessageInitiator.AutoCleanUp))]);
    }

    private sealed class EventBusStub : IEventBus
    {
        public List<EventMessage> Sent { get; } = [];

        public Task PublishAsync(IntegrationEvent @event)
        {
            Sent.Add(((EventDataIntegrationEvent)@event).RequestMessage);

            return Task.CompletedTask;
        }

        public Task SubscribeAsync<T, TH>() where T : IntegrationEvent where TH : IIntegrationEventHandler<T> => throw new NotSupportedException();
        public Task SubscribeDynamicAsync<TH>(string eventName) where TH : IDynamicIntegrationEventHandler => throw new NotSupportedException();
        public void UnsubscribeDynamic<TH>(string eventName) where TH : IDynamicIntegrationEventHandler => throw new NotSupportedException();
        public void Unsubscribe<T, TH>() where T : IntegrationEvent where TH : IIntegrationEventHandler<T> => throw new NotSupportedException();
    }

    [Fact]
    public void AnActionOfTheKey_IsStoredInTheCall()
    {
        _actionsOfTheKey.Where(action => !MessagesRepository.IsForceSave(new EventMessage { Action = action })).Should().BeEmpty();
        MessagesRepository.IsForceSave(new EventMessage { Action = MessageAction.RecoveryKeyWrapsStored }).Should().BeFalse(
            "the wraps stored by every upload stay on the queue");
    }
}
