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

    [Theory]
    [InlineData("KnowledgeBase", "Knowledge base")]
    [InlineData("Unknown", "Unknown")]
    public void SourceType_IsShownByItsTitle_AnUnknownOneAsItIs(string sourceType, string title)
    {
        WithCulture(CultureInfo.InvariantCulture, () => ASC.Web.Core.WalletServiceDescriptionManager.GetSourceTypeTitle(sourceType))
            .Should().Be(title);
    }

    // A text added to the neutral resources only would reach the other languages in English.
    [Theory]
    [InlineData("AccountingCustomerOperationServiceDesc_", "refund")]
    [InlineData("AccountingCustomerOperationSourceType_", "KnowledgeBase")]
    public void EveryOperationText_IsTranslatedInEveryCulture(string prefix, string knownKey)
    {
        var keys = Texts.GetResourceSet(CultureInfo.InvariantCulture, true, false)!
            .Cast<System.Collections.DictionaryEntry>()
            .Select(entry => (string)entry.Key)
            .Where(key => key.StartsWith(prefix, StringComparison.Ordinal))
            .ToList();

        keys.Should().Contain(prefix + knownKey);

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
