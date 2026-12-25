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


namespace ASC.Web.Api.Billing.Tests.Tests.Customer;

/// <summary>
/// The money movements on the wallet (<c>GET payment/customer/operations</c>) and its top-ups
/// (<c>GET payment/customer/deposits</c>): a page read from accounting for a billing customer.
/// </summary>
public class CustomerOperationsTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task GetCustomerOperations_Customer_ReturnsThePageAccountingGives()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/operations",
                """{"collection":[{"date":"2026-10-20T10:00:00Z","service":"ai-tools","description":"Chat","quantity":3,"currency":"USD","credit":0,"debit":1.5}],"offset":5,"limit":10,"totalQuantity":6,"totalPage":1,"currentPage":1}""");

        // Act
        var report = (await _paymentApi.GetCustomerOperationsAsync(offset: 5, limit: 10, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        report.TotalQuantity.Should().Be(6);
        var operation = report.Collection.Should().ContainSingle().Subject;
        operation.Service.Should().Be("ai-tools");
        operation.Quantity.Should().Be(3);
        operation.Debit.Should().Be(1.5);

        var request = PaymentCalls.Should().ContainSingle(call => call.Route == "/customer/by-name/{portalId}/operations").Subject;
        var query = HttpUtility.ParseQueryString(request.Query);
        query["offset"].Should().Be("5");
        query["limit"].Should().Be("10");
    }

    // The service name of the yearly administrators plan is one the filter knows.
    [Fact]
    public async Task GetCustomerOperations_FilterByTheYearlyAdministratorsPlan_AsksAccounting()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/{portalId}/operations",
                """{"collection":[],"offset":0,"limit":25,"totalQuantity":0,"totalPage":0,"currentPage":1}""");

        // Act
        await _paymentApi.GetCustomerOperationsAsync(serviceName: ["adminyear"], cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var request = PaymentCalls.Should().ContainSingle(call => call.Route == "/customer/{portalId}/operations").Subject;
        HttpUtility.ParseQueryString(request.Query).ToString().Should().Contain("adminyear", "the service name reaches accounting");
    }

    // The kind reaches the accounting service under the name it reads, so only the bonus credits come back.
    [Fact]
    public async Task GetCustomerOperations_FilterByBonusCredits_AsksAccountingForThatKindOnly()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/operations",
                """{"collection":[],"offset":0,"limit":25,"totalQuantity":0,"totalPage":0,"currentPage":1}""");

        // Act
        await _paymentApi.GetCustomerOperationsAsync(type: OperationType.GoodwillCredit, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var request = PaymentCalls.Should().ContainSingle(call => call.Route == "/customer/by-name/{portalId}/operations").Subject;
        HttpUtility.ParseQueryString(request.Query).GetValues("operationTypes").Should().Equal("GoodwillCredit");
    }

    [Fact]
    public async Task GetCustomerOperations_ExpiredBonus_IsDescribedAndSplitByItsSources()
    {
        // Arrange: the rest of an expired bonus written off the bonus sub-account, and a charge paid partly by bonuses,
        // both with the parts given with a minus.
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/operations",
                """
                {"collection":[
                  {"date":"2026-10-21T10:00:00Z","service":null,"description":null,"quantity":0,"currency":"USD","credit":0,"debit":4.5,"type":"GoodwillExpiration","sources":[{"subAccount":53,"amount":-4.5}]},
                  {"date":"2026-10-20T10:00:00Z","service":"ai-tools","description":"Chat","quantity":3,"currency":"USD","credit":0,"debit":1.5,"type":"AiDebit","sources":[{"subAccount":53,"amount":-1},{"subAccount":51,"amount":-0.5}]}
                ],"offset":0,"limit":25,"totalQuantity":2,"totalPage":1,"currentPage":1}
                """);

        // Act
        var report = (await _paymentApi.GetCustomerOperationsAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        report.Collection.Should().HaveCount(2);

        var expiration = report.Collection[0];
        expiration.Type.Should().Be(OperationType.GoodwillExpiration);
        expiration.Description.Should().Be("Bonus expiration");
        var expired = expiration.Sources.Should().ContainSingle().Subject;
        expired.IsBonus.Should().BeTrue();
        expired.Amount.Should().Be(4.5);

        // Accounting may give the parts of a charge with a minus; the direction is the movement's debit, so the parts
        // are passed on without their sign.
        var charge = report.Collection[1];
        charge.Sources.Select(s => (s.SubAccount, s.IsBonus, s.Amount)).Should().Equal((53, true, 1.0), (51, false, 0.5));
    }

    /// <remarks>
    /// Defect PG-1 of the register: the display name of the participant came back HTML-encoded.
    /// </remarks>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "PG-1")]
    public async Task GetCustomerOperations_ParticipantNameWithApostrophe_DisplayNameIsPlainText()
    {
        // Arrange
        await _peopleClient.Authenticate(Owner);
        var fakeMember = Initializer.FakerMember.Generate();
        var member = (await _profilesApi.AddMemberAsync(new MemberRequestDto
        {
            CultureName = "en-US",
            Email = fakeMember.Email,
            Password = fakeMember.Password,
            FirstName = "Autotest",
            LastName = "O'Hara",
            Type = EmployeeType.User
        }, TestContext.Current.CancellationToken)).Response;

        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/operations",
                $$"""{"collection":[{"date":"2026-10-20T10:00:00Z","service":"ai-tools","description":"Chat","quantity":3,"currency":"USD","credit":0,"debit":1.5,"participantName":"{{member.Id}}"}],"offset":0,"limit":25,"totalQuantity":1,"totalPage":1,"currentPage":1}""");

        // Act
        var report = (await _paymentApi.GetCustomerOperationsAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        report.Collection.Should().ContainSingle().Which.ParticipantDisplayName.Should().Be("Autotest O'Hara");
    }

    [Fact]
    public async Task GetCustomerOperations_PortalIsNotACustomer_ReturnsNothingWithoutAskingAccounting()
    {
        // Act
        var report = (await _paymentApi.GetCustomerOperationsAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        report.Should().BeNull();
        PaymentCalls.Should().NotContain(call => call.Route == "/customer/by-name/{portalId}/operations");
    }

    [Fact]
    public async Task GetCustomerDeposits_Customer_ReturnsTheTopUpsWithTheirInvoices()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/deposits",
                """{"collection":[{"id":15342,"date":"2026-10-23T11:13:53Z","sum":40.0,"currency":"USD","status":"Completed","paymentRef":"pi_3QabcDEF"},{"id":15343,"date":"2026-10-24T11:13:53Z","sum":20.0,"currency":"USD","status":"Completed","paymentRef":"ch_3QabcDEF"}],"offset":0,"limit":25,"totalQuantity":2,"totalPage":1,"currentPage":1}""");

        // Act
        var report = (await _paymentApi.GetCustomerDepositsAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        report.TotalQuantity.Should().Be(2);
        report.Collection.Select(d => (d.Id, d.Amount, d.HasInvoice)).Should().Equal((15342, 40.0, true), (15343, 20.0, false));
    }

    // The stub answers the same page whatever the filters say, so the test checks the filters on the request that
    // reached accounting, not on the answer.
    [Fact]
    public async Task GetCustomerDeposits_InitiatorAndMetadata_ArePassedToAccounting()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/deposits",
                """{"collection":[],"offset":0,"limit":25,"totalQuantity":0,"totalPage":0,"currentPage":1}""");

        var metadata = new Dictionary<string, string> { ["details"] = "Automatic top up", ["source"] = "promo", ["empty"] = "", ["blank"] = " " };

        // Act
        await _paymentApi.GetCustomerDepositsAsync(status: OperationStatus.Completed, initiator: DepositInitiator.Automatic, metadata: metadata,
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var request = PaymentCalls.Should().ContainSingle(call => call.Route == "/customer/by-name/{portalId}/deposits").Subject;
        var query = HttpUtility.ParseQueryString(request.Query);
        query["status"].Should().Be("Completed");
        query["initiator"].Should().Be("Automatic");
        query["metadata.details"].Should().Be("Automatic top up");
        query["metadata.source"].Should().Be("promo");
        query.AllKeys.Should().NotContain(["metadata.empty", "metadata.blank"], "a pair with an empty or blank value is skipped");
    }

    [Fact]
    public async Task GetCustomerDeposits_Initiator_IsReturnedAsAccountingGivesIt()
    {
        // Arrange: a top-up by a user, one by the portal, and one accounting gives without an initiator.
        Payments.Customer(Owner.Email).Balance(10m)
            .On(PaymentService.Accounting, "GET", "/customer/by-name/{portalId}/deposits",
                """{"collection":[{"id":1,"date":"2026-10-23T11:13:53Z","sum":40.0,"currency":"USD","status":"Completed","initiator":"Manual"},{"id":2,"date":"2026-10-24T11:13:53Z","sum":20.0,"currency":"USD","status":"Completed","initiator":"Automatic"},{"id":3,"date":"2026-10-25T11:13:53Z","sum":10.0,"currency":"USD","status":"Completed"}],"offset":0,"limit":25,"totalQuantity":3,"totalPage":1,"currentPage":1}""");

        // Act
        var report = (await _paymentApi.GetCustomerDepositsAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        report.Collection.Select(d => (d.Id, d.Initiator)).Should().Equal(
            (1L, (DepositInitiator?)DepositInitiator.Manual), (2L, DepositInitiator.Automatic), (3L, null));
    }
}
