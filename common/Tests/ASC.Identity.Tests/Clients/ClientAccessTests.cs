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

using System.Text.Json;

using ASC.Api.Core.Middleware;
using ASC.Identity.ApiModels.ResponseDto;
using ASC.Identity.Clients;
using ASC.Identity.Core.EF.Model;
using ASC.Identity.Extensions;
using ASC.Identity.Security;

using FluentAssertions;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;

namespace ASC.Identity.Tests.Clients;

/// <summary>Who reaches a client, the JSON of the application API and the host filters the service drops. No host, no database.</summary>
public class ClientAccessTests
{
    private const string ClientId = "6c7cf17b-1bd3-47d5-94c6-be2d3570e168";

    private static readonly Guid _creator = Guid.NewGuid();
    private static readonly Guid _other = Guid.NewGuid();

    [Theory]
    [InlineData(SignatureRole.Admin, false, 7, true)]
    [InlineData(SignatureRole.Admin, true, 7, true)]
    [InlineData(SignatureRole.Admin, true, 8, false)]
    [InlineData(SignatureRole.User, true, 7, true)]
    [InlineData(SignatureRole.User, false, 7, false)]
    [InlineData(SignatureRole.User, true, 8, false)]
    [InlineData(SignatureRole.Guest, true, 7, false)]
    public void Client_IsReached_ByAnAdminOfItsPortal_AndByTheUserWhoCreatedIt(SignatureRole role, bool isCreator, int clientTenant, bool reached)
    {
        var caller = Caller(role, isCreator ? _creator : _other);
        var application = new OAuthApplication { TenantId = clientTenant, CreatedBy = _creator };

        var act = () => ClientService.Visible(caller, ClientId, application);

        if (reached)
        {
            act().Should().BeSameAs(application);
        }
        else
        {
            act.Should().Throw<IdentityProblemException>().Which.Status.Should().Be(404);
        }
    }

    [Fact]
    public void UnknownClient_IsTheSame404_AsAClientOutOfReach()
    {
        var user = Caller(SignatureRole.User, _other);

        var unknown = Problem(() => ClientService.Visible(user, ClientId, null!));
        var foreign = Problem(() => ClientService.Visible(user, ClientId, new OAuthApplication { TenantId = 7, CreatedBy = _creator }));
        var admin = Problem(() => ClientService.Visible(Caller(SignatureRole.Admin, _other), ClientId, null!));

        unknown.Status.Should().Be(404);
        foreign.Message.Should().Be(unknown.Message);
        unknown.Message.Should().Be($"Client with id {ClientId} for tenant 7 and user user@example.com was not found");
        admin.Message.Should().Be($"Client with id {ClientId} for tenant 7 was not found");
    }

    [Fact]
    public void ClientId_IsAGuid_ReadInAnyCase()
    {
        ClientService.NormalizeClientId(ClientId.ToUpperInvariant()).Should().Be(ClientId);

        var problem = Problem(() => ClientService.NormalizeClientId("not-an-id"));
        problem.Status.Should().Be(404);
        problem.Message.Should().Be("Client with id not-an-id was not found. Invalid client id format");
    }

    [Fact]
    public void Json_WritesNulls_UtcDatesWithZ_AndLeavesOutAMissingSecret()
    {
        var dto = new ClientDto
        {
            Name = "Test client",
            CreatedOn = new DateTime(2026, 12, 11, 14, 30, 0, DateTimeKind.Unspecified),
            ModifiedOn = new DateTime(2026, 12, 11, 14, 30, 0, 500, DateTimeKind.Utc)
        };

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(dto, IdentityJson.Options));
        var root = json.RootElement;

        root.GetProperty("description").ValueKind.Should().Be(JsonValueKind.Null);
        root.TryGetProperty("client_secret", out _).Should().BeFalse();
        root.GetProperty("created_on").GetString().Should().Be("2026-12-11T14:30:00Z");
        root.GetProperty("modified_on").GetString().Should().Be("2026-12-11T14:30:00.5Z");
        root.GetProperty("is_public").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public void PortalFilters_AreRemoved_AndTheAuthenticatedCallerFilterStays()
    {
        var options = new MvcOptions();
        var authorize = new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        var wrapper = new CustomResponseFilterAttribute();
        options.Filters.Add(authorize);
        options.Filters.Add(new TypeFilterAttribute(typeof(TenantStatusFilter)));
        options.Filters.Add(new TypeFilterAttribute(typeof(PaymentFilter)));
        options.Filters.Add(new TypeFilterAttribute(typeof(AiFeatureFilter)));
        options.Filters.Add(new TypeFilterAttribute(typeof(IpSecurityFilter)));
        options.Filters.Add(new TypeFilterAttribute(typeof(ProductSecurityFilter)));
        options.Filters.Add(new TypeFilterAttribute(typeof(ApiKeyScopesFilter)));
        options.Filters.Add(wrapper);

        ServiceCollectionExtensions.RemovePortalFilters(options);

        options.Filters.Should().Equal(authorize, wrapper);
    }

    private static SignatureCaller Caller(SignatureRole role, Guid userId)
    {
        return new SignatureCaller(userId, "Test User", "user@example.com", 7, "https://portal.example", role);
    }

    private static IdentityProblemException Problem(Action action)
    {
        return action.Should().Throw<IdentityProblemException>().Which;
    }
}
