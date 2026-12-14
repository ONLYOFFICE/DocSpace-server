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

namespace ASC.Files.Tests.Tests._03_Rooms.KnowledgeBaseFromRoom;

/// <summary>
/// <c>GET /files/rooms/{id}/knowledgebase/summary</c>: what a Knowledge room made from a room would take and leave
/// out.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "KnowledgeBaseFromRoom")]
public class KnowledgeBaseSourceSummaryTests(AspireAppFixture fixture) : KnowledgeBaseFromRoomTestBase(fixture)
{
    [Fact]
    public async Task Summary_MixedRoom_CountsEligibleAndSkippedAtEveryDepth()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB summary mixed");
        var folder = await CreateFolder("level 1", room.Id);
        var nested = await CreateFolder("level 2", folder.Id);
        var eligible = new[]
        {
            await CreateFile("root.docx", room.Id),
            await CreateFile("first.docx", folder.Id),
            await CreateFile("second.docx", nested.Id)
        };
        await UploadAsync(room.Id, "picture.png");
        await UploadAsync(nested.Id, "nested picture.png");
        await SetContentLengthAsync(await UploadAsync(folder.Id, "large.pdf"), MaxContentLength + 1);

        var summary = await GetSummaryAsync(room.Id);

        summary.Should().Be(new SourceSummary(3, eligible.Sum(f => f.PureContentLength!.Value), new SkippedFiles(2, 1, 0), false));
    }

    [Fact]
    public async Task Summary_MixedRoom_ListsEveryFileWithItsReason()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB summary files");
        var nested = await CreateFolder("nested", room.Id);
        var document = await CreateFile("document.docx", nested.Id);
        var picture = await UploadAsync(room.Id, "picture.png");
        var large = await UploadAsync(nested.Id, "large.pdf");
        await SetContentLengthAsync(large, MaxContentLength + 1);

        var files = await GetSummaryFilesAsync(room.Id);

        files.Should().BeEquivalentTo(
        [
            new SourceFile(document.Id, "document.docx", "None"),
            new SourceFile(picture, "picture.png", "UnsupportedFormat"),
            new SourceFile(large, "large.pdf", "TooLarge")
        ]);
    }

    [Fact]
    public async Task Summary_FileOfExactlyTheSizeLimit_IsEligible()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB summary limit");
        await SetContentLengthAsync(await UploadAsync(room.Id, "limit.pdf"), MaxContentLength);

        var summary = await GetSummaryAsync(room.Id);

        summary.Should().Be(new SourceSummary(1, MaxContentLength, new SkippedFiles(0, 0, 0), false));
    }

    [Fact]
    public async Task Summary_UnsupportedAndTooLarge_IsCountedOnceAsUnsupportedFormat()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB summary one reason");
        await SetContentLengthAsync(await UploadAsync(room.Id, "large.png"), MaxContentLength + 1);

        var summary = await GetSummaryAsync(room.Id);

        summary.Should().Be(new SourceSummary(0, 0, new SkippedFiles(1, 0, 0), false));
    }

    [Fact]
    public async Task Summary_FilesTheCallerMayNotCopy_AreNoAccessWhateverTheirFormatAndSize()
    {
        await SetUpVectorizationAsync();
        var room = await CreateRoom(new CreateRoomRequestDto("Autotest KB summary no access", roomType: RoomType.CustomRoom, denyDownload: true));
        var document = await CreateFile("document.docx", room.Id);
        await UploadAsync(room.Id, "picture.png");
        await SetContentLengthAsync(await UploadAsync(room.Id, "large.pdf"), MaxContentLength + 1);
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);

        var asOwner = await GetSummaryAsync(room.Id);
        asOwner.Should().Be(new SourceSummary(1, document.PureContentLength!.Value, new SkippedFiles(1, 1, 0), true), "the owner may copy the files");

        await _filesClient.Authenticate(admin);

        (await GetSummaryAsync(room.Id)).Should().Be(new SourceSummary(0, 0, new SkippedFiles(0, 0, 3), true));
    }

    /// <summary>
    /// A form filler of a Form filling room lists only the forms whose filling has started; the summary names and counts
    /// nothing more. It used to name every form of the room, the unstarted ones as <c>NoAccess</c>.
    /// </summary>
    [Fact]
    public async Task Summary_FormFillerOfAFormFillingRoom_LearnsNothingOfFormsItCannotRead()
    {
        await SetUpVectorizationAsync();
        var room = await CreateFillingFormsRoom("Autotest KB summary form filler");
        var started = await UploadFormAsync(room.Id, "Started form.pdf");
        var unstarted = await UploadFormAsync(room.Id, "Unstarted form.pdf");
        await _filesApi.StartFillingFileAsync(started, TestContext.Current.CancellationToken);
        var filler = await InviteContact(EmployeeType.RoomAdmin);
        await InviteToRoom(room.Id, filler, FileShare.FillForms);

        (await GetSummaryFilesAsync(room.Id)).Select(f => f.Id).Should().BeEquivalentTo([started, unstarted], "the room manager sees both forms");

        await _filesClient.Authenticate(filler);

        var files = await GetSummaryFilesAsync(room.Id);
        var summary = await GetSummaryAsync(room.Id);

        files.Select(f => f.Id).Should().Equal(started);
        files.Should().NotContain(f => f.Title == "Unstarted form.pdf");
        (summary.EligibleCount + summary.Skipped.UnsupportedFormat + summary.Skipped.TooLarge + summary.Skipped.NoAccess).Should().Be(1);
    }

    [Fact]
    public async Task Summary_EmptyRoom_IsAllZero()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB summary empty");

        (await GetSummaryAsync(room.Id)).Should().Be(new SourceSummary(0, 0, new SkippedFiles(0, 0, 0), false));
    }

    [Fact]
    public async Task Summary_FormFillingRoom_LeavesItsSystemFoldersOut()
    {
        await SetUpVectorizationAsync();
        var room = await CreateFillingFormsRoom("Autotest KB summary forms");
        var form = await CreateFile("form.pdf", room.Id);
        await StartFillingWithADraftAsync(room.Id, form.Id);
        (await CountFilesInSubfoldersAsync(room.Id)).Should().BeGreaterThan(0, "the draft of the form filler lies in a system folder of the room");

        var summary = await GetSummaryAsync(room.Id);

        summary.Should().BeEquivalentTo(new { EligibleCount = 1, Skipped = new SkippedFiles(0, 0, 0), Protected = false });
    }

    [Theory]
    [InlineData(RoomType.VirtualDataRoom, false, true)]
    [InlineData(RoomType.CustomRoom, true, true)]
    [InlineData(RoomType.CustomRoom, false, false)]
    public async Task Summary_Protected_IsTrueForAVirtualDataRoomAndADownloadRestriction(RoomType roomType, bool denyDownload, bool expected)
    {
        await SetUpVectorizationAsync();
        var room = await CreateRoom(new CreateRoomRequestDto($"Autotest KB summary protected {roomType}", roomType: roomType, denyDownload: denyDownload));

        (await GetSummaryAsync(room.Id)).Protected.Should().Be(expected);
    }

    [Fact]
    public async Task Summary_RoomWithAWatermark_IsProtected()
    {
        await SetUpVectorizationAsync();
        var room = await CreateRoom(new CreateRoomRequestDto(
            "Autotest KB summary watermark",
            roomType: RoomType.CustomRoom,
            watermark: new WatermarkRequestDto { Enabled = true, Text = "Confidential", Rotate = 0 }));

        (await GetSummaryAsync(room.Id)).Protected.Should().BeTrue();
    }

    [Fact]
    public async Task Summary_CallerWithoutTheRight_Returns403()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB summary user");
        var user = await InviteContact(EmployeeType.User);
        await InviteToRoom(room.Id, user, FileShare.ContentCreator);
        var knowledgeRoomId = (await CreateSectionRoomAsync(RoomType.KnowledgeRoom, "Autotest KB summary knowledge")).Id;

        using var knowledgeRoom = await GetSummaryResponseAsync(knowledgeRoomId);
        await _filesClient.Authenticate(user);
        using var asUser = await GetSummaryResponseAsync(room.Id);

        knowledgeRoom.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(knowledgeRoom)).Should().Be(NoRightMessage);
        asUser.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(asUser)).Should().Be(NoRightMessage);
    }

    [Fact]
    public async Task Summary_VectorizationNotSetUp_Returns403()
    {
        var room = await CreateCustomRoom("Autotest KB summary no vectorization");

        using var response = await GetSummaryResponseAsync(room.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorMessageAsync(response)).Should().Be(NoRightMessage);
    }

    [Fact]
    public async Task Summary_NoSuchRoomOrAFolder_Returns404()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB summary folder");
        var folder = await CreateFolder("folder", room.Id);

        using var missing = await GetSummaryResponseAsync(int.MaxValue);
        using var notARoom = await GetSummaryResponseAsync(folder.Id);

        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(missing)).Should().Be(NoRoomMessage);
        notARoom.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorMessageAsync(notARoom)).Should().Be(NoRoomMessage);
    }

    [Fact]
    public async Task Summary_Anonymous_Returns401()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB summary anonymous");

        await _filesClient.Authenticate(null);
        using var response = await GetSummaryResponseAsync(room.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Starts the filling of the form and has a form filler ask for a draft through <c>checkfillformdraft</c>, the
    /// call the editor makes before filling: it creates the system folders of the room with the draft in them.
    /// Leaves the client as the owner.
    /// </summary>
    private async Task StartFillingWithADraftAsync(int roomId, int formId)
    {
        await _filesApi.ManageFormFillingAsync(formId.ToString(CultureInfo.InvariantCulture), new ManageFormFillingDto(formId, FormFillingManageAction.Start), TestContext.Current.CancellationToken);
        var filler = await InviteMember(EmployeeType.User);
        await InviteToRoom(roomId, filler, FileShare.FillForms);

        await _filesClient.Authenticate(filler);
        await _filesApi.CheckFillFormDraftAsync(formId, new CheckFillFormDraftRequest(), TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);
    }

    /// <summary>The number of files below the folder, its own files left out.</summary>
    private async Task<int> CountFilesInSubfoldersAsync(int folderId)
    {
        var count = 0;

        foreach (var subFolder in (await GetFolderContentAsync(folderId)).Folders.OfType<FolderDto>())
        {
            count += (await GetFolderContentAsync(subFolder.Id)).Files.Count + await CountFilesInSubfoldersAsync(subFolder.Id);
        }

        return count;
    }
}
