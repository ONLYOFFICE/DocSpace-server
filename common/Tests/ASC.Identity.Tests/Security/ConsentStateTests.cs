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

using ASC.Identity.Authorization;
using ASC.Security.Cryptography;

using FluentAssertions;

using Microsoft.Extensions.Configuration;

namespace ASC.Identity.Tests.Security;

public class ConsentStateTests
{
    private static readonly ConsentRequest _request = new("?response_type=code&client_id=a&redirect_uri=https%3A%2F%2Fexample.com&scope=files%3Aread", Guid.NewGuid(), 1, new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Value_IsReadBackByAnotherInstanceWithTheSameMachineKey()
    {
        var value = State("key-1").Protect(_request);

        State("key-1").Unprotect(value).Should().Be(_request);
        value.Should().MatchRegex("^[A-Za-z0-9_-]+$");
    }

    [Fact]
    public void Value_OfAnotherMachineKey_IsRefused()
    {
        State("key-2").Unprotect(State("key-1").Protect(_request)).Should().BeNull();
    }

    /// <summary>Each value has a nonce of its own: two values of one request share nothing an observer could compare.</summary>
    [Fact]
    public void SameRequest_ProtectedTwice_GivesDifferentValues()
    {
        var state = State("key-1");

        state.Protect(_request).Should().NotBe(state.Protect(_request));
    }

    /// <summary>No byte of the value can be changed into another request: each change is refused.</summary>
    [Fact]
    public void Value_WithAnyByteChanged_IsRefused()
    {
        var state = State("key-1");
        var value = System.Buffers.Text.Base64Url.DecodeFromChars(state.Protect(_request));

        for (var i = 0; i < value.Length; i++)
        {
            var changed = (byte[])value.Clone();
            changed[i] ^= 0x01;

            state.Unprotect(System.Buffers.Text.Base64Url.EncodeToString(changed)).Should().BeNull($"byte {i} was changed");
        }
    }

    private static ConsentState State(string machineKey)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = machineKey })
            .Build();

        return new ConsentState(new MachinePseudoKeys(configuration));
    }
}
