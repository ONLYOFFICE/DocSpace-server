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


namespace ASC.Web.Api.Billing.Tests.Tests.AccountingPrices;

/// <summary>
/// The price list of a wallet service (<c>GET payment/accounting/prices/{serviceName}</c>): the service looked up by
/// name in accounting, then its prices.
/// </summary>
public class AccountingServicePricesTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task GetAccountingServicePrices_KnownService_ReturnsItsPrices()
    {
        // Act
        var prices = (await _paymentApi.GetAccountingServicePricesAsync(PaymentServiceStub.CatalogueServiceName, true,
            TestContext.Current.CancellationToken)).Response;

        // Assert
        var price = prices.Should().ContainSingle().Subject;
        price.ServiceId.Should().Be(PaymentServiceStub.CatalogueServiceId);
        price.ServicePrice.Should().Be((double)PaymentServiceStub.CataloguePrice);
        price.TimeUnit.Should().Be(PriceTimeUnit.Minute);
    }

    /// <summary>
    /// The accounting service answers 404 for a name it does not know. That is the caller's input, and it came back as
    /// 500; the endpoint answers 404 now, as <c>GET payment/walletservice</c> does for a service it does not sell.
    /// </summary>
    [Fact]
    public async Task GetAccountingServicePrices_ServiceAccountingDoesNotKnow_Returns404()
    {
        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.GetAccountingServicePricesAsync("no-such-service", true, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(404);
        exception.ErrorContent!.ToString().Should().Contain("Service could not be found");
    }

    [Theory]
    [InlineData(PaymentServiceStub.FailingServiceName, 502)]
    [InlineData(PaymentServiceStub.RefusedServiceName, 500)]
    public async Task GetAccountingServicePrices_AccountingGivesNoPrices_Throws(string serviceName, int expected)
    {
        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _paymentApi.GetAccountingServicePricesAsync(serviceName, true, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(expected);
    }
}
