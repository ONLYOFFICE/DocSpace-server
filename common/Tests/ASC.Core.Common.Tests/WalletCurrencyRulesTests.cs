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

/// <summary>The decisions of <see cref="WalletCurrencyRules"/> about the currency of a wallet.</summary>
public class WalletCurrencyRulesTests
{
    [Theory]
    // the account decides, whatever is open for new accounts now
    [InlineData("EUR", "EUR", "USD", true)]
    [InlineData("USD", "EUR", "USD", false)]
    [InlineData("eur", "EUR", "USD", false)]
    // no account: the open currencies decide
    [InlineData("USD", null, "USD", true)]
    [InlineData("USD", "", "USD", true)]
    [InlineData("EUR", null, "USD", false)]
    [InlineData(null, null, "USD", false)]
    public void AcceptsDeposit_AccountOrOpenCurrency_Decides(string? currency, string? accountCurrency, string openCurrency, bool expected)
    {
        WalletCurrencyRules.AcceptsDeposit(currency!, accountCurrency!, [openCurrency]).Should().Be(expected);
    }

    [Theory]
    [InlineData("10", "0.9", "9")]
    [InlineData("10", "0.90001", "9.01")]
    [InlineData("0.01", "0.5", "0.01")]
    [InlineData("0", "0.9", "0")]
    public void Convert_AnyRate_RoundsUpToCents(string amount, string rate, string expected)
    {
        WalletCurrencyRules.Convert(Money(amount), Money(rate)).Should().Be(Money(expected));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Convert_RateNotAboveZero_Throws(int rate)
    {
        var convert = () => WalletCurrencyRules.Convert(10m, rate);

        convert.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TotalOf_PlanWithAnAddOn_IsThePlanTimesItsQuantity()
    {
        var total = WalletCurrencyRules.TotalOf(
        [
            (Service(additional: false), 3, Eur(18m)),
            (Service(additional: true), 100, Eur(0.12m))
        ]);

        total.Should().Be(Eur(54m));
    }

    // the first row is priced also when it is an add-on, as the quotas are added up
    [Fact]
    public void TotalOf_AddOnFirst_IsCounted()
    {
        WalletCurrencyRules.TotalOf([(Service(additional: true), 2, Eur(5m)), (Service(additional: false), 3, Eur(18m))])
            .Should().Be(Eur(64m));
    }

    [Fact]
    public void TotalOf_PlanThatIsNotAWalletService_IsUnknown()
    {
        WalletCurrencyRules.TotalOf([(new TenantQuota(-1), 3, Eur(18m)), (Service(additional: true), 1, Eur(5m))]).Should().BeNull();
    }

    [Fact]
    public void TotalOf_TwoCurrenciesOrNoRows_IsUnknown()
    {
        WalletCurrencyRules.TotalOf([(Service(additional: false), 1, Eur(18m)), (Service(additional: false), 1, new WalletPrice(20m, "USD", "$"))])
            .Should().BeNull();
        WalletCurrencyRules.TotalOf([]).Should().BeNull();
    }

    [Theory]
    [InlineData(1.5, "EUR", 2.0, "EUR", 3.5, "EUR")]
    [InlineData(1.5, "EUR", null, null, null, null)]
    [InlineData(null, null, 2.0, "EUR", null, null)]
    [InlineData(1.5, "EUR", 2.0, "USD", null, null)]
    [InlineData(1.5, null, 2.0, null, null, null)]
    public void MergeAccountAmounts_AmountAndCurrency_ComeTogetherOrNotAtAll(double? first, string? firstCurrency, double? second, string? secondCurrency, double? expected, string? expectedCurrency)
    {
        var (amount, currency) = WalletCurrencyRules.MergeAccountAmounts(
        [
            new CustomerServiceUsage { AccountAmount = (decimal?)first, AccountCurrency = firstCurrency },
            new CustomerServiceUsage { AccountAmount = (decimal?)second, AccountCurrency = secondCurrency }
        ]);

        amount.Should().Be((decimal?)expected);
        currency.Should().Be(expectedCurrency);
    }

    [Fact]
    public void InOrderOf_ServiceListsAnotherOrder_KeepsTheOrderOfTheCodes()
    {
        List<Currency> listed = [new() { Id = 1, Code = "EUR" }, new() { Id = 2, Code = "GBP" }, new() { Id = 3, Code = "USD" }];

        WalletCurrencyRules.InOrderOf(["USD", "XXX", "EUR"], listed).Select(c => c.Code).Should().Equal("USD", "EUR");
    }

    // decimals are no attribute arguments, and a double would bring its own rounding error
    private static decimal Money(string value)
    {
        return decimal.Parse(value, CultureInfo.InvariantCulture);
    }

    private static TenantQuota Service(bool additional)
    {
        return new TenantQuota(-2) { Wallet = true, Additional = additional };
    }

    private static WalletPrice Eur(decimal value)
    {
        return new WalletPrice(value, "EUR", "€");
    }

    // The payer need not be able to read the balance, so the refusal is where they learn the currency.
    [Theory]
    [InlineData(new[] { "EUR" }, "Unsupported currency. Use EUR")]
    [InlineData(new[] { "USD", "EUR" }, "Unsupported currency. Use one of: USD, EUR")]
    [InlineData(new string[0], "Unsupported currency")]
    public void UnsupportedCurrencyMessage_NamesWhatIsAccepted(string[] accepted, string expected)
    {
        WalletCurrencyRules.UnsupportedCurrencyMessage(accepted).Should().Be(expected);
    }

    // The currency of the account is the right one, and is refused all the same while the wallet has no sub-account in it.
    [Theory]
    [InlineData("EUR", new[] { "USD", "EUR" }, "Unsupported currency. Use EUR")]
    [InlineData("EUR", new[] { "USD" }, "Unsupported currency. The wallet has no sub-account in EUR, the currency of its account")]
    [InlineData("EUR", null, "Unsupported currency. The wallet has no sub-account in EUR, the currency of its account")]
    [InlineData(null, new[] { "USD" }, "Unsupported currency. Use USD")]
    [InlineData(null, null, "Unsupported currency. The wallet has no sub-account")]
    public void AutoTopUpRefusal_SaysWhatIsMissing(string? accountCurrency, string[]? subAccounts, string expected)
    {
        var balance = new Balance { AccountCurrency = accountCurrency, SubAccounts = subAccounts?.Select(currency => new SubAccount { Currency = currency }).ToList() };

        WalletCurrencyRules.AutoTopUpRefusal(balance).Should().Be(expected);
    }
}
