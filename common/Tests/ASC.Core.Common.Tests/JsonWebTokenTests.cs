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
/// The token the editors and the document server are handed: its text for a given payload and key, and that signing
/// does not build the JSON metadata of the payload type again on every call.
/// </summary>
public class JsonWebTokenTests
{
    private const string Key = "key-of-the-token-tests";

    private const string KnownObjectToken = "eyJ0eXAiOiJKV1QiLCJhbGciOiJIUzI1NiJ9.eyJ1cmwiOiJodHRwOi8vbG9jYWxob3N0L2ZpbGVoYW5kbGVyLmFzaHg_YWN0aW9uPXN0cmVhbVx1MDAyNmZpbGVpZD03IiwiZmlsZUlkIjo3LCJvcHRpb25zIjp7Ik1vZGUiOiJlZGl0IiwiY291bnQiOjMsImZsYWciOnRydWV9fQ.3FcXTHS42FNOPz719oFOvdTmby74ZDt5vfWdlqDg8NY";
    private const string KnownDictionaryToken = "eyJ0eXAiOiJKV1QiLCJhbGciOiJIUzI1NiJ9.eyJ1cmwiOiJodHRwOi8vbG9jYWxob3N0L2ZpbGUiLCJDb3VudCI6Mywibm90aGluZyI6bnVsbH0.R0nzXzLOXX4FANnpQog0rSdFboGXiRWUsiJMUU6m8yc";

    private sealed class Payload
    {
        public string? Url { get; init; }
        public int FileId { get; init; }
        public string? Nothing { get; init; }
        public Dictionary<string, object>? Options { get; init; }
    }

    private static Payload NewPayload()
    {
        return new Payload
        {
            Url = "http://localhost/filehandler.ashx?action=stream&fileid=7",
            FileId = 7,
            Options = new Dictionary<string, object> { ["Mode"] = "edit", ["count"] = 3L, ["flag"] = true }
        };
    }

    [Fact]
    public void Encode_ObjectPayload_GivesTheKnownToken()
    {
        JsonWebToken.Encode(NewPayload(), Key).Should().Be(KnownObjectToken);
    }

    [Fact]
    public void Encode_DictionaryPayload_GivesTheKnownToken()
    {
        var payload = new Dictionary<string, object> { ["url"] = "http://localhost/file", ["Count"] = 3L, ["nothing"] = null! };

        JsonWebToken.Encode(payload, Key).Should().Be(KnownDictionaryToken);
    }

    [Fact]
    public void Decode_TokenOfEncode_GivesThePayloadBack()
    {
        var json = JsonWebToken.Decode(JsonWebToken.Encode(NewPayload(), Key), Key);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        root.GetProperty("url").GetString().Should().Be("http://localhost/filehandler.ashx?action=stream&fileid=7");
        root.GetProperty("fileId").GetInt32().Should().Be(7);
        root.TryGetProperty("nothing", out _).Should().BeFalse();
        root.GetProperty("options").GetProperty("Mode").GetString().Should().Be("edit");
    }

    [Fact]
    public void Decode_AnotherKey_Throws()
    {
        var token = JsonWebToken.Encode(NewPayload(), Key);

        var act = () => JsonWebToken.Decode(token, Key + "x");

        act.Should().Throw<Exception>();
    }

    [Fact]
    public void Encode_AfterTheFirstCalls_DoesNotBuildThePayloadMetadataAgain()
    {
        var payload = NewPayload();

        for (var i = 0; i < 10; i++)
        {
            JsonWebToken.Encode(payload, Key);
        }

        const int calls = 50;
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < calls; i++)
        {
            JsonWebToken.Encode(payload, Key);
        }

        var perCall = (GC.GetAllocatedBytesForCurrentThread() - before) / calls;

        perCall.Should().BeLessThan(AllocationBound, "options made per call build the metadata of the payload type on each call");
    }

    // Measured on this payload: about 4 KB a call with shared options, about 70 KB with options made per call.
    private const long AllocationBound = 20_000;
}
