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

/// <summary>The audit message of a client action: whose it is and what a failed send does to the action.</summary>
public class ClientAuditTests
{
    private static readonly SignatureCaller _caller = new(Guid.NewGuid(), "user", "user@example.com", 7, "https://portal.example.com", SignatureRole.User);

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

    [Fact]
    public async Task Send_ThatFails_DoesNotFailTheAction()
    {
        var service = new MessageService(new FailingConfiguration(), null, null, null, null, NullLogger<MessageService>.Instance);
        var audit = new ClientAudit(service, WarningMarksTests.Caches(), NullLogger<ClientAudit>.Instance);

        var send = () => audit.SendAsync(_caller, MessageAction.DeleteClient, "client-1");

        await send.Should().NotThrowAsync();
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

    /// <summary>While the audit is down every action fails to write it: the error is logged once a period per portal.</summary>
    [Fact]
    public async Task Sends_ThatFail_AreLoggedOncePerPortal()
    {
        var service = new MessageService(new FailingConfiguration(), null, null, null, null, NullLogger<MessageService>.Instance);
        var logger = new CountingLogger();
        var audit = new ClientAudit(service, WarningMarksTests.Caches(), logger);
        var otherPortal = _caller with { TenantId = _caller.TenantId + 1 };

        await audit.SendAsync(_caller, MessageAction.DeleteClient, "client-1");
        await audit.SendAsync(_caller, MessageAction.DeleteClient, "client-2");
        await audit.SendLoginAsync(_caller);
        await audit.SendAsync(otherPortal, MessageAction.DeleteClient, "client-1");

        logger.Errors.Should().Be(2);
    }

    private sealed class CountingLogger : ILogger<ClientAudit>
    {
        public int Errors { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Errors++;
            }
        }
    }

    [Fact]
    public async Task Login_ThatFails_DoesNotFailTheAction()
    {
        var service = new MessageService(new FailingConfiguration(), null, null, null, null, NullLogger<MessageService>.Instance);
        var audit = new ClientAudit(service, WarningMarksTests.Caches(), NullLogger<ClientAudit>.Instance);

        var send = () => audit.SendLoginAsync(_caller);

        await send.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Send_WithMessagingOff_WritesNothingAndDoesNotFail()
    {
        var configuration = new ConfigurationBuilder().Build();
        var service = new MessageService(configuration, null, null, null, null, NullLogger<MessageService>.Instance);

        var send = () => service.SendAsync(new MessageUserData(7, _caller.UserId), MessageInitiator.IdentityService, MessageAction.DeleteClient, MessageTarget.Create("client-1"));

        await send.Should().NotThrowAsync();
    }

    private sealed class FailingConfiguration : IConfiguration
    {
        public string? this[string key]
        {
            get => throw new InvalidOperationException("no configuration");
            set => throw new InvalidOperationException("no configuration");
        }

        public IEnumerable<IConfigurationSection> GetChildren()
        {
            throw new InvalidOperationException("no configuration");
        }

        public IChangeToken GetReloadToken()
        {
            throw new InvalidOperationException("no configuration");
        }

        public IConfigurationSection GetSection(string key)
        {
            throw new InvalidOperationException("no configuration");
        }
    }
}
