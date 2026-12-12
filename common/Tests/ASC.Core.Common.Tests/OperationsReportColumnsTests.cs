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
/// The columns of the wallet operations report file. The billing stack, which has the payment stubs, runs no document
/// builder, so the file itself is not built here: the tests read the header row and the values of a row of one layout,
/// which the script lays out as they are.
/// </summary>
public class OperationsReportColumnsTests
{
    private static string Credit => ASC.Web.Core.PublicResources.Resource.AccountingCustomerOperationCredit;
    private static string BonusCredit => ASC.Web.Core.PublicResources.Resource.AccountingCustomerOperationBonusCredit;
    private static string Debit => ASC.Web.Core.PublicResources.Resource.AccountingCustomerOperationDebit;
    private static string BonusDebit => ASC.Web.Core.PublicResources.Resource.AccountingCustomerOperationBonusDebit;
    private static string Currency => ASC.Web.Core.PublicResources.Resource.AccountingCustomerOperationCurrency;

    // The credit columns belong to the report of the whole wallet: any name in the filter leaves them out.
    [Theory]
    [InlineData(true)]
    [InlineData(true, new string[0])]
    [InlineData(false, new[] { "ai-tools" })]
    [InlineData(false, new[] { "ai-tools", "ai-tools-byok" })]
    [InlineData(false, new[] { "ai-search" })]
    [InlineData(false, new[] { "backup" })]
    [InlineData(false, new[] { "backup", "ai-search" })]
    public void HasCreditColumns_OnlyWithoutAServiceFilter(bool expected, string[]? serviceName = null)
    {
        OperationsReportBuilder.HasCreditColumns(serviceName?.ToList()!).Should().Be(expected);
    }

    // Every layout the builder can ask for: with and without the credit columns, for an AI service or not,
    // with and without the token breakdown.
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void Columns_AnyLayout_HaveTheCreditHeadersOnlyWhenAsked(bool withCreditColumns, bool isAiService, bool withTokens)
    {
        var headers = Headers(Layout(withCreditColumns, isAiService, withTokens));

        headers.Contains(Credit).Should().Be(withCreditColumns);
        headers.Contains(BonusCredit).Should().Be(withCreditColumns);
        headers.Should().Contain([Debit, BonusDebit, Currency]);
        headers.Should().OnlyHaveUniqueItems();
    }

    // A column left out of the header and not of the rows would shift every value after it: the debit, its
    // bonus part and the currency are read back under their own headers.
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void RowValues_AnyLayout_StandUnderTheirHeaders(bool withCreditColumns, bool isAiService, bool withTokens)
    {
        var layout = Layout(withCreditColumns, isAiService, withTokens);
        var headers = Headers(layout);
        var charge = new Operation
        {
            Date = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc),
            Debit = 1.5m,
            Currency = "USD",
            Sources = [new OperationSource { SubAccount = OperationSource.BonusSubAccount, Amount = 0.5m }, new OperationSource { SubAccount = 1, Amount = 1m }]
        };

        var values = layout.GetRowValues(charge, "dd.MM.yyyy");

        values.Should().HaveCount(headers.Count);
        values[headers.IndexOf(Debit)].Value.Should().Be("1.5");
        values[headers.IndexOf(BonusDebit)].Value.Should().Be("0.5");
        values[headers.IndexOf(Currency)].Value.Should().Be("USD");
    }

    // The report of the whole wallet still shows a top-up with its bonus part under the credit headers.
    [Fact]
    public void RowValues_WithCreditColumns_PutACreditUnderItsHeaders()
    {
        var layout = Layout(withCreditColumns: true, isAiService: false, withTokens: false);
        var headers = Headers(layout);
        var bonusCredit = new Operation { Credit = 10m, Currency = "USD", Sources = [new OperationSource { SubAccount = OperationSource.BonusSubAccount, Amount = 10m }] };

        var values = layout.GetRowValues(bonusCredit, "dd.MM.yyyy");

        values[headers.IndexOf(Credit)].Value.Should().Be("10");
        values[headers.IndexOf(BonusCredit)].Value.Should().Be("10");
        values[headers.IndexOf(Debit)].Value.Should().Be("0");
    }

    private static OperationsReportBuilder.ReportLayout Layout(bool withCreditColumns, bool isAiService, bool withTokens)
    {
        return new OperationsReportBuilder.ReportLayout(withCreditColumns, isAiService, withTokens ? OperationsReportBuilder.GetTokenColumns() : null!);
    }

    private static List<string> Headers(OperationsReportBuilder.ReportLayout layout)
    {
        return layout.GetColumns().Select(column => column.Header).ToList();
    }
}
