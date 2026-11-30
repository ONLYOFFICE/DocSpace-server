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
/// <c>GET|PUT files/rooms/{id}/model</c>: the one model of an AI project. A project starts without one, the Owner
/// selects it and replaces it, it cannot be cleared, and a profile that is malformed is refused with the project
/// keeping its model. The unknown profile, the image-only profile, an Instructions room and an empty profile id are in
/// <c>AiProjectModelTests</c> (Files) and <c>ChatProjectModelTests</c>.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "AI/Agents")]
public class AgentModelTests(AspireAppFixture fixture) : AgentTestBase(fixture)
{
    [Fact]
    public async Task SetModel_OwnerSelectsItAndReadsItBack()
    {
        // Arrange
        var (_, chat) = await NewChatModelAsync();
        var projectId = await CreateProjectAsync();

        // Act
        var set = (await RoomsAiApi.SetProjectModelAsync(projectId, new UpdateAiProjectModelRequest(Guid.Parse(chat.Id)), TestContext.Current.CancellationToken)).Response;

        // Assert
        set.ProfileId.Should().Be(Guid.Parse(chat.Id));
        (await ProjectModelAsync(projectId)).Should().Be(chat.Id);
    }

    [Fact]
    public async Task SetModel_ASecondModelReplacesTheFirst()
    {
        // Arrange
        var (_, first) = await NewChatModelAsync();
        var (_, second) = await NewChatModelAsync();
        var projectId = await CreateProjectOnAsync(first);

        // Act
        await SetProjectModelAsync(projectId, second);

        // Assert
        (await ProjectModelAsync(projectId)).Should().Be(second.Id);
    }

    // Raw: the typed request carries the profile id as a required constructor parameter, so a body without one and a
    // profile id that is not a UUID cannot be built.
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"profileId":"not-a-uuid"}""")]
    public async Task SetModel_BodyThatNamesNoProfile_Returns400AndTheProjectKeepsItsModel(string body)
    {
        // Arrange
        var (_, chat) = await NewChatModelAsync();
        var projectId = await CreateProjectOnAsync(chat);

        // Act
        using var response = await FilesRaw.PutRawAsync(ModelRoute(projectId), body, TestContext.Current.CancellationToken);

        // Assert
        ((int)response.StatusCode).Should().Be(400, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        (await ProjectModelAsync(projectId)).Should().Be(chat.Id, "the model cannot be cleared");
    }

    [Fact]
    public async Task GetAndSetModel_RoomThatDoesNotExist_Returns404()
    {
        // Arrange
        const int unknownRoomId = 999_999_999;
        var (_, chat) = await NewChatModelAsync();
        await ActAsync(Owner);

        // Act
        var read = await ModelReadStatusAsync(unknownRoomId);
        var write = await ModelWriteStatusAsync(unknownRoomId, chat);

        // Assert
        read.Should().Be(404, "GET model of an unknown room");
        write.Should().Be(404, "PUT model of an unknown room");
    }

    [Fact]
    public async Task GetAndSetModel_AiSwitchedOff_AreRefusedAndTheModelIsKept()
    {
        // Arrange: the read answers 200 first, so the 403 is the switch and not a refusal for another reason.
        var (_, first) = await NewChatModelAsync();
        var (_, second) = await NewChatModelAsync();
        var projectId = await CreateProjectOnAsync(first);
        (await ModelReadStatusAsync(projectId)).Should().Be(200);

        // Act
        await SwitchPortalAiOffAsync();
        var read = await PollUntilAsync(() => ModelReadStatusAsync(projectId), status => status == 403);
        var write = await ModelWriteStatusAsync(projectId, second);
        await SetPortalAiAccessAsync(true);
        var restored = await PollUntilAsync(() => ModelReadStatusAsync(projectId), status => status == 200);

        // Assert
        read.Should().Be(403, "the model is unreadable while AI is off");
        write.Should().Be(403, "and cannot be changed");
        restored.Should().Be(200);
        (await ProjectModelAsync(projectId)).Should().Be(first.Id, "the refused write changed nothing");
    }

    /// <summary>Repeats <paramref name="read"/> until <paramref name="until"/> holds or ten seconds pass; returns the last answer.</summary>
    private static async Task<int> PollUntilAsync(Func<Task<int>> read, Func<int, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var status = await read();

            if (until(status) || DateTime.UtcNow >= deadline)
            {
                return status;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
