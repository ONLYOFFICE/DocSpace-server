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
namespace ASC.AI.Tests.Tests.ScopeTests;

/// <summary>
/// The scopes of the two public routes that call the provider of a stored profile with the key the portal keeps,
/// outside a chat: the connection test takes <c>ai:write</c>, as a chat message does, and the list of the profile's
/// models stays a read. On API keys, each answer also checked by what the provider received.
/// </summary>
/// <remarks>
/// Creating the profile sends the provider requests of its own, so the requests of the call under test are counted
/// from the moment the key is in place.
/// </remarks>
[Trait("Category", "Permissions")]
[Trait("Feature", "AI/Scopes")]
public class AiScopeProfileProbeTests(AspireAppFixture fixture) : ScopeTestBase(fixture)
{
    [Theory]
    [InlineData("ai:read", 403, 0)]
    [InlineData("ai:write", 200, 1)]
    public async Task TestConnection_CallsTheProviderOnlyWithTheWriteScope(string scope, int expectedStatus, int expectedCalls)
    {
        // Arrange: a profile of a third-party provider, created by the owner
        using var provider = new StubModelProvider();
        var profile = await CreateProfileOnAsync(provider);
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, scope));
        var before = provider.Server.LogEntries.Count();

        // Act
        var status = await StatusOfAsync(
            () => _aiProfiles.AiProfilesTestConnectionAsync(profile.Id, TestContext.Current.CancellationToken));

        // Assert
        status.Should().Be(expectedStatus);
        (provider.Server.LogEntries.Count() - before).Should().Be(expectedCalls, provider.Describe());
    }

    [Fact]
    public async Task ListModels_AnswersTheReadScopeFromTheProvider()
    {
        // Arrange: a profile of a third-party provider, created by the owner
        using var provider = new StubModelProvider();
        var profile = await CreateProfileOnAsync(provider);
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, "ai:read"));
        var before = provider.Server.LogEntries.Count();

        // Act
        var models = await _aiProfiles.AiProfilesListModelsAsync(profile.Id, TestContext.Current.CancellationToken);

        // Assert
        models.Select(m => m.Id).Should().Contain(StubModelProvider.ModelId);
        (provider.Server.LogEntries.Count() - before).Should().Be(1, provider.Describe());
    }
}
