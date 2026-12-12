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

namespace ASC.AI.Tests.Tests.ScopeTests;

/// <summary>
/// The scopes of the public routes that send a request to a model or search provider with a key the portal keeps:
/// the OpenAI-compatible route of a profile, the web-search routes of the editor's plugin and the chat operations
/// that ask the model before they store anything. Calling the provider takes <c>ai:write</c>; with <c>ai:read</c>
/// the request is refused and the provider is not called. On API keys, each answer also checked by what the provider
/// received.
/// </summary>
/// <remarks>
/// The providers are the stubs of the test's own, so the chat service calls them itself and not through the portal's
/// gateway, and the scope is asked with <c>POST internal/ai/modelCalls</c> before the call.
/// </remarks>
[Trait("Category", "Permissions")]
[Trait("Feature", "AI/Scopes")]
public class AiScopeProviderCallTests(AspireAppFixture fixture) : ScopeTestBase(fixture)
{
    private const string ModelCallsPath = "/internal/ai/modelCalls";

    [Theory]
    [InlineData("ai:read", 403, 0)]
    [InlineData("*:read", 403, 0)]
    [InlineData("ai:write", 200, 1)]
    public async Task ChatCompletions_CallTheProviderOnlyWithTheWriteScope(string scope, int expectedStatus, int expectedCalls)
    {
        // Arrange: a profile of a third-party provider, created by the owner; the question carries a marker of its own,
        // since creating the profile has sent the provider requests too
        using var provider = new StubModelProvider();
        var profile = await CreateProfileOnAsync(provider);
        var question = $"scope-{Guid.NewGuid():N}";
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, scope));

        // Act
        var status = await StatusOfAsync(() => _aiOpenAiPassthrough.AiOpenaiChatCompletionsAsync(
            profile.Id,
            new Dictionary<string, object>
            {
                ["model"] = StubModelProvider.ModelId,
                ["messages"] = new[] { new Dictionary<string, object> { ["role"] = "user", ["content"] = question } }
            },
            TestContext.Current.CancellationToken));

        // Assert
        status.Should().Be(expectedStatus);
        provider.CompletionRequestBodies.Count(body => body.Contains(question, StringComparison.Ordinal))
            .Should().Be(expectedCalls, provider.Describe());
    }

    [Theory]
    [InlineData("search", "ai:read", 403, 0)]
    [InlineData("search", "*:read", 403, 0)]
    [InlineData("search", "ai:write", 200, 1)]
    [InlineData("contents", "ai:read", 403, 0)]
    [InlineData("contents", "*:read", 403, 0)]
    [InlineData("contents", "ai:write", 200, 1)]
    public async Task WebSearch_CallsTheProviderOnlyWithTheWriteScope(string route, string scope, int expectedStatus, int expectedCalls)
    {
        // Arrange: a search provider of the portal's own, stored by the owner with its key
        using var provider = new WebSearchTests.WebSearchProviderStub();
        var stored = await _aiWebSearch.AiWebSearchSetActiveConfigAsync(
            new AiWebSearchSetActiveConfigRequest(new AiWebSearchConfig(
                WebSearchTests.WebSearchTestBase.StubProvider, WebSearchTests.WebSearchTestBase.StubKey, provider.BaseUrl)),
            TestContext.Current.CancellationToken);
        stored.Success.Should().BeTrue();
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, scope));

        // Act
        var status = await StatusOfAsync(() => route == "search"
            ? _aiWebSearch.AiWebSearchPassthroughSearchAsync(
                new Dictionary<string, object> { ["engine"] = "exa", ["query"] = "ONLYOFFICE Docs", ["numResults"] = 1 },
                TestContext.Current.CancellationToken)
            : _aiWebSearch.AiWebSearchPassthroughContentsAsync(
                new Dictionary<string, object> { ["engine"] = "exa", ["urls"] = new[] { "https://example.com" } },
                TestContext.Current.CancellationToken));

        // Assert
        var path = route == "search" ? WebSearchTests.WebSearchProviderStub.SearchPath : WebSearchTests.WebSearchProviderStub.ContentsPath;
        status.Should().Be(expectedStatus);
        provider.CallsTo(path).Should().HaveCount(expectedCalls, provider.Describe());
    }

    [Theory]
    [InlineData("send", "ai:read", 403, 0)]
    [InlineData("send", "ai:write", 200, 1)]
    [InlineData("send-custom", "ai:read", 403, 0)]
    [InlineData("send-custom", "ai:write", 200, 1)]
    [InlineData("open-or-create", "ai:read", 403, 0)]
    [InlineData("open-or-create", "ai:write", 200, 1)]
    [InlineData("regenerate-title", "ai:read", 403, 0)]
    [InlineData("regenerate-title", "ai:write", 200, 1)]
    public async Task ChatOperation_AsksTheModelOnlyWithTheWriteScope(string operation, string scope, int expectedStatus, int expectedCalls)
    {
        // Arrange: the portal's only profile, on a provider of the test's own; the key's owner has a thread whose
        // one message carries the marker the title is generated from
        using var provider = new StubModelProvider();
        var profile = await CreateProfileOnAsync(provider);
        var marker = $"scope-{Guid.NewGuid():N}";
        var user = await InviteKeyOwnerAsync();
        await _aiChatClient.Authenticate(user);
        var thread = await CreateThreadAsync("Autotest scope thread", profile.Id);
        if (operation == "regenerate-title")
        {
            await AppendUserMessageAsync(thread.ThreadId, marker);
        }

        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, scope));

        // Act
        var status = await StatusOfAsync(() => operation switch
        {
            "send" => _aiChat.AiSendAsync(
                new AiSendRequest(AiActionType.Chat, BuildUserMessage(marker)), TestContext.Current.CancellationToken),
            "send-custom" => _aiChat.AiSendCustomAsync(
                new AiSendCustomRequest(false, "Answer briefly.", BuildUserMessage(marker), profileId: profile.Id),
                TestContext.Current.CancellationToken),
            "open-or-create" => _aiThreads.AiThreadsOpenOrCreateAsync(
                new AiThreadsOpenOrCreateRequest(profile: profile, profileId: profile.Id, firstMessage: BuildUserMessage(marker)),
                TestContext.Current.CancellationToken),
            _ => _aiThreads.AiThreadsRegenerateTitleAsync(
                new AiThreadsRegenerateTitleRequest(thread.ThreadId, profile), TestContext.Current.CancellationToken)
        });

        // Assert
        status.Should().Be(expectedStatus);
        provider.CompletionRequestBodies.Count(body => body.Contains(marker, StringComparison.Ordinal))
            .Should().Be(expectedCalls, provider.Describe());
    }

    /// <remarks>Raw on purpose: the storage routes are not published, so the SDK does not describe them.</remarks>
    [Theory]
    [InlineData("ai:read", 403)]
    [InlineData("ai:write", 204)]
    [InlineData("files:write", 403)]
    public async Task ModelCallsRoute_AnswersOnlyTheWriteScope(string scope, int expectedStatus)
    {
        // Arrange
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiClient, await CreateKeyAsync(user, scope));

        // Act
        using var response = await _ai.PostAsync(ModelCallsPath, new { }, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);
    }

    [Fact]
    public async Task ModelCallsRoute_RefusesACallWithoutCredentials()
    {
        // Arrange
        await _aiClient.Authenticate(null);

        // Act
        using var response = await _ai.PostAsync(ModelCallsPath, new { }, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(401);
    }

    [Fact]
    public async Task ModelCallsRoute_AnswersASessionOfAGuest()
    {
        // Arrange: the route checks the scope only; who may use the AI is decided by the routes called after it
        var guest = await InviteGuest(TestContext.Current.CancellationToken);
        await _aiClient.Authenticate(guest);

        // Act
        using var response = await _ai.PostAsync(ModelCallsPath, new { }, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(204);
    }
}
