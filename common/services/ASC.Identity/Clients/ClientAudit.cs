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

namespace ASC.Identity.Clients;

/// <summary>
/// Records what a member did to a client in the audit trail of the member's portal. A call hands the record over and
/// returns: the action it follows does not wait for the trail and does not fail with it.
/// </summary>
public interface IClientAudit
{
    /// <param name="caller">The member the signature names; the record goes to their portal under their id.</param>
    /// <param name="action">One of the client actions, <see cref="MessageAction.CreateClient"/> and the ones after it.</param>
    /// <param name="clientId">The client the action was about; null leaves the record without a target.</param>
    void Send(SignatureCaller caller, MessageAction action, string clientId = null);

    /// <summary>Records in the login history of the member's portal that the member let a client in, under the member's email.</summary>
    void SendLogin(SignatureCaller caller);
}

/// <summary>
/// Builds the record as <see cref="MessageService"/> does for a caller a signature names (this service has no portal
/// session, so the current tenant and account are not the caller's), from the request while it is there, and leaves
/// the sending to <see cref="ClientAuditQueue"/>.
/// </summary>
public sealed class ClientAudit(
    MessageFactory messageFactory,
    MessagePolicy messagePolicy,
    IHttpContextAccessor httpContextAccessor,
    ClientAuditQueue queue,
    IFusionCacheProvider cacheProvider,
    ILogger<ClientAudit> logger) : IClientAudit
{
    public void Send(SignatureCaller caller, MessageAction action, string clientId = null)
    {
        // The action has already taken effect; a record that cannot be made must not turn it into an error.
        try
        {
            var message = messageFactory.Create(
                httpContextAccessor.HttpContext?.Request,
                new MessageUserData(caller.TenantId, caller.UserId),
                MessageInitiator.IdentityService.ToStringFast(),
                action,
                clientId is null ? null : MessageTarget.Create(clientId));

            if (messagePolicy.Check(message))
            {
                queue.Enqueue(message);
            }
        }
        catch (Exception e)
        {
            Log(caller, action, clientId, e);
        }
    }

    public void SendLogin(SignatureCaller caller)
    {
        try
        {
            var message = messageFactory.Create(
                httpContextAccessor.HttpContext?.Request,
                new MessageUserData(caller.TenantId, caller.UserId),
                caller.UserEmail,
                MessageAction.LoginSuccessViaOAuth,
                null);

            if (messagePolicy.Check(message))
            {
                queue.EnqueueLogin(message);
            }
        }
        catch (Exception e)
        {
            Log(caller, MessageAction.LoginSuccessViaOAuth, null, e);
        }
    }

    // Every action writes it while the record cannot be made: once a period per portal and process.
    private void Log(SignatureCaller caller, MessageAction action, string clientId, Exception e)
    {
        if (cacheProvider.TakeWarning(WarningMarks.GetWarningCacheKey(caller.TenantId, "clientaudit", ""), WarningMarks.DependencyDown))
        {
            logger.ErrorClientAudit(action, clientId, e);
        }
    }
}

/// <summary>
/// Holds the records between the request that made them and the audit trail and sends them one by one, so that no
/// request waits for the trail: a request only puts its record in a lane, and the queue's own task sends it. The
/// records are kept in memory only: the ones still here when the process stops or crashes are lost, and so is one that
/// arrives while its lane is full. A loss the service sees is a warning.
/// </summary>
public sealed class ClientAuditQueue : BackgroundService
{
    /// <summary>How many records a lane holds while its trail does not take them (CODE-ONLY).</summary>
    public const int Capacity = 1024;

    private readonly Func<IMessageSender> _resolveSender;
    private readonly ILogger _logger;

    // A login goes to the database and an audit record to the event bus: an outage of one does not hold the other's records.
    private readonly Lane _logins;
    private readonly Lane _actions;

    private IMessageSender _sender;

    // The sender is asked for with the first record: a host that writes no audit starts without one.
    public ClientAuditQueue(IServiceProvider provider, ILogger<ClientAuditQueue> logger)
        : this(provider.GetRequiredService<DbMessageSender>, logger)
    {
    }

    internal ClientAuditQueue(Func<IMessageSender> resolveSender, ILogger logger, int capacity = Capacity)
    {
        _resolveSender = resolveSender;
        _logger = logger;
        _logins = new Lane("login", capacity);
        _actions = new Lane("audit", capacity);
    }

    public void Enqueue(EventMessage message)
    {
        Enqueue(_actions, message);
    }

    public void EnqueueLogin(EventMessage message)
    {
        Enqueue(_logins, message);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return Task.WhenAll(DrainAsync(_logins, stoppingToken), DrainAsync(_actions, stoppingToken));
    }

    private void Enqueue(Lane lane, EventMessage message)
    {
        if (lane.Records.Writer.TryWrite(message))
        {
            return;
        }

        var dropped = Interlocked.Increment(ref lane.Dropped);
        if (lane.Full.ShouldLog())
        {
            _logger.WarningClientAuditDropped(lane.Name, message.Action, message.TenantId, dropped);
        }
    }

    private async Task DrainAsync(Lane lane, CancellationToken stoppingToken)
    {
        var sending = false;

        try
        {
            await foreach (var message in lane.Records.Reader.ReadAllAsync(stoppingToken))
            {
                sending = true;

                try
                {
                    _sender ??= _resolveSender();

                    // The send itself cannot be cancelled; the wait for it ends with the host.
                    await _sender.SendAsync(message).WaitAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception e)
                {
                    if (lane.Failed.ShouldLog())
                    {
                        _logger.WarningClientAuditNotSent(lane.Name, message.Action, message.TenantId, e);
                    }
                }

                sending = false;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host stops: the records still queued are counted in finally.
        }
        finally
        {
            lane.Records.Writer.TryComplete();

            var left = lane.Records.Reader.Count + (sending ? 1 : 0);
            if (left > 0)
            {
                _logger.WarningClientAuditLeft(lane.Name, left);
            }
        }
    }

    private sealed class Lane(string name, int capacity)
    {
        public long Dropped;

        public string Name { get; } = name;

        // A full lane refuses the write; nothing waits for room.
        public Channel<EventMessage> Records { get; } = Channel.CreateBounded<EventMessage>(new BoundedChannelOptions(capacity) { SingleReader = true });

        // A lane that stays full, or a trail that stays down, repeats its warning with every record: one a minute per process each.
        public WarningThrottle Full { get; } = new();

        public WarningThrottle Failed { get; } = new();
    }
}
