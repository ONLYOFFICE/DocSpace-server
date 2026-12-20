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
/// <c>AccountingClient.GetAllCurrenciesAsync</c> asks the accounting service once and keeps the answer in the
/// <c>"memory"</c> cache; a failed request keeps nothing.
/// </summary>
[Trait("Category", "Caching")]
public class AccountingCurrenciesCacheTests
{
    [Fact]
    public async Task GetAllCurrenciesAsync_AskedTwice_SendsOneRequest()
    {
        // Arrange
        var (client, stub) = PaymentStubs.CreateAccountingClient(_ => PaymentStubs.Reply(HttpStatusCode.OK, "[]"));

        // Act
        var first = await client.GetAllCurrenciesAsync();
        var second = await client.GetAllCurrenciesAsync();

        // Assert
        first.Should().BeEmpty();
        second.Should().BeSameAs(first);
        stub.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task GetAllCurrenciesAsync_AfterARefusedRequest_AsksAgain()
    {
        // Arrange
        var refuse = true;
        var (client, stub) = PaymentStubs.CreateAccountingClient(_ => refuse
            ? PaymentStubs.Reply(HttpStatusCode.PaymentRequired, "")
            : PaymentStubs.Reply(HttpStatusCode.OK, "[]"));

        // Act
        var refused = async () => await client.GetAllCurrenciesAsync();
        await refused.Should().ThrowAsync<AccountingException>();
        var requestsOfTheRefusedCall = stub.CallCount;
        refuse = false;
        var currencies = await client.GetAllCurrenciesAsync();

        // Assert
        currencies.Should().BeEmpty();
        stub.CallCount.Should().BeGreaterThan(requestsOfTheRefusedCall);
    }
}
