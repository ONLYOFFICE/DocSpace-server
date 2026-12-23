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

namespace ASC.AI.Tests.Tests.ThreadAttachmentsTests;

[Trait("Category", "Storage")]
[Trait("Feature", "AI/ThreadAttachments")]
public class DraftFileDeleteTests(AspireAppFixture fixture) : ThreadFilesTestBase(fixture)
{
    [Fact]
    public async Task Delete_ADraftOfAProjectFile_DeletesTheFileAtOnce()
    {
        var projectId = await CreateProjectAsync();
        var file = await UploadAsync(projectId, "notes.txt");
        var attachment = await AttachAsync(file.Id);
        var before = await FileStatusAsync(file.Id);

        using var response = await _ai.DeleteAsync($"{AttachmentsPath}/{attachment.Id}", TestContext.Current.CancellationToken);

        var after = await FileStatusAsync(file.Id);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        before.Should().Be(200);
        after.Should().Be(404);
    }

    [Fact]
    public async Task DeleteMany_DraftsOfProjectFiles_DeletesTheFilesAtOnce()
    {
        var projectId = await CreateProjectAsync();
        var first = await UploadAsync(projectId, "first.txt");
        var second = await UploadAsync(projectId, "second.txt");
        var firstAttachment = await AttachAsync(first.Id);
        var secondAttachment = await AttachAsync(second.Id);

        using var response = await DeleteManyAsync(firstAttachment.Id, secondAttachment.Id);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await FileStatusAsync(first.Id)).Should().Be(404);
        (await FileStatusAsync(second.Id)).Should().Be(404);
    }

    [Fact]
    public async Task Delete_ADraftOfAMyDocumentsFile_KeepsTheFile()
    {
        await FilesHttpClient.Authenticate(Owner);
        var file = await UploadAsync(await MyDocumentsIdAsync(), "notes.txt");
        var attachment = await AttachAsync(file.Id);

        using var response = await _ai.DeleteAsync($"{AttachmentsPath}/{attachment.Id}", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await FileStatusAsync(file.Id)).Should().Be(200);
    }

    [Fact]
    public async Task DeleteMany_WithADraftOfAnotherUser_LeavesThatDraftAndItsFile()
    {
        var projectId = await CreateProjectAsync();
        var ownerFile = await UploadAsync(projectId, "owner.txt");
        var ownerAttachment = await AttachAsync(ownerFile.Id);
        var member = await InviteMemberAsync(projectId);

        await _aiClient.Authenticate(member);
        await FilesHttpClient.Authenticate(member);
        var memberFile = await UploadAsync(projectId, "member.txt");
        var memberAttachment = await AttachAsync(memberFile.Id);
        using var response = await DeleteManyAsync(memberAttachment.Id, ownerAttachment.Id);
        var memberFileStatus = await FileStatusAsync(memberFile.Id);

        await _aiClient.Authenticate(Owner);
        await FilesHttpClient.Authenticate(Owner);
        using var ownerDraft = await _ai.GetAsync($"{AttachmentsPath}/{ownerAttachment.Id}", TestContext.Current.CancellationToken);
        var ownerFileStatus = await FileStatusAsync(ownerFile.Id);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        memberFileStatus.Should().Be(404);
        ownerDraft.StatusCode.Should().Be(HttpStatusCode.OK);
        ownerFileStatus.Should().Be(200);
    }

    private Task<HttpResponseMessage> DeleteManyAsync(params Guid[] ids)
    {
        return _ai.DeleteAsync(AttachmentsPath, new { ids }, TestContext.Current.CancellationToken);
    }

    private Task<int> FileStatusAsync(int fileId)
    {
        return StatusOfAsync(() => FilesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken));
    }
}
