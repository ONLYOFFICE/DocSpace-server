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


namespace ASC.Files.Tests.Tests._08_Privacy;

/// <summary>
/// The settings a private room keeps and the ways it cannot be built or extended: what the guide allows to change, deny
/// download, indexing next to an ordinary virtual data room, groups and addresses as members, templates and archive.
/// The refusals per role are in <see cref="PrivateRoomTemplateRefusalTests"/> and <see cref="PrivateRoomLinkAndIndexRefusalTests"/>.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
[SlowClass]
public class PrivateRoomRoomOperationsTests(AspireAppFixture fixture) : PrivateRoomRoomOperationsTestBase(fixture)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SettingsTheGuideAllows_ChangeAPrivateRoom_AndNeverItsTypeOrItsPrivacy(bool populated)
    {
        var room = await OwnerRoom();

        if (populated)
        {
            await UploadBytes(room, MarkedBytes("SETTINGS"));
        }

        var before = (await RoomStateOf(room)).Rest;

        var edited = (await _roomsApi.UpdateRoomAsync(room, new UpdateRoomRequest("Edited private", tags: ["edit"]), TestContext.Current.CancellationToken)).Response;

        edited.Title.Should().Be("Edited private");
        var info = (await _roomsApi.GetRoomInfoAsync(room, TestContext.Current.CancellationToken)).Response;
        info.Tags.Should().BeEquivalentTo(["edit"]);
        info.Private.Should().BeTrue();
        info.RoomType.Should().Be(RoomType.CustomRoom);
        (await RoomStateOf(room)).Rest.Should().Be(before, "the type, the privacy, the members, the files and the keys stay");
    }

    [Fact]
    public async Task DenyDownload_NeverChangesTheTypeThePrivacyTheMembersTheFilesOrTheKeys()
    {
        var member = await KeyedMember(EmployeeType.User);
        var scene = await StagePrivate((member, FileShare.Read));
        var before = await RoomState(scene.RoomId);
        var keys = await RoomKeyHolders(scene.RoomId);

        var status = await Update(scene.RoomId, new UpdateRoomRequest(denyDownload: true));

        status.Should().BeLessThan(500);
        var info = (await _roomsApi.GetRoomInfoAsync(scene.RoomId, TestContext.Current.CancellationToken)).Response;
        info.Private.Should().BeTrue();
        info.RoomType.Should().Be(RoomType.CustomRoom);
        (await RoomKeyHolders(scene.RoomId)).Should().BeEquivalentTo(keys);
        (await Accesses(scene.RoomId)).Should().ContainKey(member.Id);
        (await FileIdsIn(scene.FolderId)).Should().Equal(scene.FileId);

        // Whether the setting applies is not defined; everything else is as it was.
        var state = JsonSerializer.Deserialize<JsonElement>(await RoomState(scene.RoomId));
        var was = JsonSerializer.Deserialize<JsonElement>(before);
        state.GetProperty("Members").ToString().Should().Be(was.GetProperty("Members").ToString());
        state.GetProperty("Files").ToString().Should().Be(was.GetProperty("Files").ToString());
    }

    private sealed record RoomSnapshot(string Title, string Tags, string Rest);

    private async Task<RoomSnapshot> RoomStateOf(int roomId)
    {
        var info = (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response;
        var access = await Accesses(roomId);
        var rest = JsonSerializer.Serialize(new
        {
            info.RoomType,
            info.Private,
            info.Indexing,
            info.DenyDownload,
            info.FilesCount,
            info.FoldersCount,
            Members = access.OrderBy(a => a.Key).Select(a => $"{a.Key}:{a.Value}"),
            Keys = await RoomKeyHolders(roomId)
        });

        return new RoomSnapshot(info.Title, string.Join(",", info.Tags ?? []), rest);
    }

    [Fact]
    public async Task APrivateCustomRoom_CannotBeIndexedOrHaveAnIndexExported_WhereAnOrdinaryVirtualDataRoomCan()
    {
        await _filesClient.Authenticate(Owner);
        var vdr = await CreateVDRRoom("RoomOps VDR control");
        (await Update(vdr.Id, new UpdateRoomRequest(indexing: true))).Should().Be(200, "control: indexing an ordinary virtual data room");
        (await StatusOf(() => _roomsApi.StartRoomIndexExportWithHttpInfoAsync(vdr.Id, TestContext.Current.CancellationToken)))
            .Should().Be(200, "control: exporting an ordinary indexed virtual data room");
        var room = await OwnerRoom();
        var before = await RoomState(room);

        var indexed = await Update(room, new UpdateRoomRequest(indexing: true));
        var exported = await StatusOf(() => _roomsApi.StartRoomIndexExportWithHttpInfoAsync(room, TestContext.Current.CancellationToken));

        indexed.Should().Be(400);
        exported.Should().BeInRange(400, 499);
        (await RoomState(room)).Should().Be(before);
        (await _roomsApi.GetRoomInfoAsync(room, TestContext.Current.CancellationToken)).Response.Indexing.Should().BeFalse();
    }

    [Fact]
    public async Task AGroupAndAnAddressWithNoAccount_AreRefusedAsMembersOfAPrivateRoom()
    {
        var member = await KeyedMember(EmployeeType.User);
        var plain = await CreateCustomRoom("Autotest RoomOps Plain");
        var room = await OwnerRoom();
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto(members: [member.Id], groupManager: Owner.Id, groupName: "RoomOps " + Guid.NewGuid().ToString("N")[..6]),
            TestContext.Current.CancellationToken)).Response;

        // The control: an ordinary room takes the group.
        (await InviteStatus(plain.Id, group.Id, FileShare.Read)).Should().Be(200);
        (await _roomsApi.GetRoomSecurityInfoAsync(plain.Id, ShareFilterType.Group, cancellationToken: TestContext.Current.CancellationToken)).Response
            .Should().Contain(s => s.SharedToGroup != null && s.SharedToGroup.Id == group.Id);

        var before = await RoomState(room);
        var byGroup = await InviteStatus(room, group.Id, FileShare.Read);
        var byMail = await StatusOf(() => _roomsApi.SetRoomSecurityWithHttpInfoAsync(
            room,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Email = "roomops-ext@example.com", Access = FileShare.Read }], Notify = false },
            TestContext.Current.CancellationToken));

        byGroup.Should().BeInRange(400, 499, "a group is not a member of a private room");
        byMail.Should().BeLessThan(500);
        (await RoomState(room)).Should().Be(before, "nobody joined and nothing else changed");
    }

    /// <summary>
    /// The plain files of a template never reach a private room: a private room is not built from a template at all, and
    /// the call answers 400 before anything is created. The same template gives an ordinary room its file.
    /// </summary>
    [Fact]
    public async Task APrivateRoomBuiltFromAnOrdinaryTemplate_IsRefused_AndNoRoomGetsItsPlainFiles()
    {
        await _filesClient.Authenticate(Owner);
        await EnsureEncryptionKeys();
        var source = await CreateCustomRoom("RoomOps source");
        await CreateFile("plain.docx", source.Id);
        await _roomsApi.CreateRoomTemplateAsync(new RoomTemplateDto(source.Id, "RoomOps template"), TestContext.Current.CancellationToken);
        var templateId = await WaitForRoomTemplate();

        async Task<(FolderDto Info, List<FileDto> Files)> FromTemplate(bool @private)
        {
            await _roomsApi.CreateRoomFromTemplateAsync(
                new CreateRoomFromTemplateDto(templateId, $"RoomOps from template {@private}", @private: @private), TestContext.Current.CancellationToken);
            var roomId = await WaitForRoomFromTemplate();

            return ((await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response, await FilesIn(roomId));
        }

        var ordinary = await FromTemplate(false);
        ordinary.Info.Private.Should().BeFalse();
        ordinary.Files.Select(f => f.Title).Should().BeEquivalentTo(["plain.docx"], "the control: an ordinary room gets the file");

        await _roomsApi.CreateRoomAsync(
            new CreateRoomRequestDto("RoomOps private control", roomType: RoomType.CustomRoom, @private: true), TestContext.Current.CancellationToken);
        var privateBefore = await PrivateRoomIds();
        privateBefore.Should().NotBeEmpty("the caller's own private room is listed, so an empty list proves nothing");

        var status = await StatusOf(() => _roomsApi.CreateRoomFromTemplateWithHttpInfoAsync(
            new CreateRoomFromTemplateDto(templateId, "RoomOps from template private", @private: true), TestContext.Current.CancellationToken));

        status.Should().Be(400);
        (await PrivateRoomIds()).Should().Equal(privateBefore, "no private room was built from the template");

        async Task<List<int>> PrivateRoomIds()
        {
            var rooms = (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.PrivateRooms, count: 100, cancellationToken: TestContext.Current.CancellationToken)).Response;

            return [.. rooms.Folders.OfType<FolderDto>().Select(f => f.Id).Order()];
        }
    }

    [Fact]
    public async Task APrivateRoomCannotBeCreatedWithIndexing_AndNoIndexedRoomIsLeftBehind()
    {
        await _filesClient.Authenticate(Owner);
        await EnsureEncryptionKeys();
        var ordinary = await CreateRoom(new CreateRoomRequestDto("RoomOps indexed VDR", roomType: RoomType.VirtualDataRoom, indexing: true));
        (await _roomsApi.GetRoomInfoAsync(ordinary.Id, TestContext.Current.CancellationToken)).Response.Indexing.Should().BeTrue("the control");
        const string title = "RoomOps private indexed";

        var status = await StatusOf(() => _roomsApi.CreateRoomWithHttpInfoAsync(
            new CreateRoomRequestDto(title, roomType: RoomType.CustomRoom, @private: true, indexing: true), TestContext.Current.CancellationToken));

        status.Should().Be(400);
        var rooms = (await _roomsApi.GetRoomsFolderAsync(searchArea: SearchArea.Any, count: 100, cancellationToken: TestContext.Current.CancellationToken)).Response;
        rooms.Folders.OfType<FolderDto>().Should().NotContain(f => f.Title == title, "a refused creation leaves no room behind");
    }

    [Fact]
    public async Task AnArchivedPrivateRoom_RefusesTheSameOperations_AsAnArchivedOrdinaryRoomDoes()
    {
        await _filesClient.Authenticate(Owner);
        var plain = (await CreateCustomRoom("Autotest RoomOps Empty Plain")).Id;
        var room = await OwnerRoom();
        await ArchiveRoom(plain);
        await ArchiveRoom(room);

        var tries = new (string Name, Func<int, Task<int>> Run)[]
        {
            ("template", id => Template(id, "arch")),
            ("external link", id => Link(id, LinkType.External, FileShare.Read, "arch")),
            ("invitation link", id => Link(id, LinkType.Invitation, FileShare.Read, "arch", @internal: true)),
            ("updateRoom", id => Update(id, new UpdateRoomRequest("archived edit", indexing: true)))
        };

        foreach (var (name, run) in tries)
        {
            var before = await RoomState(room);
            var portal = await PortalState();

            (await run(plain)).Should().BeInRange(400, 499, $"archived ordinary room: {name}");
            (await run(room)).Should().BeInRange(400, 499, $"archived private room: {name}");

            (await RoomState(room)).Should().Be(before, $"{name}: the archived private room changed");
            (await PortalState()).Should().Be(portal, $"{name}: rooms or templates appeared");
        }

        // A duplicate may be refused when queued or answer with a failed operation; no copy may appear either way.
        var portalBefore = await PortalState();
        (await Duplicate(room)).Should().BeLessThan(500);
        await WaitLongOperation();
        (await PortalState()).Should().Be(portalBefore, "duplicate: rooms appeared");
    }
}
