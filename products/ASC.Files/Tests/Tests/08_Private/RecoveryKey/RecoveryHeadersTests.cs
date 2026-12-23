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
/// <c>POST privacyroom/recoveryKey/rooms/{roomId}/headers</c> gives a recovery administrator who is not a member of the
/// room the first 4096 bytes of the stored content of each named encrypted file of the room that holds a wrap for the
/// recovery key, or the whole content of a shorter file. Any other id is left out. A call that serves a file is recorded.
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryHeadersTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int HeadersRead = 5183;

    private static byte[] Content(int length)
    {
        var content = new byte[length];
        Random.Shared.NextBytes(content);

        return content;
    }

    [Fact]
    public async Task AFileLongerThanTheHeader_OnDiskStorage_GivesExactly4096Bytes()
    {
        var scene = await RecoveryRoomOfAnother();
        var content = Content(10_000);
        var fileId = await FileWithContent(scene, scene.RoomId, content);

        var (status, headers) = await RoomHeaders(scene.RoomId, fileId);

        status.Should().Be(200);
        var header = headers.Should().ContainSingle().Subject;
        header.FileId.Should().Be(fileId);
        header.Header.Should().Equal(content[..4096]);
    }

    [Fact]
    public async Task AShortFile_GivesItsWholeContent_AndFilesComeInAscendingOrder()
    {
        var scene = await RecoveryRoomOfAnother();
        var shortContent = Content(100);
        var longContent = Content(5_000);
        await _filesClient.Authenticate(scene.RoomOwner);
        var folder = await CreateSubfolder(scene.RoomId, "inner");
        var shortFile = await FileWithContent(scene, folder.Id, shortContent);
        var longFile = await FileWithContent(scene, scene.RoomId, longContent);

        var (status, headers) = await RoomHeaders(scene.RoomId, longFile, shortFile);

        status.Should().Be(200);
        headers.Select(h => h.FileId).Should().Equal(shortFile, longFile);
        headers[0].Header.Should().Equal(shortContent);
        headers[1].Header.Should().Equal(longContent[..4096]);
    }

    [Fact]
    public async Task AnEventThatCannotBeSaved_Is500_AndHandsNoHeaderOut()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileWithContent(scene, scene.RoomId, Content(100));

        await WhileEventsCannotBeSaved(HeadersRead, async () =>
        {
            var (status, headers) = await RoomHeaders(scene.RoomId, fileId);

            status.Should().Be(500);
            headers.Should().BeEmpty();
        });

        (await RoomHeaders(scene.RoomId, fileId)).Headers.Should().ContainSingle();
    }

    [Fact]
    public async Task AFileWithoutAWrap_IsNotServed()
    {
        var scene = await RecoveryRoomOfAnother();
        var wrapped = await FileWithContent(scene, scene.RoomId, Content(100));
        var unwrapped = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);

        var (status, headers) = await RoomHeaders(scene.RoomId, wrapped, unwrapped);

        status.Should().Be(200);
        headers.Select(h => h.FileId).Should().Equal(wrapped);
    }

    [Fact]
    public async Task AFileOfAnotherRoom_IsNotServed()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileWithContent(scene, scene.RoomId, Content(100));
        await _filesClient.Authenticate(scene.RoomOwner);
        var otherRoomId = (await CreatePrivateRoom("Autotest Recovery other", RoomType.CustomRoom)).Id;
        var otherFile = await FileWithContent(scene, otherRoomId, Content(100));

        var (status, headers) = await RoomHeaders(scene.RoomId, fileId, otherFile);
        var (otherStatus, otherHeaders) = await RoomHeaders(otherRoomId, otherFile);

        status.Should().Be(200);
        headers.Select(h => h.FileId).Should().Equal(fileId);
        otherStatus.Should().Be(200);
        otherHeaders.Select(h => h.FileId).Should().Equal(otherFile);
    }

    [Fact]
    public async Task AFileStoredWithoutEncryption_IsNotServed()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileWithContent(scene, scene.RoomId, Content(100));
        (await RoomHeaders(scene.RoomId, fileId)).Headers.Should().ContainSingle();

        await MakeFileOpen(fileId);
        var (status, headers) = await RoomHeaders(scene.RoomId, fileId);

        status.Should().Be(200);
        headers.Should().BeEmpty();
    }

    [Fact]
    public async Task ACallThatServesFiles_IsOneRecord_OfTheRoomAndTheFiles_AndOneThatServesNoneRecordsNothing()
    {
        var scene = await RecoveryRoomOfAnother();
        var unwrapped = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: false);
        (await RoomHeaders(scene.RoomId, unwrapped)).Headers.Should().BeEmpty();
        (await AuditRows(HeadersRead)).Should().BeEmpty();

        var first = await FileWithContent(scene, scene.RoomId, Content(100));
        var second = await FileWithContent(scene, scene.RoomId, Content(100));
        (await RoomHeaders(scene.RoomId, first, second, unwrapped)).Headers.Should().HaveCount(2);

        var row = (await AuditRows(HeadersRead)).Should().ContainSingle().Subject;
        row.UserId.Should().Be(Owner.Id);
        row.Target.Should().Contain(scene.RoomId.ToString(CultureInfo.InvariantCulture));
        row.Description.Should().Contain(scene.RoomId.ToString(CultureInfo.InvariantCulture)).And.Contain($"2 ({first}, {second})");
    }

    [Fact]
    public async Task TheRoute_RefusesAnOrdinaryRoom_AndAnAdminOutsideTheList()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileWithContent(scene, scene.RoomId, Content(100));
        await _filesClient.Authenticate(scene.RoomOwner);
        var ordinaryRoomId = (await _roomsApi.CreateRoomAsync(new CreateRoomRequestDto("Autotest ordinary", roomType: RoomType.CustomRoom), TestContext.Current.CancellationToken)).Response.Id;

        (await RoomHeaders(ordinaryRoomId, fileId)).Status.Should().Be(400);

        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        using var response = await SendRawPrivacyRoomRequest(HttpMethod.Post, $"api/2.0/privacyroom/recoveryKey/rooms/{scene.RoomId}/headers",
            JsonSerializer.Serialize(new { fileIds = new[] { fileId } }));
        ((int)response.StatusCode).Should().Be(403);
        (await AuditRows(HeadersRead)).Should().BeEmpty();
    }
}
