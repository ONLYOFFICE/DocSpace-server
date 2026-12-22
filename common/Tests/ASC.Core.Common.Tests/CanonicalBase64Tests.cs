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
/// The one canonical spelling of base64: padded, no white space, the unused bits of the last character zero, and the
/// number of bytes within the bounds asked for.
/// </summary>
public class CanonicalBase64Tests
{
    [Theory]
    [InlineData("AQI=", 2, true)]
    [InlineData("AQJ=", 2, false)]
    [InlineData("AQI", 2, false)]
    [InlineData(" AQI=", 2, false)]
    [InlineData("AQ I=", 2, false)]
    [InlineData("AQI=", 1, false)]
    [InlineData("AQI=", 3, false)]
    [InlineData("", 0, false)]
    [InlineData(null, 2, false)]
    [InlineData("not base64", 7, false)]
    public void Is_AcceptsOnlyTheCanonicalSpellingOfThatLength(string? value, int length, bool expected)
    {
        CanonicalBase64.Is(value, length).Should().Be(expected);
    }

    [Fact]
    public void TryDecode_AcceptsEachLengthWithinTheBounds_AndNothingOutside()
    {
        var oneByte = Convert.ToBase64String([1]);
        var fourBytes = Convert.ToBase64String([1, 2, 3, 4]);
        var fiveBytes = Convert.ToBase64String([1, 2, 3, 4, 5]);

        CanonicalBase64.TryDecode(oneByte, 1, 4, out var decoded).Should().BeTrue();
        decoded.Should().Equal(1);
        CanonicalBase64.TryDecode(fourBytes, 1, 4, out decoded).Should().BeTrue();
        decoded.Should().Equal(1, 2, 3, 4);
        CanonicalBase64.TryDecode(fiveBytes, 1, 4, out decoded).Should().BeFalse();
        decoded.Should().BeNull();
        CanonicalBase64.TryDecode(oneByte, 2, 4, out _).Should().BeFalse();
        CanonicalBase64.TryDecode("AQ I=", 1, 4, out _).Should().BeFalse();
    }

    /// <summary>What the helper relies on: Convert decodes a value with white space in it.</summary>
    [Fact]
    public void Convert_SkipsWhiteSpace()
    {
        Convert.TryFromBase64String("AQ I=", new byte[4], out var written).Should().BeTrue();
        written.Should().Be(2);
    }
}
