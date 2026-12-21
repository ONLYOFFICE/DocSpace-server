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
/// Contract tests for the AI money of a customer in <see cref="AccountingClient"/>: the balance, the setting of what
/// pays after the AI wallet, and the transfers between the wallet and the AI wallet.
/// </summary>
public class AccountingClientAiBalanceTests
{
    [Fact]
    public async Task GetCustomerAiBalance_AiSubAccountsOn_ReadsEveryPart()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK,
            """
            {"accountNumber":100238,"accountCurrency":"USD","available":42.5,"fallback":"Stop",
             "quota":{"balance":20,"available":18},
             "quotaLots":[{"operationId":7,"amount":30,"remaining":20,"startsAt":"2026-12-01T00:00:00Z","expiresAt":"2027-01-01T00:00:00Z"}],
             "bonus":{"balance":0,"available":0},"wallet":{"balance":25,"available":24.5},"main":null}
            """));

        var balance = await client.GetCustomerAiBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        handler.LastUri!.AbsolutePath.Should().Be("/api/customer/by-name/portal-1/ai-balance");
        balance.Enabled.Should().BeTrue();
        balance.Fallback.Should().Be(AiFallback.Stop);
        balance.Available.Should().Be(42.5m);
        balance.Quota.Available.Should().Be(18);
        balance.QuotaLots.Should().ContainSingle().Which.Remaining.Should().Be(20);
        balance.Wallet.Balance.Should().Be(25);
        balance.Main.Should().BeNull();
    }

    [Fact]
    public async Task GetCustomerAiBalance_AiSubAccountsOff_IsNotEnabled()
    {
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK,
            """{"accountCurrency":"USD","available":10,"fallback":"MainBalance","quota":null,"quotaLots":[],"bonus":{"balance":0,"available":0},"wallet":null,"main":{"balance":10,"available":10}}"""));

        (await client.GetCustomerAiBalanceAsync("portal-1", TestContext.Current.CancellationToken)).Enabled.Should().BeFalse();
    }

    [Fact]
    public async Task GetCustomerAiBalance_ServiceWithoutTheRoute_IsNotFoundAndNotRetried()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.NotFound, ""));

        var act = () => client.GetCustomerAiBalanceAsync("portal-1", TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<AccountingNotFoundException>();
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task AiTransfers_SendTheAmountToTheirRoutes()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK, """{"operationId":9,"amount":5.25,"currency":"USD","quantity":1}"""));

        var topUp = await client.TopUpAiWalletAsync("portal-1", "ref-1", 5.25m, "user-1");
        await client.WithdrawFromAiWalletAsync("portal-1", "ref-2", 5.25m, "user-1");

        topUp.OperationId.Should().Be(9);
        topUp.Amount.Should().Be(5.25m);
        topUp.Currency.Should().Be("USD");

        handler.Requests.Select(request => request.Uri.AbsolutePath).Should().Equal("/api/operation/ai-credit", "/api/operation/ai-debit");
        JsonNode.DeepEquals(JsonNode.Parse(handler.RequestBodies[0]),
            JsonNode.Parse("""{"customerName":"portal-1","externalRef":"ref-1","sum":5.25,"customerParticipantName":"user-1"}""")).Should().BeTrue();
    }

    [Fact]
    public async Task TopUpAiWallet_ServiceFails_IsNotSentAgain()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.InternalServerError, ""));

        var act = () => client.TopUpAiWalletAsync("portal-1", "ref-1", 5.25m, "user-1");

        (await act.Should().ThrowAsync<AccountingException>()).Which.ServiceFailed.Should().BeTrue();
        handler.CallCount.Should().Be(1);
    }

    // A success without a body cannot be read either: the caller learns nothing of what the service did.
    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("ai-credit")]
    [InlineData("ai-debit")]
    public async Task AiRoutes_EmptyAnswer_IsUnreadable(string route)
    {
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK, "null"));

        Func<Task> act = route switch
        {
            "GET" => () => client.GetCustomerAiBalanceAsync("portal-1", TestContext.Current.CancellationToken),
            "PUT" => () => client.UpdateCustomerAiFallbackAsync("portal-1", AiFallback.Stop),
            "ai-credit" => () => client.TopUpAiWalletAsync("portal-1", "ref-1", 5.25m, "user-1"),
            _ => () => client.WithdrawFromAiWalletAsync("portal-1", "ref-1", 5.25m, "user-1")
        };

        (await act.Should().ThrowAsync<PaymentServiceContractException>()).Which.Service.Should().Be("Accounting");
    }

    [Fact]
    public async Task UpdateCustomerAiFallback_SendsTheNameOfTheSetting()
    {
        var (client, handler) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK, """{"fallback":"Stop"}"""));

        await client.UpdateCustomerAiFallbackAsync("portal-1", AiFallback.Stop);

        handler.LastMethod.Should().Be(HttpMethod.Put);
        handler.LastUri!.AbsolutePath.Should().Be("/api/customer/by-name/portal-1/ai-fallback");
        handler.LastRequestBody.Should().Be("""{"fallback":"Stop"}""");
    }

    [Fact]
    public async Task GetCustomerOperations_AiQuotaMovements_KeepTheirTypes()
    {
        var (client, _) = CreateAccountingClient(_ => Reply(HttpStatusCode.OK,
            """{"collection":[{"type":"AiPurchase"},{"type":"AiQuotaExpiration"},{"type":"AiCredit"},{"type":"AiDebit"}],"totalQuantity":4}"""));

        var report = await client.GetCustomerOperationsAsync("portal-1", new OperationFilter());

        report.Collection.Select(operation => operation.Type).Should().Equal(
            OperationType.AiPurchase, OperationType.AiQuotaExpiration, OperationType.AiCredit, OperationType.AiDebit);
    }
}
