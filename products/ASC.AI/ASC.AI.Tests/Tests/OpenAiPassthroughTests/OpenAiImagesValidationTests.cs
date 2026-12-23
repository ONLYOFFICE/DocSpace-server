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
/// <c>POST /api/2.0/ai/openai/{profileId}/v1/images/generations</c>, the OpenAI-compatible passthrough the editor's AI
/// plugin uses: the chat service resolves the profile server-side and forwards the body. Before forwarding, the image
/// route checks the documented fields of a JSON body and answers 400 itself (Bug 84414: a client mistake used to be
/// handed upstream and relayed as 500, then 502), so none of these requests reaches the provider.
/// </summary>
[Trait("Category", "Passthrough")]
[Trait("Feature", "AI/OpenAiPassthrough")]
public class OpenAiImagesValidationTests(AspireAppFixture fixture) : ChatTests.ChatPart3TestBase(fixture)
{
    private const string PromptRequired = "prompt is required and must be a non-empty string";

    private async Task<(StubModelProvider Provider, AiProfile Profile)> NewImageProfileAsync()
    {
        var provider = NewProvider();

        return (provider, await CreateCapableProfileAsync(provider, ImageOnlyCapabilities));
    }

    private static List<string> ImageRequestsOf(StubModelProvider provider) =>
        provider.Server.LogEntries
            .Select(entry => entry.RequestMessage?.Path)
            .Where(path => path?.EndsWith("/images/generations", StringComparison.Ordinal) == true)
            .Select(path => path!)
            .ToList();

    [Fact]
    [Trait("Bug", "84414")]
    public async Task ImagesGenerations_PromptOfTheWrongType_Answers400WithTheOpenAiError()
    {
        var (provider, profile) = await NewImageProfileAsync();

        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _aiOpenAiPassthrough.AiOpenaiImagesGenerationsAsync(
                profile.Id,
                new Dictionary<string, object> { ["prompt"] = 123 },
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain(PromptRequired).And.Contain("invalid_request_error");
        ImageRequestsOf(provider).Should().BeEmpty("the route refused the body before the provider was asked");
    }

    // Raw: a body that is not a JSON object cannot be built from the typed request.
    [Theory]
    [Trait("Bug", "84414")]
    [InlineData("{bad json")]
    [InlineData("[]")]
    [InlineData("")]
    [InlineData("null")]
    public async Task ImagesGenerations_BodyThatIsNotAJsonObject_Answers400(string body)
    {
        var (provider, profile) = await NewImageProfileAsync();

        using var response = await new RawApiClient(_aiChatClient).PostRawAsync(
            $"/api/2.0/ai/openai/{profile.Id}/v1/images/generations", body, TestContext.Current.CancellationToken);

        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(400, content);
        content.Should().Contain("invalid_request_error").And.Contain("The request body must be a JSON object");
        ImageRequestsOf(provider).Should().BeEmpty("the route refused the body before the provider was asked");
    }
}
