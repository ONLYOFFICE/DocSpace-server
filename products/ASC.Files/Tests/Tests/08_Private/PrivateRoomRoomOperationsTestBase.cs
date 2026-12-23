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
/// What a private ROOM refuses for each role that may manage it (the product guide's "unavailable for a private room"):
/// saving it as a template, duplicating it, sharing it by a link, indexing it or exporting an index. Every operation is
/// tried on an ordinary Custom room first (the positive control: the same call works for this caller), then on the
/// private room, which is read back before and after together with the rooms and templates the caller can list. The
/// cases are spread over several classes, so that each stays short enough to run beside the others.
/// </summary>
public abstract class PrivateRoomRoomOperationsTestBase(AspireAppFixture fixture) : PrivateRoomMembersTestBase(fixture)
{
    protected sealed record Kit(User Actor, User Creator, int Plain, int Private);

    protected sealed record Operation(string Name, Func<int, Task<int>> Run, bool Template = false, int? RefusedAs = null);

    protected async Task<T> As<T>(User user, Func<Task<T>> read)
    {
        await _filesClient.Authenticate(user);

        try
        {
            return await read();
        }
        finally
        {
            await _filesClient.Authenticate(Owner);
        }
    }

    /// <summary>An ordinary and a private Custom room, each with a file, and the actor a manager in both (or their creator).</summary>
    protected async Task<Kit> BuildKit(string role)
    {
        User actor;
        User creator;

        switch (role)
        {
            case "owner":
                actor = creator = Owner;
                break;
            case "manager":
                actor = await KeyedMember(EmployeeType.RoomAdmin);
                creator = Owner;
                break;
            case "dsaMember":
                actor = await KeyedMember(EmployeeType.DocSpaceAdmin);
                creator = Owner;
                break;
            default:
                // The Portal Owner is only a member of a room of a DocSpaceAdmin.
                await _filesClient.Authenticate(Owner);
                await SetFakeKeys(publicKeyPrefix: "owner");
                actor = Owner;
                creator = await KeyedMember(EmployeeType.DocSpaceAdmin);
                break;
        }

        await _filesClient.Authenticate(creator);
        var plain = (await CreateCustomRoom("Autotest RoomOps Plain")).Id;
        var priv = (await CreatePrivateRoom("Autotest RoomOps Private", RoomType.CustomRoom)).Id;
        await CreateFile("Autotest.docx", plain);
        await UploadBytes(priv, MarkedBytes("ROOMOPS"));

        if (actor.Id != creator.Id)
        {
            await InviteToRoom(plain, actor, FileShare.RoomManager);
            await InviteToRoom(priv, actor, FileShare.RoomManager);
        }

        await _filesClient.Authenticate(Owner);

        return new Kit(actor, creator, plain, priv);
    }

    /// <summary>The parts of a room that a refused operation must not change, read as the creator.</summary>
    protected async Task<string> RoomState(int roomId)
    {
        var info = (await _roomsApi.GetRoomInfoAsync(roomId, TestContext.Current.CancellationToken)).Response;
        var links = (await _roomsApi.GetRoomLinksAsync(roomId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var access = await Accesses(roomId);

        return JsonSerializer.Serialize(new
        {
            info.RoomType,
            info.Private,
            info.Indexing,
            info.DenyDownload,
            info.FilesCount,
            info.FoldersCount,
            Members = access.OrderBy(a => a.Key).Select(a => $"{a.Key}:{a.Value}"),
            Links = links.Count,
            Files = await FileIdsIn(roomId)
        });
    }

    /// <summary>The rooms and templates the caller can list.</summary>
    protected async Task<string> PortalState()
    {
        async Task<List<int>> Ids(SearchArea area) => [.. (await _roomsApi.GetRoomsFolderAsync(searchArea: area, count: 100, cancellationToken: TestContext.Current.CancellationToken))
            .Response.Folders.OfType<FolderDto>().Select(f => f.Id).Order()];

        return JsonSerializer.Serialize(new
        {
            Any = await Ids(SearchArea.Any),
            Private = await Ids(SearchArea.PrivateRooms),
            Archive = await Ids(SearchArea.Archive),
            Templates = await Ids(SearchArea.Templates)
        });
    }

    protected Task<int> Link(int roomId, LinkType type, FileShare access, string title, bool @internal = false) =>
        StatusOf(() => _roomsApi.SetRoomLinkWithHttpInfoAsync(
            roomId, new RoomLinkRequest(access: access, linkType: type, title: title, @internal: @internal), TestContext.Current.CancellationToken));

    protected Task<int> Duplicate(int roomId) =>
        StatusOf(() => _filesOperationsApi.DuplicateBatchItemsWithHttpInfoAsync(new DuplicateRequestDto(folderIds: [new(roomId)]), TestContext.Current.CancellationToken));

    protected Task<int> Template(int roomId, string title, bool copyLogo = false, bool @public = false) =>
        StatusOf(() => _roomsApi.CreateRoomTemplateWithHttpInfoAsync(new RoomTemplateDto(roomId, title, copyLogo: copyLogo, @public: @public), TestContext.Current.CancellationToken));

    protected Task<int> Update(int roomId, UpdateRoomRequest request) =>
        StatusOf(() => _roomsApi.UpdateRoomWithHttpInfoAsync(roomId, request, TestContext.Current.CancellationToken));

    protected List<Operation> Operations() =>
    [
        new("createRoomTemplate", id => Template(id, "tpl"), Template: true, RefusedAs: 403),
        new("createRoomTemplate (copyLogo)", id => Template(id, "tpl-logo", copyLogo: true), Template: true, RefusedAs: 403),
        new("createRoomTemplate (public)", id => Template(id, "tpl-public", @public: true), Template: true, RefusedAs: 403),
        new("duplicate the room", Duplicate),
        new("setRoomLink (external, view)", id => Link(id, LinkType.External, FileShare.Read, "view"), RefusedAs: 403),
        new("setRoomLink (external, edit)", id => Link(id, LinkType.External, FileShare.Editing, "edit"), RefusedAs: 403),
        new("setRoomLink (invitation, for members)", id => Link(id, LinkType.Invitation, FileShare.Read, "members", @internal: true), RefusedAs: 403),
        new("updateRoom (indexing on)", id => Update(id, new UpdateRoomRequest(indexing: true)), RefusedAs: 400),
        new("updateRoom (indexing together with allowed settings)", id => Update(id, new UpdateRoomRequest("mixed", indexing: true, tags: ["mixed"])), RefusedAs: 400)
    ];

    protected const int OperationCount = 9;

    /// <summary>Every role with the operations from <paramref name="first"/> on: a case for each, so a case stays short and names what it refused.</summary>
    protected static TheoryData<string, int> RolesAndOperations(int first, int count)
    {
        var data = new TheoryData<string, int>();

        foreach (var role in (string[])["owner", "manager", "dsaMember", "portalOwnerMember"])
        {
            for (var operation = first; operation < first + count; operation++)
            {
                data.Add(role, operation);
            }
        }

        return data;
    }

    /// <summary>The operation is refused on the private room after it worked on the ordinary one, and nothing changed.</summary>
    protected async Task AssertRefusedOnThePrivateRoom(string role, int operationIndex)
    {
        var kit = await BuildKit(role);

        foreach (var operation in Operations().Skip(operationIndex).Take(1))
        {
            // The control: the same call works on the ordinary room for this caller.
            await _filesClient.Authenticate(kit.Actor);
            (await operation.Run(kit.Plain)).Should().Be(200, $"{operation.Name}: the control on the ordinary room");

            if (operation.Template)
            {
                await WaitForRoomTemplate();
            }

            await WaitLongOperation();
            (await UnfinishedOperations()).Should().BeEmpty();

            var room = await As(kit.Creator, () => RoomState(kit.Private));
            var portal = await PortalState();

            var refused = await operation.Run(kit.Private);
            await WaitLongOperation();

            refused.Should().BeLessThan(500, $"{operation.Name}: private room");

            if (operation.RefusedAs is { } expected)
            {
                refused.Should().Be(expected, $"{operation.Name}: private room");
            }

            (await UnfinishedOperations()).Should().BeEmpty();
            (await As(kit.Creator, () => RoomState(kit.Private))).Should().Be(room, $"{operation.Name}: the private room changed");
            (await PortalState()).Should().Be(portal, $"{operation.Name}: rooms or templates appeared");
        }

        // The prohibitions are not too wide: the allowed settings still work on the private room.
        await _filesClient.Authenticate(kit.Actor);
        var allowed = await _roomsApi.UpdateRoomAsync(kit.Private, new UpdateRoomRequest("Renamed private room", tags: ["kept"]), TestContext.Current.CancellationToken);
        var after = (await _roomsApi.GetRoomInfoAsync(kit.Private, TestContext.Current.CancellationToken)).Response;

        allowed.Response.Title.Should().Be("Renamed private room");
        after.Title.Should().Be("Renamed private room");
        after.Private.Should().BeTrue();
        after.RoomType.Should().Be(RoomType.CustomRoom);
        after.Tags.Should().BeEquivalentTo(["kept"]);
    }
}
