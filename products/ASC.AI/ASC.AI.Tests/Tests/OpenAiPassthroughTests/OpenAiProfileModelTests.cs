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

namespace ASC.AI.Tests.Tests.OpenAiPassthroughTests;

/// <summary>
/// The model of a passthrough call. The SDK documents the body as "the model and the credentials come from the profile
/// in the path and must not be sent here", so a body that names no model gets the profile's.
/// </summary>
[Trait("Category", "Passthrough")]
[Trait("Feature", "AI/OpenAiPassthrough")]
public class OpenAiProfileModelTests(AspireAppFixture fixture) : ChatTests.ChatPart3TestBase(fixture)
{
    private static List<string> BodiesTo(StubModelProvider provider, string pathSuffix) =>
        provider.Server.LogEntries
            .Where(entry => entry.RequestMessage?.Path?.EndsWith(pathSuffix, StringComparison.Ordinal) == true)
            .Select(entry => entry.RequestMessage!.Body ?? "")
            .ToList();

    [Fact]
    [Trait("Bug", "84416")]
    public async Task ChatCompletions_BodyWithoutAModel_IsForwardedWithTheModelOfTheProfile()
    {
        // Arrange
        var provider = NewProvider();
        var profile = await CreateCapableProfileAsync(provider, ChatCapabilities);
        var before = BodiesTo(provider, "/chat/completions").Count;
        var request = new Dictionary<string, object>
        {
            ["messages"] = new List<object> { new Dictionary<string, object> { ["role"] = "user", ["content"] = "Reply with the word OK" } },
            ["max_tokens"] = 16
        };

        // Act
        var response = await _aiOpenAiPassthrough.AiOpenaiChatCompletionsWithHttpInfoAsync(profile.Id, request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var forwarded = BodiesTo(provider, "/chat/completions").Skip(before).ToList();
        forwarded.Should().ContainSingle(provider.Describe());
        using var body = JsonDocument.Parse(forwarded[0]);
        body.RootElement.GetProperty("model").GetString().Should().Be(profile.ModelId);
    }

    [Fact]
    [Trait("Bug", "84416")]
    public async Task ImagesGenerations_BodyWithoutAModel_IsAnswered()
    {
        // Arrange
        var provider = NewProvider();
        var profile = await CreateCapableProfileAsync(provider, ImageOnlyCapabilities);

        // Act
        var response = await _aiOpenAiPassthrough.AiOpenaiImagesGenerationsWithHttpInfoAsync(
            profile.Id,
            new Dictionary<string, object> { ["prompt"] = "a red circle" },
            TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        BodiesTo(provider, "/images/generations").Should().ContainSingle(provider.Describe());
    }
}
