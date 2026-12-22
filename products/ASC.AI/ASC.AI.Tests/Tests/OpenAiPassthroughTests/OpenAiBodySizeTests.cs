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
/// The size of the body the OpenAI-compatible passthrough takes (<c>POST /api/2.0/ai/openai/{profileId}/v1/...</c>).
/// A profile on a third-party provider (the stub here) keeps the generous 100 MiB ceiling, and the image route refuses a
/// JSON body over 2 MiB with 413 instead of forwarding it unchecked: its body is a prompt and a few options, never an
/// image (Bug 84414). Sizes sit well on each side of the limits and are not pinned to the byte.
/// </summary>
/// <remarks>
/// Not ported: the 28 MiB cap and the leak of the stack trace and the gateway host behind it (Bug 84415) belong to the
/// ONLYOFFICE provider, reached through the AI service and the external AI gateway, which this stand does not have.
/// </remarks>
[Trait("Category", "Passthrough")]
[Trait("Feature", "AI/OpenAiPassthrough")]
public class OpenAiBodySizeTests(AspireAppFixture fixture) : ChatTests.ChatPart3TestBase(fixture)
{
    private const int Megabyte = 1_000_000;

    private static int RequestsTo(StubModelProvider provider, string pathSuffix) =>
        provider.Server.LogEntries.Count(entry => entry.RequestMessage?.Path?.EndsWith(pathSuffix, StringComparison.Ordinal) == true);

    [Fact]
    public async Task ImagesGenerations_BodyOfOneAndAHalfMegabytes_IsReadAndForwarded()
    {
        // Arrange
        var provider = NewProvider();
        var profile = await CreateCapableProfileAsync(provider, ImageOnlyCapabilities);
        var request = new Dictionary<string, object> { ["model"] = StubModelProvider.ModelId, ["prompt"] = new string('x', (int)(1.5 * Megabyte)) };

        // Act
        var response = await _aiOpenAiPassthrough.AiOpenaiImagesGenerationsWithHttpInfoAsync(profile.Id, request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        RequestsTo(provider, "/images/generations").Should().Be(1, provider.Describe());
    }

    [Fact]
    public async Task ImagesGenerations_BodyOf29Megabytes_Answers413AndTheProviderIsNotAsked()
    {
        // Arrange
        var provider = NewProvider();
        var profile = await CreateCapableProfileAsync(provider, ImageOnlyCapabilities);
        var request = new Dictionary<string, object> { ["model"] = StubModelProvider.ModelId, ["prompt"] = new string('x', 29 * Megabyte) };

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _aiOpenAiPassthrough.AiOpenaiImagesGenerationsAsync(profile.Id, request, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(413);
        exception.ErrorContent!.ToString().Should().Contain("Request body too large").And.Contain("invalid_request_error");
        RequestsTo(provider, "/images/generations").Should().Be(0, "the route refused the body before the provider was asked");
    }

    [Fact]
    public async Task ChatCompletions_BodyOf29Megabytes_IsReadAndForwarded()
    {
        // Arrange: a chat body carries vision data, so it is capped only by the provider's ceiling.
        var provider = NewProvider();
        var profile = await CreateCapableProfileAsync(provider, ChatCapabilities);
        var request = new Dictionary<string, object>
        {
            ["model"] = StubModelProvider.ModelId,
            ["messages"] = new List<object> { new Dictionary<string, object> { ["role"] = "user", ["content"] = new string('x', 29 * Megabyte) } }
        };
        var before = RequestsTo(provider, "/chat/completions");

        // Act
        var response = await _aiOpenAiPassthrough.AiOpenaiChatCompletionsWithHttpInfoAsync(profile.Id, request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        RequestsTo(provider, "/chat/completions").Should().Be(before + 1, provider.Describe());
    }
}
