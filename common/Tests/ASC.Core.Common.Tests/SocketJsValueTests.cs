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

[Trait("Category", "Socket")]
public class SocketJsValueTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Theory]
    [InlineData("null", false)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("\"\"", false)]
    [InlineData("[]", true)]
    [InlineData("{}", true)]
    [InlineData("\"0\"", true)]
    [InlineData("-1", true)]
    public void Truthiness_is_that_of_javascript(string json, bool expected)
    {
        JsValue.IsTruthy(Parse(json)).Should().Be(expected);
        JsValue.IsTruthy(default).Should().BeFalse("undefined is falsy");
    }

    [Theory]
    [InlineData("\"DIR-1\"", "DIR-1")]
    [InlineData("10", "10")]
    [InlineData("1.5", "1.5")]
    [InlineData("null", "null")]
    [InlineData("true", "true")]
    [InlineData("[1,\"a\",null]", "1,a,")]
    [InlineData("{\"a\":1}", "[object Object]")]
    public void Template_string_writes_values_as_javascript_does(string json, string expected)
    {
        JsValue.ToJsString(Parse(json)).Should().Be(expected);
        JsValue.ToJsString(default).Should().Be("undefined");
    }

    [Fact]
    public void Missing_property_is_left_out_of_an_object_and_null_in_an_argument_list()
    {
        var body = Parse("{\"a\":1}");
        var eventArray = SocketRouter.EventArray("e", w =>
        {
            w.WriteStartObject();
            JsValue.WriteProperty(w, "a", JsValue.Get(body, "a"));
            JsValue.WriteProperty(w, "b", JsValue.Get(body, "b"));
            w.WriteEndObject();
        });
        var argumentList = SocketRouter.EventArray("e", w => JsValue.WriteElement(w, JsValue.Get(body, "b")));

        eventArray.Should().Be("[\"e\",{\"a\":1}]");
        argumentList.Should().Be("[\"e\",null]");
    }
}
