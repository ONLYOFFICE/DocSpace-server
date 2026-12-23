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

namespace ASC.Files.Tests.Tests._01_Files.FormFilling.FillForm;

/// <summary>
/// <c>POST /api/2.0/docs/fillForm</c> by where the form lies: "My documents", a form filling room, a virtual data room
/// without roles, another room type, the trash.
/// </summary>
[Trait("Category", "Sections")]
[Trait("Feature", "FillForm")]
[SlowClass]
public class FillFormSectionTests(AspireAppFixture fixture) : FillFormTestBase(fixture)
{
    [Fact]
    [Trait("Category", "DocumentServer")]
    public async Task FillForm_OwnFormInMyDocuments_SavesValueInNewVersion()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        await _filesClient.Authenticate(Owner);
        await Fixture.WaitForDocumentServerAsync().WaitAsync(token);
        using var pdf = typeof(FillFormSectionTests).Assembly.GetManifestResourceStream("ASC.Files.Tests.Data.resume.pdf")!;
        var upload = new FileParameter("Autotest FillForm My.pdf", "application/pdf", pdf);
        var form = (await _foldersApi.UploadFileToMyAsync(file: upload, cancellationToken: token)).Response.Single();
        var firstName = Guid.NewGuid().ToString("N")[..12];

        // Act
        using var response = await FillFormAsync(form.Id, new() { ["FirstName"] = firstName });

        // Assert
        await AssertFillSucceededAsync(response);
        var saved = (await _filesApi.GetFileInfoAsync(form.Id, cancellationToken: token)).Response;
        saved.Version.Should().Be(form.Version + 1);
        using var fields = await GetFormFieldsAsync(form.Id);
        var body = await fields.Content.ReadAsStringAsync(token);
        ((int)fields.StatusCode).Should().Be(200, body);
        using var json = JsonDocument.Parse(body);
        var field = json.RootElement.GetProperty("response").GetProperty("fields").EnumerateArray()
            .Should().ContainSingle(entry => entry.GetProperty("key").GetString() == "FirstName").Which;
        field.GetProperty("value").GetString().Should().Be(firstName);
    }

    [Fact]
    [Trait("Category", "DocumentServer")]
    public async Task FillForm_LastVdrRole_CompletesFormAndPublishesSubmission()
    {
        var token = TestContext.Current.CancellationToken;
        await Fixture.WaitForDocumentServerAsync().WaitAsync(token);
        var filler = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(Owner);
        var room = await CreateVDRRoom("Autotest FillForm Last Role " + Guid.NewGuid().ToString("N"));
        await InviteToRoom(room.Id, filler, FileShare.FillForms);
        const string script = """
            builder.CreateFile("pdf");
            var doc = Api.GetDocument();
            doc.GetFormRoles().Add("Role 1", { color: Api.HexColor("#ff0000") });
            var field = Api.CreateTextForm({ key: "name", required: true, placeholder: "Name" });
            field.SetRole("Role 1");
            doc.GetElement(0).AddElement(field);
            builder.SaveFile("form", "request.pdf");
            builder.CloseFile();
            """;
        var docs = new DocSpace.API.SDK.Api.Docs.DocsApi(_filesClient, new Configuration { BasePath = _filesClient.BaseAddress!.ToString().TrimEnd('/') });
        var build = (await docs.RunBuilderScriptAsync(new RunBuilderScriptRequestDto(script, folderId: room.Id), token)).Response;
        var operation = build.Finished ? build : (await WaitLongOperation(build.Id, TimeSpan.FromMinutes(3)))!.Single(r => r.Id == build.Id);
        operation.Finished.Should().BeTrue();
        operation.Error.Should().BeNullOrEmpty();
        var content = (await _foldersApi.GetFolderByFolderIdAsync(room.Id, cancellationToken: token)).Response;
        var form = content.Files.OfType<FileDto>().Single(f => f.Title == "request.pdf");
        await AssignRolesAsync(room.Id, form.Id, filler);

        var subscription = await SubscribeToWebhook(WebhookTrigger.FormSubmit);
        try
        {
            await _filesClient.Authenticate(filler);
            using var response = await FillFormAsync(form.Id, new() { ["name"] = "Alice" }, submit: true);
            await AssertFillSucceededAsync(response);

            await _filesClient.Authenticate(Owner);
            var saved = (await _filesApi.GetFileInfoAsync(form.Id, cancellationToken: token)).Response;
            saved.FileStatus.GetValueOrDefault().HasFlag(FileStatus.IsCompletedForm).Should().BeTrue();
            var roles = (await _filesApi.GetAllFormRolesAsync(form.Id, token)).Response;
            roles.Should().ContainSingle().Which.Submitted.Should().BeTrue();

            var deadline = DateTime.UtcNow.AddSeconds(30);
            do
            {
                var logs = (await _webhooksApi.GetWebhooksLogsAsync(configId: subscription, cancellationToken: token)).Response;
                foreach (var record in logs.Where(r => r.Trigger == WebhookTrigger.FormSubmit))
                {
                    using var json = JsonDocument.Parse(record.RequestPayload);
                    var payload = json.RootElement.GetProperty("payload");
                    if (payload.GetProperty("submittedForm").GetProperty("id").GetInt32() == form.Id)
                    {
                        payload.GetProperty("originalForm").GetProperty("id").GetInt32().Should().Be(form.Id);
                        payload.GetProperty("submittedForm").GetProperty("version").GetInt32().Should().Be(saved.Version);
                        return;
                    }
                }

                await Task.Delay(500, token);
            } while (DateTime.UtcNow < deadline);

            Assert.Fail("The form.submit webhook for the completed VDR form was missing from the subscription log.");
        }
        finally
        {
            await _webhooksApi.RemoveWebhookAsync(subscription, token);
        }
    }

    [Fact]
    public async Task FillForm_SubmitInMyDocuments_Returns400()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm My Submit.pdf", Owner);

        // Act
        using var response = await FillFormAsync(form.Id, submit: true);

        // Assert
        await AssertRefusedAsync(response, 400, "A form in \"My documents\" cannot be submitted: fill it without submitting (Parameter 'submit')");
    }

    [Fact]
    public async Task FillForm_FormInMyDocumentsOfAnotherUser_Returns403()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm Foreign.pdf", Owner);
        var user = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(user);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, AccessDenied);
    }

    [Fact]
    public async Task FillForm_NotAPdf_Returns400()
    {
        // Arrange
        var file = await CreateFileInMy("Autotest FillForm Text.docx", Owner);

        // Act
        using var response = await FillFormAsync(file.Id);

        // Assert
        await AssertRefusedAsync(response, 400, "Only a PDF form can be filled (Parameter 'fileId')");
    }

    // the trash grants no right but to read, delete and move, so the right to fill is refused before the trash is looked at
    [Fact]
    public async Task FillForm_FormInTheTrash_Returns403()
    {
        // Arrange
        var form = await CreateFileInMy("Autotest FillForm Trashed.pdf", Owner);
        await _filesApi.DeleteFileAsync(form.Id, new DeleteFileRequest(), true, TestContext.Current.CancellationToken);
        await WaitLongOperation();

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, AccessDenied);
    }

    // no role of a custom room may fill forms, so the right is refused before the room type is looked at
    [Fact]
    public async Task FillForm_FormInACustomRoom_Returns403()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Autotest FillForm Custom " + Guid.NewGuid().ToString()[..8]);
        var form = await CreateFormInRoom(room.Id);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, AccessDenied);
    }

    [Fact]
    public async Task FillForm_StartedFormOfAFillingRoom_IsQueuedForTheFiller()
    {
        // Arrange
        var (_, form, filler) = await CreateStartedFillingRoomAsync();
        await _filesClient.Authenticate(filler);

        // Act
        using var response = await FillFormAsync(form.Id, submit: true);

        // Assert
        await AssertQueuedAsync(response);
    }

    // a form filling room offers its members no role that cannot fill, so the caller is not a member at all
    [Fact]
    public async Task FillForm_FormOfAFillingRoomTheCallerIsNotIn_Returns403()
    {
        // Arrange
        var (_, form, _) = await CreateStartedFillingRoomAsync();
        var outsider = await InviteMember(EmployeeType.User);
        await _filesClient.Authenticate(outsider);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, AccessDenied);
    }

    // the owner of the room keeps the right to fill a form not started, so the refusal is the fill's own
    [Fact]
    public async Task FillForm_FormOfAFillingRoomNotStarted_Returns403()
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var room = await CreateFillingFormsRoom("Autotest FillForm Not Started " + Guid.NewGuid().ToString()[..8]);
        var form = await CreateFormInRoom(room.Id);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertRefusedAsync(response, 403, "Filling of the form has not been started");
    }

    [Fact]
    public async Task FillForm_VdrFormWithoutRoles_IsQueuedForAFiller()
    {
        // Arrange
        var (_, form, filler, _) = await CreateVdrFormAsync();
        await _filesClient.Authenticate(filler);

        // Act
        using var response = await FillFormAsync(form.Id);

        // Assert
        await AssertQueuedAsync(response);
    }
}
