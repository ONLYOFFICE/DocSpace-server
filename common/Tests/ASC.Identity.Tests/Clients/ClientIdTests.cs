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

namespace ASC.Identity.Tests.Clients;

/// <summary>Which strings name a client: every operation of the application API reads the id of its route through this.</summary>
public class ClientIdTests
{
    private const string ClientId = "0f8fad5b-d9cb-469f-a165-70867728950e";

    [Theory]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e")]
    [InlineData("0F8FAD5B-D9CB-469F-A165-70867728950E")]
    [InlineData("0f8fad5bd9cb469fa16570867728950e")]
    [InlineData("{0f8fad5b-d9cb-469f-a165-70867728950e}")]
    [InlineData("(0f8fad5b-d9cb-469f-a165-70867728950e)")]
    public void AnySpellingOfTheGuid_IsTheIdTheServiceWrites(string spelling)
    {
        ClientService.TryNormalizeClientId(spelling, out var normalized).Should().BeTrue();

        normalized.Should().Be(ClientId);
        ClientService.IsCanonicalClientId(normalized).Should().BeTrue();
        ClientService.NormalizeClientId(spelling).Should().Be(ClientId);
    }

    [Theory]
    [InlineData("not-an-id")]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950")]
    [InlineData("")]
    [InlineData(null)]
    public void WhatIsNoGuid_NamesNoClient(string? value)
    {
        ClientService.TryNormalizeClientId(value!, out var normalized).Should().BeFalse();

        normalized.Should().BeNull();
    }
}
