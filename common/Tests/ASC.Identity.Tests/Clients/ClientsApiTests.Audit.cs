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

using System.Collections.Concurrent;
using System.Net;

using ASC.Identity.ApiModels.RequestDto;
using ASC.Identity.Clients;
using ASC.Identity.Security;
using ASC.MessagingSystem.Core;

using FluentAssertions;

using Microsoft.AspNetCore.WebUtilities;

namespace ASC.Identity.Tests.Clients;

public sealed partial class ClientsApiTests
{
    private readonly RecordingAudit _audit = new();

    [Fact]
    public async Task EachChangeOfAClient_IsRecordedOnce_ForTheCallerOfTheSignature()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var user = NewUser();

        var (id, _) = await CreateAsync(user);
        using var update = await Send(HttpMethod.Put, $"{Clients}/{id}", user, body: Update());
        using var activation = await Send(HttpMethod.Patch, $"{Clients}/{id}/activation", user, body: new ChangeClientActivationRequestDto { Status = false });
        using var regenerate = await Send(HttpMethod.Patch, $"{Clients}/{id}/regenerate", user);
        await ConsentAsync(user, id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);
        using var revoke = await Send(HttpMethod.Delete, $"{Clients}/{id}/revoke", user);
        using var delete = await Send(HttpMethod.Delete, $"{Clients}/{id}", user);

        new[] { update, activation, regenerate, revoke, delete }.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        _audit.Records.Select(r => (r.Action, r.ClientId)).Should().Equal(
            (MessageAction.CreateClient, null),
            (MessageAction.UpdateClient, id),
            (MessageAction.ChangeClientActivation, id),
            (MessageAction.RegenerateSecret, id),
            (MessageAction.RevokeUserClient, id),
            (MessageAction.DeleteClient, id));
        _audit.Records.Should().OnlyContain(r => r.Caller.UserId == user && r.Caller.TenantId > 0);
    }

    [Fact]
    public async Task DeleteOfAClient_IsRecordedAfterTheClientIsGone()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var user = NewUser();
        var (id, _) = await CreateAsync(user);
        HttpStatusCode? seenByTheRecord = null;
        _audit.OnSend = async record =>
        {
            if (record.Action == MessageAction.DeleteClient)
            {
                using var read = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
                seenByTheRecord = read.StatusCode;
            }
        };

        using var delete = await Send(HttpMethod.Delete, $"{Clients}/{id}", user);

        delete.StatusCode.Should().Be(HttpStatusCode.OK);
        seenByTheRecord.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RefusedChange_AndARevokeOfNothing_AreNotRecorded()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var owner = NewUser();
        var other = NewUser();
        var (id, _) = await CreateAsync(owner);
        var invalid = Body();
        invalid.Name = "ab";
        _audit.Clear();

        using var created = await Send(HttpMethod.Post, Clients, owner, body: invalid);
        using var updated = await Send(HttpMethod.Put, $"{Clients}/{id}", other, body: Update());
        using var activated = await Send(HttpMethod.Patch, $"{Clients}/{id}/activation", other, body: new ChangeClientActivationRequestDto { Status = false });
        using var regenerated = await Send(HttpMethod.Patch, $"{Clients}/{id}/regenerate", other);
        using var deleted = await Send(HttpMethod.Delete, $"{Clients}/{id}", other);
        using var revoked = await Send(HttpMethod.Delete, $"{Clients}/{id}/revoke", other);

        created.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        new[] { updated, activated, regenerated, deleted }.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.NotFound);
        revoked.StatusCode.Should().Be(HttpStatusCode.OK);
        _audit.Records.Should().BeEmpty();
    }

    /// <summary>The Java service records neither; a record of the bulk deletes would be a new audit event.</summary>
    [Fact]
    public async Task Reads_AndTheBulkDeletes_AreNotRecorded()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var user = NewUser();
        var (id, _) = await CreateAsync(user);
        _audit.Clear();

        using var list = await Send(HttpMethod.Get, Clients, user);
        using var read = await Send(HttpMethod.Get, $"{Clients}/{id}", user);
        using var consents = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", user);
        using var own = await Send(HttpMethod.Delete, Clients, user);
        using var tenant = await Send(HttpMethod.Delete, $"{Clients}/tenant", NewUser(), isAdmin: true);

        new[] { list, read, consents, own, tenant }.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        _audit.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task CodeThatGoesOut_IsALoginAndAnAuditRecord_ForTheMemberAndTheClient_AndNothingElseOfTheFlowIs()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        _audit.Clear();

        var query = $"response_type=code&client_id={id}&redirect_uri={RedirectUri}&scope={_scope}";
        var state = await StateAsync(query, user);
        using var denied = await Consent(id, state, user);
        _audit.Records.Should().BeEmpty("the consent page and a denial let nobody in");

        using var granted = await Consent(id, state, user, _scope);
        var afterConsent = _audit.Records;
        _audit.Clear();
        using var again = await Authorize(query, user);
        var afterTheSecond = _audit.Records;
        _audit.Clear();
        var code = QueryHelpers.ParseQuery(new Uri(Location(again)).Query)["code"].ToString();
        using var exchange = await Token(CodeGrant(id, secret, code));
        var tokens = await Json(exchange);
        using var refresh = await Token(RefreshGrant(id, secret, tokens.GetProperty("refresh_token").GetString()!));

        exchange.StatusCode.Should().Be(HttpStatusCode.OK);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        afterConsent.Select(r => (r.Action, r.ClientId, r.Caller.UserId, r.Caller.TenantId)).Should().Equal(
            (MessageAction.LoginSuccessViaOAuth, null, user, _tenantId),
            (MessageAction.GenerateAuthorizationCodeToken, id, user, _tenantId));
        afterTheSecond.Select(r => (r.Action, r.ClientId)).Should().Equal(
            (MessageAction.LoginSuccessViaOAuth, null),
            (MessageAction.GenerateAuthorizationCodeToken, id));
        _audit.Records.Should().BeEmpty("an exchange and a refresh are not logins");
    }

    [Fact]
    public async Task DeveloperToken_IsALoginAndAnAuditRecord_AndARefusedOneIsNeither()
    {
        IdentityDatabase.SkipWithoutDatabase();
        var user = NewUser();
        var (id, secret) = await CreateAsync(NewUser());
        _audit.Clear();

        using var wrongSecret = await Token(DeveloperGrant(id, "wrong", _scope), signedBy: user);
        using var guest = await Token(DeveloperGrant(id, secret, _scope), signedBy: user, isGuest: true);
        using var unsigned = await Token(DeveloperGrant(id, secret, _scope));
        _audit.Records.Should().BeEmpty();

        using var issued = await Token(DeveloperGrant(id, secret, _scope), signedBy: user);

        issued.StatusCode.Should().Be(HttpStatusCode.OK);
        _audit.Records.Select(r => (r.Action, r.ClientId, r.Caller.UserId, r.Caller.TenantId)).Should().Equal(
            (MessageAction.LoginSuccessViaOAuth, null, user, _tenantId),
            (MessageAction.GeneratePersonalAccessToken, id, user, _tenantId));
    }

    private sealed class RecordingAudit : IClientAudit
    {
        private readonly ConcurrentQueue<Record> _records = new();

        public Func<Record, Task>? OnSend { get; set; }

        public IReadOnlyList<Record> Records => [.. _records];

        public void Clear()
        {
            _records.Clear();
        }

        public async Task SendAsync(SignatureCaller caller, MessageAction action, string? clientId = null)
        {
            var record = new Record(caller, action, clientId);
            _records.Enqueue(record);

            if (OnSend != null)
            {
                await OnSend(record);
            }
        }

        public Task SendLoginAsync(SignatureCaller caller)
        {
            return SendAsync(caller, MessageAction.LoginSuccessViaOAuth);
        }

        public sealed record Record(SignatureCaller Caller, MessageAction Action, string? ClientId);
    }
}
