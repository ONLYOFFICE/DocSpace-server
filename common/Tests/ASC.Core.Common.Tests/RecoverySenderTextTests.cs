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
/// The text a query looks for in a stored file key to tell who issued it: characters of the base64 that hold bytes of the
/// sender's id and nothing else.
/// </summary>
public class RecoverySenderTextTests
{
    [Fact]
    public void TheText_IsTheOneAKeyOfTheSenderHolds()
    {
        var sender = Guid.NewGuid();

        RecoveryKeyManager.SenderTextOf(sender).Should().Be(TextIn(KeyOf(sender)));
        RecoveryKeyManager.IsWrapOf(KeyOf(sender), sender).Should().BeTrue("the key has the layout the server reads");
    }

    [Fact]
    public void AnIdThatDiffersInOneOfItsLast15Bytes_HasAnotherText()
    {
        var bytes = RandomNumberGenerator.GetBytes(16);
        var key = KeyOf(new Guid(bytes, bigEndian: true));

        for (var i = 1; i < 16; i++)
        {
            var other = bytes.ToArray();
            other[i] ^= 1;
            RecoveryKeyManager.SenderTextOf(new Guid(other, bigEndian: true)).Should().NotBe(TextIn(key), "byte {0} differs", i);
        }
    }

    private static string TextIn(string key) => key.Substring(RecoveryKeyManager.SenderTextStart, RecoveryKeyManager.SenderTextLength);

    private static string KeyOf(Guid sender)
    {
        var bytes = RandomNumberGenerator.GetBytes(RecoveryKeyManager.WrapSize);
        bytes[4] = RecoveryKeyManager.WrapVersion;
        sender.TryWriteBytes(bytes.AsSpan(RecoveryKeyManager.WrapMakerOffset, 16), bigEndian: true, out _);

        return Convert.ToBase64String(bytes);
    }
}
