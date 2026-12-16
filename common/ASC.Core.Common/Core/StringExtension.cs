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

namespace System;

public static class StringExtension
{
    private static readonly Regex _reStrict = new(@"^(([^<>()[\]\\.,;:\s@\""]+"
                                                  + @"(\.[^<>()[\]\\.,;:\s@\""]+)*)|(\"".+\""))@((\[[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}"
                                                  + @"\.[0-9]{1,3}\])|(([a-zA-Z\-0-9]+\.)+[a-zA-Z]{2,}))$");


    /// <summary>
    /// The comparison <see cref="CompareNaturalLegacy"/> makes, without its allocations: the legacy code built a
    /// string of every character it compared and of every run of digits. A run of digits that holds a digit outside
    /// ASCII goes to the legacy code as a whole, which decides what such a title does.
    /// </summary>
    internal static int CompareNatural(string x, string y)
    {
        var compareInfo = CultureInfo.InvariantCulture.CompareInfo;
        var xIndex = 0;
        var yIndex = 0;

        while (xIndex < x.Length)
        {
            if (yIndex >= y.Length)
            {
                return 1;
            }

            var xChar = x[xIndex];
            var yChar = y[yIndex];

            if (char.IsDigit(xChar) && char.IsDigit(yChar))
            {
                if (!TryReadDigits(x, ref xIndex, out var xValue) || !TryReadDigits(y, ref yIndex, out var yValue))
                {
                    return CompareNaturalLegacy(x, y);
                }

                var difference = xValue.CompareTo(yValue);
                if (difference != 0)
                {
                    return difference;
                }
            }
            else
            {
                if (xChar != yChar)
                {
                    var difference = compareInfo.Compare(x.AsSpan(xIndex, 1), y.AsSpan(yIndex, 1), CompareOptions.IgnoreCase);
                    if (difference != 0)
                    {
                        return difference;
                    }
                }

                xIndex++;
                yIndex++;
            }
        }

        return yIndex < y.Length ? -1 : 0;
    }

    /// <summary>
    /// Reads the run of digits at <paramref name="index"/> as a number, <see cref="long.MaxValue"/> when it does not
    /// fit, and moves the index past the run. False when the run holds a digit outside ASCII.
    /// </summary>
    private static bool TryReadDigits(string value, ref int index, out long number)
    {
        number = 0;
        var overflow = false;

        while (index < value.Length && char.IsDigit(value[index]))
        {
            var c = value[index];
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }

            var digit = c - '0';
            if (overflow || number > (long.MaxValue - digit) / 10)
            {
                overflow = true;
            }
            else
            {
                number = number * 10 + digit;
            }

            index++;
        }

        if (overflow)
        {
            number = long.MaxValue;
        }

        return true;
    }

    /// <summary>The comparison as it was written first; kept for the titles <see cref="CompareNatural"/> hands over.</summary>
    internal static int CompareNaturalLegacy(string x, string y)
    {
        var xIndex = 0;
        var yIndex = 0;

        while (xIndex < x.Length)
        {
            if (yIndex >= y.Length)
            {
                return 1;
            }

            if (char.IsDigit(x[xIndex]) && char.IsDigit(y[yIndex]))
            {
                var xBuilder = new StringBuilder();
                while (xIndex < x.Length && char.IsDigit(x[xIndex]))
                {
                    xBuilder.Append(x[xIndex++]);
                }

                var yBuilder = new StringBuilder();
                while (yIndex < y.Length && char.IsDigit(y[yIndex]))
                {
                    yBuilder.Append(y[yIndex++]);
                }

                long xValue;
                try
                {
                    xValue = Convert.ToInt64(xBuilder.ToString());
                }
                catch (OverflowException)
                {
                    xValue = long.MaxValue;
                }

                long yValue;
                try
                {
                    yValue = Convert.ToInt64(yBuilder.ToString());
                }
                catch (OverflowException)
                {
                    yValue = long.MaxValue;
                }

                int difference;
                if ((difference = xValue.CompareTo(yValue)) != 0)
                {
                    return difference;
                }
            }
            else
            {
                int difference;
                if ((difference = string.Compare(x[xIndex].ToString(CultureInfo.InvariantCulture), y[yIndex].ToString(CultureInfo.InvariantCulture), StringComparison.InvariantCultureIgnoreCase)) != 0)
                {
                    return difference;
                }

                xIndex++;
                yIndex++;
            }
        }

        if (yIndex < y.Length)
        {
            return -1;
        }

        return 0;
    }

    /// <param name="str"></param>
    extension(string str)
    {
        public string HtmlEncode()
        {
            return !string.IsNullOrEmpty(str) ? HttpUtility.HtmlEncode(str) : str;
        }

        /// <summary>
        /// Replace ' on ′
        /// </summary>
        /// <returns></returns>
        public string ReplaceSingleQuote()
        {
            return str?.Replace('\'', '′');
        }

        public bool TestEmailRegex()
        {
            str = (str ?? "").Trim();
            return !string.IsNullOrEmpty(str) && _reStrict.IsMatch(str);
        }

        public bool TestEmailPunyCode()
        {
            var toTest = _reStrict.Match(str);
            return toTest.Groups.Values.Distinct().Select(r => r.Value).Where(r => !string.IsNullOrEmpty(r)).Any(TestPunnyCode);
        }

        public bool TestUrlPunyCode()
        {
            return Uri.TryCreate(str, UriKind.RelativeOrAbsolute, out var uri) && TestPunnyCode(uri.DnsSafeHost);
        }

        public bool TestPunnyCode()
        {
            var idn = new IdnMapping();

            try
            {
                var punyCode = idn.GetAscii(str.TrimStart('.'));
                var domain2 = idn.GetUnicode(punyCode);

                if (!string.Equals(punyCode, domain2))
                {
                    return true;
                }
            }
            catch (ArgumentException ex) when (ex.ParamName == "unicode")
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Compares two titles in natural order: runs of digits by their value, other characters one by one,
        /// ignoring case, by the invariant culture.
        /// </summary>
        public int EnumerableComparer(string y)
        {
            return CompareNatural(str, y);
        }

        /// <summary>
        /// Convert standard Base64 to URL-safe Base64
        /// </summary>
        public string Base64ToUrlSafe()
        {
            if (string.IsNullOrEmpty(str))
            {
                return str;
            }

            return str.Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        /// <summary>
        /// Convert URL-safe Base64 to standard Base64
        /// </summary>
        public string Base64FromUrlSafe()
        {
            if (string.IsNullOrEmpty(str))
            {
                return str;
            }

            str = str.Replace('-', '+').Replace('_', '/');

            switch (str.Length % 4)
            {
                case 2: str += "=="; break;
                case 3: str += "="; break;
            }

            return str;
        }
    }
}