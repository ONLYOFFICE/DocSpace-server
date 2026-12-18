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
/// Which failures of the billing client count as a failure of the billing service itself, and which of them a read of
/// an invoice link logs: a failure of the service once per interval of its throttle, a refusal of one request every
/// time, without touching the throttle.
/// </summary>
public class BillingExceptionServiceFailedTests
{
    [Theory]
    [InlineData("500", true)]
    [InlineData("503 with an error message", true)]
    [InlineData("408", true)]
    [InlineData("429", true)]
    [InlineData("no answer", true)]
    [InlineData("503 with an empty body", true)]
    [InlineData("400", false)]
    [InlineData("400 with an empty body", false)]
    [InlineData("200 with an error message", false)]
    public async Task GetInvoiceLink_Failure_IsAServiceFailureOnlyWhenTheOutcomeIsUnknown(string answer, bool serviceFailed)
    {
        var (billingClient, _) = CreateBillingClient(_ => answer switch
        {
            "500" => Reply(HttpStatusCode.InternalServerError, """{"title":"Internal Server Error","status":500}"""),
            "503 with an error message" => Reply(HttpStatusCode.ServiceUnavailable, """{"Message":"error: unavailable"}"""),
            "408" => Reply(HttpStatusCode.RequestTimeout, """{"title":"Request Timeout","status":408}"""),
            "429" => Reply(HttpStatusCode.TooManyRequests, """{"title":"Too Many Requests","status":429}"""),
            "no answer" => TransportFault(),
            "503 with an empty body" => Reply(HttpStatusCode.ServiceUnavailable, ""),
            "400 with an empty body" => Reply(HttpStatusCode.BadRequest, ""),
            "400" => Reply(HttpStatusCode.BadRequest, """{"title":"Bad Request","status":400}"""),
            _ => Reply(HttpStatusCode.OK, """{"Message":"error: something went wrong"}""")
        });

        var exception = await Record.ExceptionAsync(() => billingClient.GetInvoiceLinkAsync("portal-1", "pi_3QabcDEF"));

        exception.Should().BeAssignableTo<BillingException>().Which.ServiceFailed.Should().Be(serviceFailed);
    }

    [Fact]
    public void ShouldLog_ServiceFailure_LogsTheFirstWithinTheInterval()
    {
        var throttle = new WarningThrottle(TimeSpan.FromHours(1));
        var failure = new BillingException("Billing request failed with status code InternalServerError") { ServiceFailed = true };

        failure.ShouldLog(throttle).Should().BeTrue("the first failure of the service is logged");
        failure.ShouldLog(throttle).Should().BeFalse("a repeat within the interval is not");
    }

    // A refusal answers one request: logging it every time, and leaving the throttle alone, keeps it from hiding the
    // start of a failure of the service that follows it.
    [Fact]
    public void ShouldLog_Refusal_LogsEveryTimeAndLeavesTheThrottle()
    {
        var throttle = new WarningThrottle(TimeSpan.FromHours(1));
        var refusal = new BillingException("Billing request failed with status code BadRequest");
        var failure = new BillingException("Billing request failed with status code BadGateway") { ServiceFailed = true };

        refusal.ShouldLog(throttle).Should().BeTrue();
        refusal.ShouldLog(throttle).Should().BeTrue("each refusal is logged");
        failure.ShouldLog(throttle).Should().BeTrue("the refusals before it did not use up the throttle");
    }
}
