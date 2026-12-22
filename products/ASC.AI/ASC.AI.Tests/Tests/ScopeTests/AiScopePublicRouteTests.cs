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
/// The scopes of the public AI routes (<c>/api/2.0/ai/*</c>, the chat service), on API keys: <c>ai:read</c> opens an
/// operation that only reads the AI storage, <c>ai:write</c> every such operation, and the scope of another area opens
/// none of them; an operation that calls only the Files API is decided by the scopes of that area.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "AI/Scopes")]
public class AiScopePublicRouteTests(AspireAppFixture fixture) : ScopeTestBase(fixture)
{
    [Fact]
    public async Task ReadScope_ListsTheThreads()
    {
        // Arrange: the key's owner has one thread, created in their own session
        var profile = await GetDefaultProfileAsync();
        var user = await InviteKeyOwnerAsync();
        await _aiChatClient.Authenticate(user);
        var thread = await CreateThreadAsync("Autotest scope thread", profile.Id);
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, "ai:read"));

        // Act
        var threads = await _aiThreads.AiThreadsListAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        threads.Select(t => t.ThreadId).Should().Equal(thread.ThreadId);
    }

    [Fact]
    public async Task ReadScope_CannotCreateAThread()
    {
        // Arrange
        var profile = await GetDefaultProfileAsync();
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, "ai:read"));

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await CreateThreadAsync("Autotest refused thread", profile.Id));

        // Assert
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Forbidden");
        await _aiChatClient.Authenticate(user);
        (await _aiThreads.AiThreadsListAsync(cancellationToken: TestContext.Current.CancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task WriteScope_CreatesAndListsAThread()
    {
        // Arrange
        var profile = await GetDefaultProfileAsync();
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, "ai:write"));

        // Act
        var thread = await CreateThreadAsync("Autotest scope thread", profile.Id);
        var threads = await _aiThreads.AiThreadsListAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        threads.Select(t => t.ThreadId).Should().Equal(thread.ThreadId);
    }

    [Fact]
    public async Task FilesReadScope_CannotListTheThreads()
    {
        // Arrange
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, "files:read"));

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _aiThreads.AiThreadsListAsync(cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Forbidden");
    }

    [Fact]
    public async Task FilesAndRoomsScopes_ReadTheKnowledgeFoldersWithoutAnAiScope()
    {
        // Arrange: the operation calls only the Files API, so no call of it reaches the scope check of the AI storage
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, "files:read", "rooms:read"));

        // Act
        var folders = await _aiContext.AiContextGetKnowledgeFoldersAsync(TestContext.Current.CancellationToken);

        // Assert: the User has no Knowledge room, the answer is the list without one
        folders.SelectMany(folder => folder.Rooms ?? []).Should().BeEmpty();
    }

    [Fact]
    public async Task AiScopes_CannotReadTheKnowledgeFolders()
    {
        // Arrange
        var user = await InviteKeyOwnerAsync();
        SignInWithBearer(_aiChatClient, await CreateKeyAsync(user, "ai:read", "ai:write"));

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _aiContext.AiContextGetKnowledgeFoldersAsync(TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Forbidden");
    }
}
