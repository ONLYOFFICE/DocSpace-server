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

namespace ASC.Web.Api.Billing.Tests.Tests.AiWallet;

/// <summary>
/// What the tests of the AI wallet (<c>payment/customer/aiBalance</c>) share: the routes of the accounting service, its
/// answers with and without AI money kept apart, and the requests of the portal. The owner is the payer.
/// </summary>
/// <remarks>
/// The SDK package the suite pins was generated before the AI wallet, so its requests go over raw HTTP and fail as the
/// SDK fails, with an <see cref="ApiException"/> that carries the status and the body. Move them to the SDK once it is
/// regenerated.
/// </remarks>
public abstract class AiWalletTestBase(AspireAppFixture fixture) : BaseTest(fixture)
{
    protected const string BalanceRoute = "/customer/by-name/{portalId}/ai-balance";
    protected const string FallbackRoute = "/customer/by-name/{portalId}/ai-fallback";
    protected const string TopUpRoute = "/operation/ai-credit";
    protected const string ReturnRoute = "/operation/ai-debit";
    protected const string Path = "api/2.0/portal/payment/customer/aiBalance";

    /// <summary>The answer of an accounting service that keeps no AI money apart: no AI service group is chosen.</summary>
    protected const string Off =
        """{"accountCurrency":"USD","available":50,"fallback":"MainBalance","quota":null,"quotaLots":[],"bonus":{"balance":0,"available":0},"wallet":null,"main":{"balance":50,"available":50}}""";

    /// <summary>The answer of an accounting service that keeps AI money apart, with every part filled.</summary>
    protected const string On =
        """
        {"accountCurrency":"USD","available":87.5,"fallback":"MainBalance","quota":{"balance":18,"available":17.5},
         "quotaLots":[{"operationId":7,"amount":30,"remaining":18,"startsAt":"2026-12-01T09:00:00Z","expiresAt":"2027-01-01T09:00:00Z"}],
         "bonus":{"balance":0,"available":0},"wallet":{"balance":20,"available":20},"main":{"balance":50,"available":50}}
        """;

    /// <summary>A 400 of the accounting service that refuses a change for a reason of its own.</summary>
    protected const string Refusal = """{"title":"Bad request","status":400,"code":"bad_request","detail":"No AI service group is chosen"}""";

    /// <summary>A transfer as the accounting service confirms it.</summary>
    protected const string Transfer = """{"operationId":9,"amount":5.25,"currency":"USD","quantity":1}""";

    /// <summary>A body that is no JSON at all, as a proxy in front of the service sends it.</summary>
    protected const string Unreadable = "<html>proxy</html>";

    /// <summary>A success without a body the client could read a result from.</summary>
    protected const string Empty = "null";

    /// <summary>The portal is a customer whose payer is the owner, and the accounting service keeps AI money apart.</summary>
    protected PortalPayments ArrangeAiWalletOn()
    {
        return Payments.Customer(Owner.Email).On(PaymentService.Accounting, "GET", BalanceRoute, On);
    }

    /// <summary>The <c>response</c> of the call as raw JSON; a failure is thrown as an <see cref="ApiException"/>.</summary>
    protected async Task<JsonElement> SendAsync(HttpMethod method, string path, string? body = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await _webApiClient.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new ApiException((int)response.StatusCode, $"{method} {path} failed with {(int)response.StatusCode}", text);
        }

        using var json = JsonDocument.Parse(text);

        return json.RootElement.GetProperty("response").Clone();
    }

    /// <summary>The failure of the call, which has to fail.</summary>
    protected async Task<ApiException> FailureOfAsync(HttpMethod method, string path, string? body = null)
    {
        return await Assert.ThrowsAsync<ApiException>(async () => await SendAsync(method, path, body));
    }

    /// <summary>The <c>sum</c> the portal sent to the accounting service with the one transfer on <paramref name="route"/>.</summary>
    protected decimal SentSum(string route)
    {
        var call = PaymentCalls.Should().ContainSingle(c => c.Route == route).Subject;

        using var body = JsonDocument.Parse(call.Body!);

        return body.RootElement.GetProperty("sum").GetDecimal();
    }
}
