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

namespace ASC.Identity.Tests.Clients;

/// <summary>The audit message of a client action: whose it is, and that the action neither waits for the audit trail nor fails with it.</summary>
public class ClientAuditTests
{
    private static readonly SignatureCaller _caller = new(Guid.NewGuid(), "user", "user@example.com", 7, "https://portal.example.com", SignatureRole.User);
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The factory is built without a tenant manager and an account: the message of a signature's caller
    /// must not read either, the request belongs to no portal session.
    /// </summary>
    [Fact]
    public void Message_CarriesThePortalAndTheUserItIsGiven_AndTheRequestsAddressAgentAndPage()
    {
        var factory = new MessageFactory(null, null, NullLogger<MessageFactory>.Instance, null);
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        context.Request.Headers.UserAgent = "agent/1.0";
        context.Request.Headers.Referer = "https://portal.example.com/developer-tools";

        var message = factory.Create(
            context.Request,
            new MessageUserData(_caller.TenantId, _caller.UserId),
            MessageInitiator.IdentityService.ToStringFast(),
            MessageAction.DeleteClient,
            MessageTarget.Create("client-1"));

        message.TenantId.Should().Be(7);
        message.UserId.Should().Be(_caller.UserId);
        message.Action.Should().Be(MessageAction.DeleteClient);
        message.Initiator.Should().Be("IdentityService");
        message.Target.GetItems().Should().Equal("client-1");
        message.Ip.Should().Be("203.0.113.7");
        message.UaHeader.Should().Be("agent/1.0");
        message.Page.Should().Be("https://portal.example.com/developer-tools");
    }

    [Fact]
    public void Message_WithoutACaller_IsRefused()
    {
        var factory = new MessageFactory(null, null, NullLogger<MessageFactory>.Instance, null);

        var create = () => factory.Create(new DefaultHttpContext().Request, null, "IdentityService", MessageAction.DeleteClient, null);

        create.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// The outage of the finding: the event bus takes the publish and does not return. The real sender of the audit trail
    /// is used, down to the bus. Both calls return with nothing published, and the records follow, in order, once the bus answers.
    /// </summary>
    [Fact]
    public async Task Send_WhileTheBusDoesNotAnswer_Returns_AndTheRecordsFollowOnceItDoes()
    {
        var bus = new TestBus { Open = false };
        var queue = new ClientAuditQueue(() => Sender(bus), NullLogger.Instance);
        var audit = Audit(queue);
        await queue.StartAsync(Ct);

        audit.Send(_caller, MessageAction.DeleteClient, "client-1");
        audit.Send(_caller, MessageAction.UpdateClient, "client-2");
        await bus.Asked.Task.WaitAsync(_wait, Ct);

        bus.Published.Should().BeEmpty();

        bus.Release();
        await bus.WaitForAsync(2, _wait, Ct);
        await queue.StopAsync(Ct);

        bus.Published.Select(m => (m.Action, m.TenantId, m.UserId, Target: m.Target.Single())).Should().Equal(
            (MessageAction.DeleteClient, _caller.TenantId, _caller.UserId, "client-1"),
            (MessageAction.UpdateClient, _caller.TenantId, _caller.UserId, "client-2"));
    }

    [Fact]
    public async Task Send_WhenTheBusThrows_Returns_AndTheNextRecordIsSent()
    {
        var bus = new TestBus { FailFirst = true };
        var queue = new ClientAuditQueue(() => Sender(bus), NullLogger.Instance);
        var audit = Audit(queue);
        await queue.StartAsync(Ct);

        audit.Send(_caller, MessageAction.DeleteClient, "client-1");
        audit.Send(_caller, MessageAction.UpdateClient, "client-2");
        await bus.WaitForAsync(1, _wait, Ct);
        await queue.StopAsync(Ct);

        bus.Published.Select(m => m.Action).Should().Equal(MessageAction.UpdateClient);
    }

    /// <summary>A sender that throws loses its record with a warning, once a period, and the records after it are sent.</summary>
    [Fact]
    public async Task Record_TheSenderThrowsOn_IsLostWithOneWarning_AndTheNextIsSent()
    {
        var sender = new TestSender { Throw = m => m.Action == MessageAction.DeleteClient };
        var logger = new RecordingLogger();
        var queue = new ClientAuditQueue(() => sender, logger);
        await queue.StartAsync(Ct);

        queue.Enqueue(Message(MessageAction.DeleteClient));
        queue.Enqueue(Message(MessageAction.DeleteClient));
        queue.Enqueue(Message(MessageAction.UpdateClient));
        await sender.WaitForAsync(1, _wait, Ct);
        await queue.StopAsync(Ct);

        sender.Sent.Select(m => m.Action).Should().Equal(MessageAction.UpdateClient);
        logger.Warnings.Should().ContainSingle().Which.Should().Contain("DeleteClient").And.Contain("was not sent");
    }

    /// <summary>A login is written to the database, not to the bus: audit records that wait for the bus do not hold it.</summary>
    [Fact]
    public async Task Login_IsNotHeldByAuditRecordsThatWait()
    {
        var sender = new TestSender { Hold = m => m.Action != MessageAction.LoginSuccessViaOAuth };
        var queue = new ClientAuditQueue(() => sender, NullLogger.Instance);
        var audit = Audit(queue);
        await queue.StartAsync(Ct);

        audit.Send(_caller, MessageAction.GenerateAuthorizationCodeToken, "client-1");
        await sender.Held.Task.WaitAsync(_wait, Ct);
        audit.SendLogin(_caller);
        await sender.WaitForAsync(1, _wait, Ct);

        sender.Sent.Should().ContainSingle().Which.Should().Match<EventMessage>(
            m => m.Action == MessageAction.LoginSuccessViaOAuth && m.Initiator == "user@example.com" && m.UserId == _caller.UserId);

        await queue.StopAsync(Ct);
    }

    /// <summary>A lane holds as many records as it is given room for; one more is lost at once, with a warning once a period.</summary>
    [Fact]
    public async Task FullLane_LosesTheRecordWithOneWarning_AndKeepsTheOnesItHolds()
    {
        var sender = new TestSender();
        var logger = new RecordingLogger();
        var queue = new ClientAuditQueue(() => sender, logger, capacity: 2);

        queue.Enqueue(Message(MessageAction.CreateClient));
        queue.Enqueue(Message(MessageAction.UpdateClient));
        logger.Warnings.Should().BeEmpty();

        queue.Enqueue(Message(MessageAction.DeleteClient));
        queue.Enqueue(Message(MessageAction.DeleteClient));
        queue.EnqueueLogin(Message(MessageAction.LoginSuccessViaOAuth));

        logger.Warnings.Should().ContainSingle().Which.Should().Contain("DeleteClient").And.Contain("queue is full");

        await queue.StartAsync(Ct);
        await sender.WaitForAsync(3, _wait, Ct);
        await queue.StopAsync(Ct);

        sender.Sent.Select(m => m.Action).Should().BeEquivalentTo(
            [MessageAction.CreateClient, MessageAction.UpdateClient, MessageAction.LoginSuccessViaOAuth]);
    }

    /// <summary>The stop does not wait for a send that does not return, and says how many records it leaves.</summary>
    [Fact]
    public async Task Stop_WithASendThatDoesNotReturn_Ends_AndWarnsOfTheRecordsLeft()
    {
        var sender = new TestSender { Hold = _ => true };
        var logger = new RecordingLogger();
        var queue = new ClientAuditQueue(() => sender, logger);
        await queue.StartAsync(Ct);

        queue.Enqueue(Message(MessageAction.CreateClient));
        queue.Enqueue(Message(MessageAction.UpdateClient));
        queue.Enqueue(Message(MessageAction.DeleteClient));
        await sender.Held.Task.WaitAsync(_wait, Ct);

        await queue.StopAsync(Ct).WaitAsync(_wait, Ct);

        logger.Warnings.Should().ContainSingle().Which.Should().Be("The service stops with 3 audit records not sent; they are lost");
    }

    /// <summary>A host that writes no audit has no sender: the queue starts and stops without asking for one.</summary>
    [Fact]
    public async Task Queue_WithoutARecord_NeverAsksForTheSender()
    {
        var asked = 0;
        var queue = new ClientAuditQueue(() =>
        {
            Interlocked.Increment(ref asked);
            throw new InvalidOperationException("no sender");
        }, NullLogger.Instance);

        await queue.StartAsync(Ct);
        await queue.StopAsync(Ct);

        asked.Should().Be(0);
        queue.ExecuteTask!.IsFaulted.Should().BeFalse();
    }

    /// <summary>The login history shows the initiator as the login; an entry that is not active is no connection of the user.</summary>
    [Fact]
    public void LoginMessage_IsNamedByTheMembersEmail_AndIsNotAnActiveConnection()
    {
        var factory = new MessageFactory(null, null, NullLogger<MessageFactory>.Instance, null);

        var message = factory.Create(new DefaultHttpContext().Request, new MessageUserData(_caller.TenantId, _caller.UserId), _caller.UserEmail, MessageAction.LoginSuccessViaOAuth, null);

        message.Initiator.Should().Be("user@example.com");
        message.Active.Should().BeFalse();
        message.Target.Should().BeNull();
        message.TenantId.Should().Be(7);
        message.UserId.Should().Be(_caller.UserId);
    }

    /// <summary>A record that cannot be made does not fail the action; the error is logged once a period per portal.</summary>
    [Fact]
    public void Records_ThatCannotBeMade_DoNotFailTheAction_AndAreLoggedOncePerPortal()
    {
        var logger = new RecordingLogger();
        var queue = new ClientAuditQueue(() => new TestSender(), NullLogger.Instance);
        var audit = new ClientAudit(null, null, new HttpContextAccessor(), queue, WarningMarksTests.Caches(), logger);
        var otherPortal = _caller with { TenantId = _caller.TenantId + 1 };

        audit.Send(_caller, MessageAction.DeleteClient, "client-1");
        audit.Send(_caller, MessageAction.DeleteClient, "client-2");
        audit.SendLogin(_caller);
        audit.Send(otherPortal, MessageAction.DeleteClient, "client-1");

        logger.Errors.Should().Be(2);
    }

    /// <summary>The address of the request is checked as <see cref="MessageService"/> checks it: a record from a secret address is not written.</summary>
    [Fact]
    public async Task Record_FromASecretAddress_IsNotQueued()
    {
        var sender = new TestSender();
        var queue = new ClientAuditQueue(() => sender, NullLogger.Instance);
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        var audit = Audit(queue, new HttpContextAccessor { HttpContext = context }, new() { ["messaging:secret-ips"] = "203.0.113.7" });
        await queue.StartAsync(Ct);

        audit.Send(_caller, MessageAction.DeleteClient, "client-1");
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.8");
        audit.Send(_caller, MessageAction.UpdateClient, "client-1");
        await sender.WaitForAsync(1, _wait, Ct);
        await queue.StopAsync(Ct);

        sender.Sent.Should().ContainSingle().Which.Should().Match<EventMessage>(m => m.Action == MessageAction.UpdateClient && m.Ip == "203.0.113.8");
    }

    private static ClientAudit Audit(ClientAuditQueue queue, IHttpContextAccessor? accessor = null, Dictionary<string, string?>? settings = null)
    {
        return new ClientAudit(
            new MessageFactory(null, null, NullLogger<MessageFactory>.Instance, null),
            new MessagePolicy(new ConfigurationBuilder().AddInMemoryCollection(settings ?? new Dictionary<string, string?>()).Build()),
            accessor ?? new HttpContextAccessor(),
            queue,
            WarningMarksTests.Caches(),
            NullLogger<ClientAudit>.Instance);
    }

    private static EventMessage Message(MessageAction action)
    {
        return new EventMessage { Action = action, TenantId = _caller.TenantId, UserId = _caller.UserId, Date = DateTime.UtcNow };
    }

    /// <summary>The sender of the service as its host builds it, with messaging on; only the bus is the test's.</summary>
    private static DbMessageSender Sender(IEventBus bus)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["messaging:enabled"] = "true" }).Build();
        var repository = new MessagesRepository(null, NullLogger<MessagesRepository>.Instance, null, null, bus, null);

        return new DbMessageSender(configuration, repository, new AuditLogSender(NullLoggerFactory.Instance, NullLogger<AuditLogSender>.Instance), NullLoggerFactory.Instance);
    }

    private static async Task WaitUntilAsync(Func<bool> reached, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var started = Environment.TickCount64;
        while (!reached())
        {
            (Environment.TickCount64 - started).Should().BeLessThan((long)timeout.TotalMilliseconds, "the records were to be sent by now");
            await Task.Delay(10, cancellationToken);
        }
    }

    private sealed class TestSender : IMessageSender
    {
        private readonly ConcurrentQueue<EventMessage> _sent = new();

        public Func<EventMessage, bool> Throw { get; init; } = _ => false;

        /// <summary>The records whose send never returns.</summary>
        public Func<EventMessage, bool> Hold { get; init; } = _ => false;

        public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<EventMessage> Sent => [.. _sent];

        public async Task<int> SendAsync(EventMessage message)
        {
            if (Throw(message))
            {
                throw new InvalidOperationException("the trail is down");
            }

            if (Hold(message))
            {
                Held.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan);
            }

            _sent.Enqueue(message);

            return 0;
        }

        public Task WaitForAsync(int count, TimeSpan timeout, CancellationToken cancellationToken)
        {
            return WaitUntilAsync(() => _sent.Count >= count, timeout, cancellationToken);
        }
    }

    private sealed class TestBus : IEventBus
    {
        private readonly ConcurrentQueue<EventMessageProto> _published = new();
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;

        /// <summary>False for a bus that takes a publish and does not return until <see cref="Release"/>.</summary>
        public bool Open { get; init; } = true;

        public bool FailFirst { get; init; }

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<EventMessageProto> Published => [.. _published];

        public void Release()
        {
            _gate.TrySetResult();
        }

        public async Task PublishAsync(IntegrationEvent @event)
        {
            Asked.TrySetResult();

            if (FailFirst && Interlocked.Increment(ref _calls) == 1)
            {
                throw new InvalidOperationException("the broker is unreachable");
            }

            if (!Open)
            {
                await _gate.Task;
            }

            _published.Enqueue(((EventDataIntegrationEvent)@event).RequestMessage);
        }

        public Task WaitForAsync(int count, TimeSpan timeout, CancellationToken cancellationToken)
        {
            return WaitUntilAsync(() => _published.Count >= count, timeout, cancellationToken);
        }

        public Task SubscribeAsync<T, TH>()
            where T : IntegrationEvent
            where TH : IIntegrationEventHandler<T>
        {
            throw new NotSupportedException();
        }

        public Task SubscribeDynamicAsync<TH>(string eventName)
            where TH : IDynamicIntegrationEventHandler
        {
            throw new NotSupportedException();
        }

        public void UnsubscribeDynamic<TH>(string eventName)
            where TH : IDynamicIntegrationEventHandler
        {
            throw new NotSupportedException();
        }

        public void Unsubscribe<T, TH>()
            where TH : IIntegrationEventHandler<T>
            where T : IntegrationEvent
        {
            throw new NotSupportedException();
        }
    }

    private sealed class RecordingLogger : ILogger<ClientAudit>
    {
        private readonly ConcurrentQueue<string> _warnings = new();
        private int _errors;

        public int Errors => _errors;

        public IReadOnlyList<string> Warnings => [.. _warnings];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Interlocked.Increment(ref _errors);
            }
            else if (logLevel == LogLevel.Warning)
            {
                _warnings.Enqueue(formatter(state, exception));
            }
        }
    }
}
