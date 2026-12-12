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

namespace ASC.Files.Tests.Tests._03_Rooms.Links;

/// <summary>
/// The embedded editor passes on a share key only for a link. A member who opens it through their own record gets
/// none: a key made for that record would give an anonymous visitor the member's access.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Rooms")]
public class EmbeddedEditorShareKeyTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task OpenEditFile_EmbeddedEditorOfAMember_CarriesNoShareKey()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Embedded Member Key");
        var file = await CreateFile("Autotest Embedded Member Key.docx", room.Id);
        var member = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, member, FileShare.Editing);
        await _filesClient.Authenticate(member);

        // Act
        var embedded = (await _filesApi.OpenEditFileAsync(file.Id, editorType: EditorType.Embedded, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        embedded.EditorConfig.Embedded.ShareLinkParam.Should().Be($"&fileid={file.Id}");
    }

    /// <summary>
    /// A member whose access comes from a group invited to the room gets no key either: one made for the group's
    /// record would give an anonymous visitor the group's access.
    /// </summary>
    [Fact]
    public async Task OpenEditFile_EmbeddedEditorOfAGroupMember_CarriesNoShareKey()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Embedded Group Key");
        var file = await CreateFile("Autotest Embedded Group Key.docx", room.Id);
        var member = await InviteContact(EmployeeType.User);
        await _peopleClient.Authenticate(Owner);
        var group = (await _groupApi.AddGroupAsync(
            new GroupRequestDto(members: [member.Id], groupManager: Owner.Id, groupName: Guid.NewGuid().ToString("N")[..10]),
            TestContext.Current.CancellationToken)).Response;
        await _roomsApi.SetRoomSecurityAsync(
            room.Id,
            new RoomInvitationRequest { Invitations = [new RoomInvitation { Id = group.Id, Access = FileShare.Editing }], Notify = false },
            cancellationToken: TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(member);
        var opened = (await _filesApi.OpenEditFileAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Act
        var embedded = (await _filesApi.OpenEditFileAsync(file.Id, editorType: EditorType.Embedded, cancellationToken: TestContext.Current.CancellationToken)).Response;

        // Assert
        opened.File.Access.Should().Be(FileShare.Editing, "the member's access comes from the group's record");
        embedded.EditorConfig.Embedded.ShareLinkParam.Should().Be($"&fileid={file.Id}");
    }

    /// <summary>
    /// A visitor who opens the embedded editor through a link gets that link's key, which still opens the file.
    /// </summary>
    [Fact]
    public async Task OpenEditFile_EmbeddedEditorThroughALink_CarriesTheLinksKey()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest Embedded Link Key");
        var file = await CreateFile("Autotest Embedded Link Key.docx", room.Id);
        var link = (await _roomsApi.SetRoomLinkAsync(
            room.Id,
            new RoomLinkRequest(access: FileShare.Read, linkType: LinkType.External, title: "Autotest Embedded Link", denyDownload: false),
            TestContext.Current.CancellationToken)).Response;
        await _filesClient.Authenticate(null);

        // Act
        var embedded = await WithToken(link.SharedLink.RequestToken, () => _filesApi.OpenEditFileAsync(file.Id, editorType: EditorType.Embedded, cancellationToken: TestContext.Current.CancellationToken));
        var key = System.Web.HttpUtility.ParseQueryString(embedded.Response.EditorConfig.Embedded.ShareLinkParam)["share"];
        var opened = await WithToken(key!, () => _filesApi.OpenEditFileAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        key.Should().NotBeNullOrEmpty();
        opened.Response.File.Access.Should().Be(FileShare.Read);
    }

    private async Task<T> WithToken<T>(string token, Func<Task<T>> call)
    {
        _filesClient.DefaultRequestHeaders.TryAddWithoutValidation(HttpRequestExtensions.RequestTokenHeader, token);

        try
        {
            return await call();
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }
}
