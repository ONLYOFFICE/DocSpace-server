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
/// The scopes of the storage routes of the AI service (<c>/internal/ai/*</c>), which the chat service calls with the
/// caller's credentials and where the scope check runs: a GET takes <c>ai:read</c> or <c>ai:write</c>, a POST, PUT,
/// PATCH or DELETE only <c>ai:write</c>, and the scope of another area none of them. Each refusal is also checked
/// by what it left unchanged.
/// </summary>
/// <remarks>Raw on purpose: the storage routes are not published, so the SDK does not describe them.</remarks>
[Trait("Category", "Permissions")]
[Trait("Feature", "AI/Scopes")]
public class AiScopeStorageRouteTests(AspireAppFixture fixture) : ScopeTestBase(fixture)
{
    private const string TitleBefore = "Autotest scope thread";
    private const string TitleAfter = "Autotest scope thread renamed";

    [Theory]
    [InlineData("ai:read", 200)]
    [InlineData("ai:write", 200)]
    [InlineData("files:read", 403)]
    public async Task Get_ListsTheThreadsOnlyWithAnAiScope(string scope, int expectedStatus)
    {
        // Arrange
        var (user, thread) = await CreateOwnerWithThreadAsync();
        SignInWithBearer(_aiClient, await CreateKeyAsync(user, scope));

        // Act
        using var response = await _ai.GetAsync($"{ThreadsPath}?count={DefaultPageCount}", TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);

        if (expectedStatus == 200)
        {
            var page = await _ai.ReadAsync<ThreadsPageDto>(response, TestContext.Current.CancellationToken);
            page.Items.Select(t => t.Id).Should().Equal(thread.Id);
        }
    }

    [Theory]
    [InlineData("ai:read", 403, 1)]
    [InlineData("ai:write", 200, 2)]
    public async Task Post_CreatesAThreadOnlyWithTheWriteScope(string scope, int expectedStatus, int expectedThreads)
    {
        // Arrange
        var (user, _) = await CreateOwnerWithThreadAsync();
        SignInWithBearer(_aiClient, await CreateKeyAsync(user, scope));

        // Act
        using var response = await _ai.PostAsync(ThreadsPath, new { title = TitleAfter }, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);
        (await ReadThreadsAsAsync(user)).Should().HaveCount(expectedThreads);
    }

    [Theory]
    [InlineData("ai:read", 403, TitleBefore)]
    [InlineData("ai:write", 204, TitleAfter)]
    public async Task Put_RenamesAThreadOnlyWithTheWriteScope(string scope, int expectedStatus, string expectedTitle)
    {
        // Arrange
        var (user, thread) = await CreateOwnerWithThreadAsync();
        SignInWithBearer(_aiClient, await CreateKeyAsync(user, scope));

        // Act
        using var response = await _ai.PutAsync($"{ThreadsPath}/{thread.Id}", new { title = TitleAfter }, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);
        (await ReadThreadsAsAsync(user)).Select(t => t.Title).Should().Equal(expectedTitle);
    }

    [Theory]
    [InlineData("ai:read", 403, false)]
    [InlineData("ai:write", 204, true)]
    public async Task Patch_TouchesAThreadOnlyWithTheWriteScope(string scope, int expectedStatus, bool expectedMoved)
    {
        // Arrange: the stored date is read back, since it keeps whole seconds and the answer to the creation does not;
        // a minute ahead of it, so the move shows
        var (user, thread) = await CreateOwnerWithThreadAsync();
        var storedDate = (await ReadThreadsAsAsync(user)).Single().LastEditDate;
        var lastEditDate = storedDate + 60_000;
        SignInWithBearer(_aiClient, await CreateKeyAsync(user, scope));

        // Act
        using var response = await _ai.PatchAsync($"{ThreadsPath}/{thread.Id}/touch", new { lastEditDate }, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);
        (await ReadThreadsAsAsync(user)).Select(t => t.LastEditDate).Should().Equal(expectedMoved ? lastEditDate : storedDate);
    }

    [Theory]
    [InlineData("ai:read", 403, 1)]
    [InlineData("ai:write", 204, 0)]
    public async Task Delete_RemovesAThreadOnlyWithTheWriteScope(string scope, int expectedStatus, int expectedThreads)
    {
        // Arrange
        var (user, thread) = await CreateOwnerWithThreadAsync();
        SignInWithBearer(_aiClient, await CreateKeyAsync(user, scope));

        // Act
        using var response = await _ai.DeleteAsync($"{ThreadsPath}/{thread.Id}", TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(expectedStatus);
        (await ReadThreadsAsAsync(user)).Should().HaveCount(expectedThreads);
    }

    /// <summary>A User and the one thread they created in their own session, before any key is used.</summary>
    private async Task<(User User, ThreadDto Thread)> CreateOwnerWithThreadAsync()
    {
        var user = await InviteKeyOwnerAsync();
        await _aiClient.Authenticate(user);

        return (user, await CreateThreadInternalAsync(TitleBefore));
    }

    /// <summary>The user's threads as their own session sees them, whatever the key was allowed.</summary>
    private async Task<List<ThreadDto>> ReadThreadsAsAsync(User user)
    {
        await _aiClient.Authenticate(user);

        return await ReadAllThreadsInternalAsync();
    }
}
