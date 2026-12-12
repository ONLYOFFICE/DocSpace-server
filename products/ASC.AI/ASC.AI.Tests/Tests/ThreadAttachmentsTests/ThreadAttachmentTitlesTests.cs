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
public class ThreadAttachmentTitlesTests(AspireAppFixture fixture) : ThreadFilesTestBase(fixture)
{
    [Fact]
    public async Task Upload_TheSameTitleTwice_KeepsTheTitleOnBothFiles()
    {
        var projectId = await CreateProjectAsync();

        var first = await UploadAsync(projectId, "notes.txt");
        var second = await UploadAsync(projectId, "notes.txt");

        second.Id.Should().NotBe(first.Id);
        first.Title.Should().Be("notes.txt");
        second.Title.Should().Be("notes.txt");
    }

    [Fact]
    public async Task Bind_FilesOfOneTitleWithTwoMessages_NumbersTheSecondInTheThread()
    {
        var projectId = await CreateProjectAsync();
        var thread = await CreateThreadInternalAsync(entityId: projectId.ToString());
        var first = await SendAsync(projectId, thread.Id, "notes.txt");
        var second = await SendAsync(projectId, thread.Id, "notes.txt");

        var page = await ListAttachmentsAsync(projectId, thread.Id);

        page.Files.Should().HaveCount(2);
        page.Files.Single(f => f.Id == first.Id).Title.Should().Be("notes.txt");
        page.Files.Single(f => f.Id == second.Id).Title.Should().Be("notes (1).txt");
    }

    [Fact]
    public async Task Bind_FilesOfOneTitleWithOneMessage_NumbersTheSecondInTheThread()
    {
        var projectId = await CreateProjectAsync();
        var thread = await CreateThreadInternalAsync(entityId: projectId.ToString());
        var first = await UploadAsync(projectId, "notes.txt");
        var second = await UploadAsync(projectId, "notes.txt");
        var firstAttachment = await AttachAsync(first.Id);
        var secondAttachment = await AttachAsync(second.Id);
        var message = await CreateMessageInternalAsync(thread.Id);

        using var response = await BindAsync(message.Id, firstAttachment.Id, secondAttachment.Id);

        var page = await ListAttachmentsAsync(projectId, thread.Id);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        page.Files.Select(f => f.Title).Should().BeEquivalentTo(["notes.txt", "notes (1).txt"]);
    }

    [Fact]
    public async Task Bind_ATitleOfAnotherThread_KeepsTheTitle()
    {
        var projectId = await CreateProjectAsync();
        var firstThread = await CreateThreadInternalAsync(entityId: projectId.ToString());
        var secondThread = await CreateThreadInternalAsync(entityId: projectId.ToString());
        await SendAsync(projectId, firstThread.Id, "notes.txt");
        var second = await SendAsync(projectId, secondThread.Id, "notes.txt");

        var page = await ListAttachmentsAsync(projectId, secondThread.Id);

        var file = page.Files.Should().ContainSingle().Subject;

        file.Id.Should().Be(second.Id);
        file.Title.Should().Be("notes.txt");
    }
}
