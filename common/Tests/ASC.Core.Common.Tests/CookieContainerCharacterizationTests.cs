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
/// How <see cref="CookieContainer"/> takes a cookie that has a name and a value only, the way the API
/// classes of the generated C# SDK build the cookie of an API key (see the httpclient ApiClient.mustache
/// of ASC.Api.Documentation): the generated ApiClient adds it for the URI of the request, because the
/// container refuses it on its own.
/// </summary>
public class CookieContainerCharacterizationTests
{
    private static readonly Uri _request = new("http://portal.example.com/api/2.0/oauth2/clients?limit=5");

    [Fact]
    public void Add_CookieWithoutDomain_ThrowsArgumentException()
    {
        var container = new CookieContainer();

        var add = () => container.Add(new Cookie("x-signature", "signature-value"));

        add.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddForUri_CookieWithoutDomain_IsSentToThatUri()
    {
        var container = new CookieContainer();

        container.Add(_request, new Cookie("x-signature", "signature-value"));

        container.GetCookieHeader(_request).Should().Be("x-signature=signature-value");
    }
}
