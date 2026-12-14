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
/// Contract tests for <see cref="BillingClient.GetOpenDepositAsync"/>: the request to <c>billing/GetOpenDeposit</c>,
/// the status read from the answer, and the error bodies a caller tells apart.
/// </summary>
public class BillingClientOpenDepositTests
{
    [Fact]
    public async Task GetOpenDeposit_SendsPortalId_ToGetOpenDeposit()
    {
        var (client, handler) = CreateBillingClient(_ => Reply(HttpStatusCode.OK, """{"Status":"none"}"""));

        await client.GetOpenDepositAsync("portal-1");

        handler.LastMethod.Should().Be(HttpMethod.Post);
        handler.LastUri!.PathAndQuery.Should().Be("/billing/GetOpenDeposit");

        var body = JsonDocument.Parse(handler.LastRequestBody!).RootElement;
        body.GetProperty("PortalId").EnumerateArray().Select(e => e.GetString()).Should().Equal("portal-1");
        body.EnumerateObject().Select(p => p.Name).Should().Equal("PortalId");
    }

    [Theory]
    [InlineData("none", OpenDepositInfo.None)]
    [InlineData("processing", OpenDepositInfo.Processing)]
    [InlineData("action_required", OpenDepositInfo.ActionRequired)]
    public async Task GetOpenDeposit_ReadsStatus(string answered, string expected)
    {
        var (client, _) = CreateBillingClient(_ => Reply(HttpStatusCode.OK, $$"""{"Status":"{{answered}}"}"""));

        var info = await client.GetOpenDepositAsync("portal-1");

        info.Status.Should().Be(expected);
    }

    [Fact]
    public async Task GetOpenDeposit_UnknownStatus_ReachesTheCallerAsSent()
    {
        var (client, _) = CreateBillingClient(_ => Reply(HttpStatusCode.OK, """{"Status":"refunding"}"""));

        var info = await client.GetOpenDepositAsync("portal-1");

        info.Status.Should().Be("refunding");
    }

    [Theory]
    [InlineData("none", OpenDepositStatus.None)]
    [InlineData("processing", OpenDepositStatus.Processing)]
    [InlineData("action_required", OpenDepositStatus.ActionRequired)]
    [InlineData("Processing", null)]
    [InlineData("actionrequired", null)]
    [InlineData("refunding", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void GetKnownStatus_MatchesTheThreeStatusesExactly(string? status, OpenDepositStatus? expected)
    {
        new OpenDepositInfo { Status = status }.GetKnownStatus().Should().Be(expected);
    }

    [Fact]
    public async Task GetOpenDeposit_CannotFindPortalCustomer_ThrowsBillingNotFoundException()
    {
        var (client, _) = CreateBillingClient(_ => Reply(HttpStatusCode.OK,
            """{"Message":"error: cannot find portal customer"}"""));

        var act = async () => await client.GetOpenDepositAsync("portal-1");

        await act.Should().ThrowExactlyAsync<BillingNotFoundException>();
    }

    [Fact]
    public async Task GetOpenDeposit_StripeUnavailable_ThrowsBillingException()
    {
        var (client, _) = CreateBillingClient(_ => Reply(HttpStatusCode.OK,
            """{"Message":"error: stripe unavailable"}"""));

        var act = async () => await client.GetOpenDepositAsync("portal-1");

        (await act.Should().ThrowExactlyAsync<BillingException>())
            .Which.Message.Should().Contain("stripe unavailable");
    }

    [Fact]
    public async Task GetOpenDeposit_UnreadableAnswer_IsAContractFailure()
    {
        var (client, _) = CreateBillingClient(_ => Reply(HttpStatusCode.OK, "<html>bad gateway</html>"));

        var act = async () => await client.GetOpenDepositAsync("portal-1");

        await act.Should().ThrowExactlyAsync<PaymentServiceContractException>();
    }
}
