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

namespace ASC.AI.Tests.Tests.AgentsTests;

/// <summary>
/// Helpers for the AI project as the TypeScript suite's "agent" (<c>agents.*.spec.ts</c>): a room of type
/// <c>AiProjectRoom</c> created and changed through the shared <c>files/rooms</c> routes, with one model of its own
/// (<c>GET|PUT files/rooms/{id}/model</c>). The Files client is signed in as whoever acts; a helper that must act as
/// the Owner says so.
/// </summary>
public abstract class AgentTestBase(AspireAppFixture fixture) : ChatTests.ChatProjectTestBase(fixture)
{
    /// <summary>The route of a project's model; raw, for the bodies the typed request cannot carry.</summary>
    protected static string ModelRoute(int projectId) => $"api/2.0/files/rooms/{projectId}/model";

    protected RawApiClient FilesRaw => new(FilesHttpClient);

    /// <summary>A member of the given type, a guest through the activation path of <c>InviteGuest</c>.</summary>
    protected async Task<User> NewMemberAsync(EmployeeType type) =>
        type == EmployeeType.Guest
            ? await InviteGuest(TestContext.Current.CancellationToken)
            : await InviteContact(type, TestContext.Current.CancellationToken);

    /// <summary>Signs the Files client in as <paramref name="user"/> (anonymous for <c>null</c>).</summary>
    protected async Task ActAsync(User? user) => await FilesHttpClient.Authenticate(user);

    /// <summary>Creates a project with the given title as the Owner; returns its room id.</summary>
    protected async Task<int> CreateTitledProjectAsync(string title)
    {
        await FilesHttpClient.Authenticate(Owner);

        return await CreateAiProjectAsync(title);
    }

    /// <summary>The ids of the projects the AI rooms section lists to the caller.</summary>
    protected async Task<List<int>> ListedAgentIdsAsync()
    {
        var content = (await RoomsApi.GetRoomsFolderAsync(
            type: [RoomType.AiProjectRoom],
            searchArea: SearchArea.AiHub,
            count: 100,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        return content.Folders.OfType<FolderDto>().Select(folder => folder.Id).ToList();
    }

    /// <summary>The ids of the rooms the Rooms section lists to the caller.</summary>
    protected async Task<List<int>> ListedRoomIdsAsync()
    {
        var content = (await RoomsApi.GetRoomsFolderAsync(
            searchArea: SearchArea.Active,
            count: 100,
            cancellationToken: TestContext.Current.CancellationToken)).Response;

        return content.Folders.OfType<FolderDto>().Select(folder => folder.Id).ToList();
    }

    /// <summary>The room as the Owner reads it.</summary>
    protected async Task<FolderDto> RoomInfoAsOwnerAsync(int roomId)
    {
        await ActAsync(Owner);

        return (await RoomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>The status of reading the model as the caller; 200 when it answers.</summary>
    protected Task<int> ModelReadStatusAsync(int projectId) =>
        StatusOfAsync(async () => await RoomsAiApi.GetProjectModelAsync(projectId, TestContext.Current.CancellationToken));

    /// <summary>The status of selecting <paramref name="profile"/> as the model, as the caller; 200 when it is accepted.</summary>
    protected Task<int> ModelWriteStatusAsync(int projectId, AiProfile profile) =>
        StatusOfAsync(async () => await AgentsTests.AiProjects.SetModelAsync(RoomsAiApi, projectId, profile.Id));
}
