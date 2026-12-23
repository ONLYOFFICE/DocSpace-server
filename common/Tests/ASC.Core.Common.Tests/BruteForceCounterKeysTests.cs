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

/// <summary>The counter of the attempts of a login alone, next to the counter of a login and an address.</summary>
public class BruteForceCounterKeysTests
{
    private const int Tenant = 1;
    private const string Login = "Owner@example.com";

    [Theory]
    [InlineData("")]
    [InlineData("any")]
    [InlineData("127.0.0.1")]
    public void TheCounterOfALoginAlone_SharesNoKey_WithTheCounterOfAnyAddress(string address)
    {
        var alone = BruteForceLoginManager.GetCounterKeys(Tenant, Login, address, anyAddress: true);
        var perAddress = BruteForceLoginManager.GetCounterKeys(Tenant, Login, address, anyAddress: false);

        new[] { alone.Block, alone.History, alone.Lock }.Should().NotIntersectWith([perAddress.Block, perAddress.History, perAddress.Lock]);
    }

    [Fact]
    public void TheCounterOfALoginAlone_IsTheSameFromEveryAddress()
    {
        BruteForceLoginManager.GetCounterKeys(Tenant, Login, "127.0.0.1", anyAddress: true)
            .Should().Be(BruteForceLoginManager.GetCounterKeys(Tenant, Login, "127.0.0.2", anyAddress: true));
    }

    [Fact]
    public void TheCounterOfALoginAlone_IsAnotherInEveryPortal()
    {
        var here = BruteForceLoginManager.GetCounterKeys(Tenant, Login, "127.0.0.1", anyAddress: true);
        var there = BruteForceLoginManager.GetCounterKeys(Tenant + 1, Login, "127.0.0.1", anyAddress: true);

        new[] { here.Block, here.History, here.Lock }.Should().NotIntersectWith([there.Block, there.History, there.Lock]);
    }

    [Fact]
    public void TheCounterOfTheSignIn_KeepsItsKeys()
    {
        BruteForceLoginManager.GetCounterKeys(Tenant, Login, "127.0.0.1", anyAddress: false)
            .Should().Be(("loginblock/owner@example.com/127.0.0.1", "loginsec/owner@example.com/127.0.0.1", "brut_force_127.0.0.1_Owner@example.com"));
    }
}
