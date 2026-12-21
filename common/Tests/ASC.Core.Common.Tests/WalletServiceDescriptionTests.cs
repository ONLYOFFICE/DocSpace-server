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
/// How a wallet movement without a service is described in the operations history and report.
/// </summary>
public class WalletServiceDescriptionTests
{
    private const string DescriptionPrefix = "AccountingCustomerOperationServiceDesc_";

    private static System.Resources.ResourceManager Texts => ASC.Web.Core.PublicResources.Resource.ResourceManager;

    // The accounting service sends a refund with no service and with a quantity of its own, which is not a number of
    // units of anything.
    [Fact]
    public void Refund_IsDescribedWithoutAQuantity()
    {
        var operation = new Operation { Service = null, Quantity = 1, Credit = 0, Debit = 5, Type = OperationType.Refund };

        var (description, unit, quantity) = WithCulture(CultureInfo.InvariantCulture,
            () => ASC.Web.Core.WalletServiceDescriptionManager.GetServiceDescriptionAndUom(operation, null));

        description.Should().Be("Refund");
        unit.Should().BeNull();
        quantity.Should().Be(0);
    }

    // The accounting service sends the AI transfers with no service and the AI quota with the service it is sold under.
    [Theory]
    [InlineData(OperationType.AiCredit, null, "AI wallet top-up", 0)]
    [InlineData(OperationType.AiDebit, null, "Return from the AI wallet", 0)]
    [InlineData(OperationType.AiPurchase, "some-quota", "AI quota", 20)]
    [InlineData(OperationType.AiQuotaExpiration, "some-quota", "AI quota expiration", 0)]
    public void AiMoney_IsDescribedByItsKind(OperationType type, string? service, string expected, int expectedQuantity)
    {
        var operation = new Operation { Service = service, Quantity = 20, Debit = 20, Type = type };

        var (description, unit, quantity) = WithCulture(CultureInfo.InvariantCulture,
            () => ASC.Web.Core.WalletServiceDescriptionManager.GetServiceDescriptionAndUom(operation, null));

        description.Should().Be(expected);
        unit.Should().BeNull();
        quantity.Should().Be(expectedQuantity);
    }

    // A transfer is described by its kind on both sides, whatever service the accounting service gives it: the money
    // coming into the AI wallet (a credit) as well as leaving the wallet (a debit), and its type is left as it came.
    [Theory]
    [InlineData(OperationType.AiCredit, 20, 0, "AI wallet top-up")]
    [InlineData(OperationType.AiCredit, 0, 20, "AI wallet top-up")]
    [InlineData(OperationType.AiDebit, 20, 0, "Return from the AI wallet")]
    [InlineData(OperationType.AiDebit, 0, 20, "Return from the AI wallet")]
    public void AiTransfer_EitherSideWithAService_IsDescribedByItsKind(OperationType type, decimal credit, decimal debit, string expected)
    {
        var operation = new Operation { Service = "ai-tools", Quantity = 20, Credit = credit, Debit = debit, Type = type };

        var (description, _, quantity) = WithCulture(CultureInfo.InvariantCulture,
            () => ASC.Web.Core.WalletServiceDescriptionManager.GetServiceDescriptionAndUom(operation, null));

        description.Should().Be(expected);
        quantity.Should().Be(0);
        operation.Type.Should().Be(type);
    }

    // A description added to the neutral texts only would reach the other languages in English.
    [Fact]
    public void EveryOperationDescription_IsTranslatedInEveryCulture()
    {
        var keys = Texts.GetResourceSet(CultureInfo.InvariantCulture, true, false)!
            .Cast<System.Collections.DictionaryEntry>()
            .Select(entry => (string)entry.Key)
            .Where(key => key.StartsWith(DescriptionPrefix, StringComparison.Ordinal))
            .ToList();

        keys.Should().Contain(DescriptionPrefix + "refund");

        // The cultures the texts are translated into: one folder with a satellite assembly per culture.
        var cultures = Directory.GetDirectories(AppContext.BaseDirectory)
            .Where(directory => File.Exists(Path.Combine(directory, "ASC.Web.Core.resources.dll")))
            .Select(directory => CultureInfo.GetCultureInfo(Path.GetFileName(directory)))
            .ToList();

        cultures.Select(culture => culture.Name).Should().Contain(["de", "ru"],
            "the satellite assemblies of ASC.Web.Core are next to the tests");

        var missing = cultures
            .Select(culture => (Culture: culture, Set: Texts.GetResourceSet(culture, true, false)))
            .SelectMany(pair => keys.Where(key => pair.Set?.GetString(key) == null).Select(key => $"{pair.Culture.Name}: {key}"))
            .ToList();

        missing.Should().BeEmpty();
    }

    private static T WithCulture<T>(CultureInfo culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = culture;

        try
        {
            return action();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
