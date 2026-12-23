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


namespace ASC.Web.Api.Billing.Tests.Tests.Wallet;

/// <summary>
/// The currency of the automatic top-up (<c>POST payment/topupsettings</c>): the job tops up the sub-account of that
/// currency, so one the wallet has no sub-account in is refused instead of being stored.
/// </summary>
/// <remarks>
/// Defect W5 of the billing spec, bug 85961: the currency was stored unchecked, so <c>XXX</c> or a currency the wallet
/// held no sub-account in switched automatic top-up and the low-balance letter off without a word. The action now
/// compares it with the currencies of the wallet sub-accounts and answers 400 "Unsupported currency".
/// </remarks>
public class TopUpSettingsCurrencyTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Theory]
    [Trait("Bug", "85961")]
    [InlineData("XXX", true)]
    [InlineData("EUR", true)]
    [InlineData("zzz", true)]
    [InlineData("XXX", false)]
    public async Task SetTenantWalletSettings_CurrencyTheWalletHasNoSubAccountIn_ThrowsBadRequestAndKeepsTheSettings(string currency, bool enabled)
    {
        // Arrange: the wallet has a USD sub-account only.
        Payments.Customer(Owner.Email).Balance(10m, "USD");

        // Act
        var exception = await Record.ExceptionAsync(async () => await _paymentApi.SetTenantWalletSettingsAsync(
            new TenantWalletSettingsRequestDto(new SetWalletTopUpSettingsRequest(enabled: enabled, minBalance: 10, upToBalance: 50, currency: currency)),
            TestContext.Current.CancellationToken));

        // Assert
        var stored = (await _paymentApi.GetTenantWalletSettingsAsync(TestContext.Current.CancellationToken)).Response;
        stored.Currency.Should().NotBe(currency, "a top-up in a currency the wallet has no sub-account for can never run");
        stored.Enabled.Should().BeFalse("the refused request must leave the stored settings as they were");

        var apiException = exception.Should().BeOfType<ApiException>().Which;
        apiException.ErrorCode.Should().Be(400);
        apiException.ErrorContent!.ToString().Should().Contain("Unsupported currency");
    }

    [Fact]
    [Trait("Bug", "85961")]
    public async Task SetTenantWalletSettings_CurrencyOfAWalletSubAccount_StoresIt()
    {
        // Arrange: EUR is the only sub-account, so the check has to read the wallet, not a fixed currency.
        Payments.Customer(Owner.Email).Balance(10m, "EUR");

        // Act
        var saved = (await _paymentApi.SetTenantWalletSettingsAsync(
            new TenantWalletSettingsRequestDto(new SetWalletTopUpSettingsRequest(enabled: true, minBalance: 10, upToBalance: 50, currency: "EUR")),
            TestContext.Current.CancellationToken)).Response;

        // Assert
        saved.Currency.Should().Be("EUR");
        saved.Enabled.Should().BeTrue();

        var stored = (await _paymentApi.GetTenantWalletSettingsAsync(TestContext.Current.CancellationToken)).Response;
        stored.Currency.Should().Be("EUR");
        stored.Enabled.Should().BeTrue();
    }
}
