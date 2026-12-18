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

namespace ASC.Socket.Server;

/// <summary>
/// The few JavaScript rules the ported hub depends on, so that the bodies the services send are answered as
/// common/ASC.Socket.IO answered them: a missing property is <c>undefined</c>, a template string writes values the
/// way <c>String(value)</c> does, and a condition tests truthiness. Numbers are written as JavaScript writes the
/// integers and plain decimals the services send; an exponent form (1e21, 1e-7) is not reproduced.
/// </summary>
public static class JsValue
{
    /// <summary>The property of an object, or <c>undefined</c> (default) for a missing property or a non-object.</summary>
    public static JsonElement Get(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) ? property : default;

    public static bool IsUndefined(JsonElement value) => value.ValueKind == JsonValueKind.Undefined;

    /// <summary>JavaScript truthiness: undefined, null, false, 0, NaN and "" are false.</summary>
    public static bool IsTruthy(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False => false,
        JsonValueKind.String => value.GetString()!.Length > 0,
        JsonValueKind.Number => value.TryGetDouble(out var number) && number != 0 && !double.IsNaN(number),
        _ => true
    };

    /// <summary><c>String(value)</c>, as a template literal writes it into a room name.</summary>
    public static string ToJsString(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined => "undefined",
        JsonValueKind.Null => "null",
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number => NumberToJsString(value),
        JsonValueKind.Array => string.Join(",", value.EnumerateArray().Select(e =>
            e.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? "" : ToJsString(e))),
        _ => "[object Object]"
    };

    private static string NumberToJsString(JsonElement value)
    {
        // An integer is written as it came; JSON.parse would turn 1.0 into 1 and 1e3 into 1000.
        if (value.TryGetInt64(out var integer))
        {
            return integer.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var number = value.GetDouble();
        return number == Math.Floor(number) && Math.Abs(number) < 1e21
            ? number.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            : number.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary><c>Number.isInteger(value) &amp;&amp; value &gt; 0</c>: a JSON number with no fraction, above zero.</summary>
    public static bool IsPositiveInteger(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) &&
        double.IsFinite(number) && number > 0 && number == Math.Floor(number);

    /// <summary>
    /// <c>regex.test(value ?? "")</c>: the regex runs on <c>String(value)</c>, and on the empty string for undefined
    /// and null.
    /// </summary>
    public static bool Test(Regex regex, JsonElement value) =>
        regex.IsMatch(value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? "" : ToJsString(value));

    /// <summary>
    /// Writes a value as <c>JSON.stringify</c> writes an array element: <c>undefined</c> becomes <c>null</c>.
    /// </summary>
    public static void WriteElement(Utf8JsonWriter writer, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            writer.WriteNullValue();
        }
        else
        {
            value.WriteTo(writer);
        }
    }

    /// <summary>Whether the value may be an id: a finite number, or a string of at most <paramref name="maxLength"/> characters.</summary>
    public static bool IsId(JsonElement value, int maxLength) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!.Length <= maxLength,
        JsonValueKind.Number => value.TryGetDouble(out var number) && double.IsFinite(number),
        _ => false
    };

    /// <summary>Writes an id (<see cref="IsId"/>) from its value, not from the text it came in: a number may come with any count of digits.</summary>
    public static void WriteId(Utf8JsonWriter writer, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            writer.WriteStringValue(value.GetString());
        }
        else if (value.TryGetInt64(out var integer))
        {
            writer.WriteNumberValue(integer);
        }
        else
        {
            writer.WriteNumberValue(value.GetDouble());
        }
    }

    /// <summary>Writes a property as <c>JSON.stringify</c> writes an object member: <c>undefined</c> leaves it out.</summary>
    public static void WriteProperty(Utf8JsonWriter writer, string name, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Undefined)
        {
            writer.WritePropertyName(name);
            value.WriteTo(writer);
        }
    }
}
