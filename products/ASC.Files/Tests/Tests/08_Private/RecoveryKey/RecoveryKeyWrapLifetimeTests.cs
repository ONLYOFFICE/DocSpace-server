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


namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// The wrap for the recovery key belongs to the file, not to the member who wrote it: it stays when the writer leaves
/// the room, is disabled and deleted, and when the access of the room is cleared.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyWrapLifetimeTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private async Task<Scene> SceneWithAWrapOfTheCreator()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        await _filesClient.Authenticate(Owner);

        return scene;
    }

    private async Task AssertTheWrapIsStillThere(Scene scene)
    {
        await _filesClient.Authenticate(Owner);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).AlreadyWritten.Should().Equal(scene.KeyId);
    }

    [Fact]
    public async Task WriterRemovedFromTheRoom_TheWrapStays()
    {
        var scene = await SceneWithAWrapOfTheCreator();

        await RemoveFromRoom(scene.RoomId, scene.Creator);

        await AssertTheWrapIsStillThere(scene);
    }

    [Fact]
    public async Task WriterDisabledAndDeleted_TheWrapStays()
    {
        var scene = await SceneWithAWrapOfTheCreator();

        await TerminateUser(scene.Creator);
        await _peopleClient.Authenticate(Owner);
        await _userDataApi.StartRemoveAsync(new TerminateRequestDto(scene.Creator.Id), TestContext.Current.CancellationToken);
        var removal = await PollUntil(
            async () => (await _userDataApi.GetRemoveProgressAsync(scene.Creator.Id, TestContext.Current.CancellationToken)).Response,
            progress => progress.IsCompleted,
            TimeSpan.FromSeconds(60));
        removal.IsCompleted.Should().BeTrue();
        removal.Error.Should().BeNullOrEmpty();

        await AssertTheWrapIsStillThere(scene);
    }

    [Fact]
    public async Task AccessOfTheRoomCleared_TheWrapStays()
    {
        var scene = await SceneWithAWrapOfTheCreator();

        (await LeaveStatus(scene.RoomId)).Should().Be(200);
        (await MemberIds(scene.RoomId)).Should().Equal(Owner.Id);

        await AssertTheWrapIsStillThere(scene);
    }
}
