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

namespace ASC.Files.Api;

/// <summary>
/// Operations carried out by the document service on behalf of the portal.
/// </summary>
[Scope]
[ApiEndpoint("docs")]
public class DocsController(
    FileStorageService fileStorageService,
    GlobalFolderHelper globalFolderHelper,
    FileConverter fileConverter,
    FileBuilderOperationsManager fileBuilderOperationsManager,
    FileOperationDtoHelper fileOperationDtoHelper,
    FileDtoHelper fileDtoHelper,
    CommonLinkUtility commonLinkUtility,
    DocumentBuilderFormFiller documentBuilderFormFiller)
    : ControllerBase
{
    /// <remarks>
    /// Converts a portal file to another format and saves the result as a new file. Requires read access to a file that
    /// allows copying and the right to create files in the folder. Other callers get 403. It also returns 403 if the
    /// file or folder is in a private room or a room with a watermark. Without `folderId`, the portal saves the result
    /// in the "My documents" section of the caller. A guest has no such section, so a guest without `folderId` gets 400.
    /// A plain conversion needs only `outputtype`. The call passes the other fields to the document service. The call
    /// changes data, keeps the source, and returns the new file. Each repeated call adds another file with a free name.
    /// In a room, the portal notifies the room members about each new file. The call returns only after the conversion
    /// ends. So a large file keeps the request open. The call accepts only files stored in the portal itself. To convert
    /// a file while you copy it to another folder, including a third-party one, use
    /// `POST api/2.0/files/file/{fileId}/copyas`. To convert a file to the editable format of the portal next to the
    /// source, use `PUT api/2.0/files/file/{fileId}/checkconversion`. The call returns 400 for a missing or unsupported
    /// `outputtype`. It also returns 400 for a wrong or missing `password`, or a file too large to convert. Repeating
    /// such a request does not help. The call returns 404 for an unknown file or folder. It returns 403 and 404 before
    /// the conversion starts. The call returns 402 if the result exceeds the storage quota of the portal, the room, or
    /// the caller. If the document service fails the conversion, the call returns 502. The service may be down, or the
    /// file may be damaged. A retry helps only in the first case.
    /// </remarks>
    /// <summary>Convert a file</summary>
    /// <path>api/2.0/docs/converter</path>
    [RaisesWebhook(WebhookTrigger.FileCreated)]
    [Tags("Docs")]
    [SwaggerResponse(200, "The converted file, as it was saved in the portal", typeof(FileDto<int>))]
    [SwaggerResponse(400, "`outputtype` is missing or the file cannot be converted to it, `folderId` is missing for a caller without \"My documents\", or the document service rejects the source: a wrong or missing password, or a file too large")]
    [SwaggerResponse(402, "The result does not fit the storage quota of the portal, the room or the caller")]
    [SwaggerResponse(403, "You cannot read or copy the file or create files in the folder, the file lies in a private room or in a room with a watermark, or the folder lies in a private room or in a room with a watermark")]
    [SwaggerResponse(404, "The file or the folder does not exist")]
    [SwaggerResponse(502, "The document service is unreachable or failed the conversion without naming the reason; the source may be damaged")]
    [HttpPost("converter")]
    public async Task<FileDto<int>> ConvertFile(ConvertFileRequestDto inDto)
    {
        // GetFileAsync returns null for a form a form filler may not see yet (filling not started); passed on, it was a
        // NullReferenceException (500). Not found, as GET file/{fileId} answers the same null.
        var file = (await fileStorageService.GetFileAsync(inDto.FileId, -1)).NotFoundIfNull("File not found");

        var folderId = inDto.FolderId ?? await globalFolderHelper.FolderMyAsync;
        if (folderId == 0)
        {
            throw new ArgumentException("You have no \"My documents\" section: name the folder to save the result in with folderId", nameof(inDto.FolderId));
        }

        var folder = await fileStorageService.GetFolderAsync(folderId);

        var body = inDto.MapToConvertFromFileBody();

        var headers = MessageSettings.GetHttpHeaders(Request);
        var converted = await fileConverter.ConvertFromFileAsync(file, folder, body, headers);

        return await fileDtoHelper.GetAsync(converted);
    }

    /// <remarks>
    /// Queues a document builder script to run in the background. The script can open only portal files, by id. Requires
    /// edit and copy access to every file the script opens. Other callers get 403. Each file `outputs` replaces needs
    /// edit access. Each target folder needs the right to create files. Without these rights, the call also returns 403.
    /// It also returns 403 if a replaced file is locked, open in an editor, or in the trash. A file or folder in a
    /// private room or a room with a watermark also returns 403. The call queues work and returns the started operation.
    /// Do not repeat it. A caller can run one script at a time. A new call while an earlier script is queued or running
    /// returns 403. After a run ends, each call runs the script again. It saves new files under free names. In a room,
    /// the portal notifies the room members about each new file. It adds a new version to each replaced file. To track
    /// the run, poll `GET api/2.0/files/fileops` with the returned `id` until `finished` is true. Then `files` lists the
    /// saved files, including those saved before a failure. A replaced file appears with its new version. On a failure,
    /// `error` gives the reason. The portal stops a build after 10 minutes and reports it as failed. The portal saves
    /// files missing from `outputs` in `folderId` or the folder of the opened file. A script can call SaveFile in a loop
    /// and build the name in code. Such a file cannot be listed in `outputs`. Give each file a name of its own, or only
    /// one file keeps it. A loop cannot create or close a document. So create one before the loop and clear it with
    /// `Api.GetDocument().RemoveAllElements()`. A run that saves more than 20 files fails and stores none. To only change
    /// the format of a file, use `POST api/2.0/docs/converter`. The call returns 400 if the script has more than 20
    /// OpenFile or SaveFile calls. It also returns 400 for an `outputs` key that the script never saves. It also returns 400 if an `outputs`
    /// entry has both `fileId` and `folderId`, or neither. A replaced file keeps its title, so an entry with `fileId`
    /// and `title` returns 400. It also returns 400 if the saved name has another extension than the file at `fileId`. A
    /// malformed script or argument also returns 400, and so does a saved file with nowhere to go. The call returns 404
    /// if an opened or replaced file, or a target folder, does not exist. The call returns these codes before it queues
    /// the script.
    /// </remarks>
    /// <summary>Run a document builder script</summary>
    /// <path>api/2.0/docs/builder</path>
    [RaisesWebhook(WebhookTrigger.FileCreated, When = "for each new file the queued script saves")]
    [RaisesWebhook(WebhookTrigger.FileUpdated, When = "for each existing file the queued script replaces")]
    [Tags("Docs")]
    [SwaggerResponse(200, "The queued document builder operation to poll", typeof(FileOperationDto))]
    [SwaggerResponse(400, "The script or the argument is malformed or too long, the script calls OpenFile or SaveFile too often, a file is addressed by an address, an `outputs` entry breaks the rules above, or a saved file has nowhere to go")]
    [SwaggerResponse(403, "You cannot edit or copy a file the script opens or write a result, a file the script opens lies in a private room or in a room with a watermark, the file to replace or a target folder lies in a private room or in a room with a watermark, the file to replace is locked, being edited or in the trash, or another script of yours is still queued or running")]
    [SwaggerResponse(404, "A file the script opens or replaces, or a target folder, does not exist")]
    [HttpPost("builder")]
    public async Task<FileOperationDto> RunBuilderScript(RunBuilderScriptRequestDto inDto)
    {
        var taskId = await fileBuilderOperationsManager.Publish(inDto.Script, inDto.FolderId, inDto.Outputs?.MapToFileBuilderOutputData(), inDto.Argument, commonLinkUtility.ServerRootPath);
        var tasks = await fileBuilderOperationsManager.GetOperationResults(taskId);

        return await fileOperationDtoHelper.GetAsync(tasks.FirstOrDefault());
    }

    /// <remarks>
    /// Queues the fill of a PDF form with field values. The fill saves a new version or submits the form. The form can
    /// lie in "My documents", a form filling room or a virtual data room. Requires the right to fill the form, or
    /// ownership of a form in "My documents". Other callers get 403. Only the fields in `fields` change. Without
    /// `submit`, the portal saves the values as a new version. Required fields may then stay empty. With `submit`, the
    /// portal then submits the form as the Submit button of the editor does. The document service signs the completed
    /// PDF. In a form filling room, the portal fills your draft of the form. It creates the draft in "In progress" when
    /// you have none. Name the form or your draft. A submission adds a completed form to the room. The portal then
    /// deletes the draft when it is not open in the editor. In a virtual data room with roles, only the role whose turn
    /// it is can fill. It fills only its own fields. The submission of the last role completes the form. A submission
    /// of a form with roles needs document service 10.0.5 or later. With an earlier version, `error` reports error -3.
    /// A submission that completes the form also needs a signing key store in the document service. Without one,
    /// `error` reports error -3 too.
    /// A caller runs one fill or builder script at a time. Poll `GET api/2.0/files/fileops` with the returned `id` until `finished`
    /// is true. Then `files` holds the filled form, or `error` gives the reason. The fill fails for an unknown key, a
    /// field of another role, or a value that does not fit. A value for a button or a read-only field also fails it.
    /// The fill also fails if the form is moved, saved or renamed, or opens in the editor meanwhile. A change of the turn of
    /// the roles meanwhile also fails it. Do not repeat a submission that succeeded. A PDF from another editor has no
    /// roles, and its keys are the full names of its fields. Text field length limits count UTF-16 code units. Only a form stored in the portal can be filled. A form in
    /// a connected third-party storage has a text id, which `fileId` does not take. The call returns 400 for empty or
    /// too long `fields`, more than 1000 values, or a blank key. It also returns 400 for a file that is not a PDF. A
    /// submitted form in "Done" or a filled-out form also returns 400. A submission in "My documents" also returns 400.
    /// The call returns 403 if filling has not started or was stopped. It also returns 403 when another role has the
    /// turn. A form in the trash, in a private room or outside the three places above also returns 403. A locked or
    /// edited form, an obsolete draft or a draft not yours also returns 403. Another fill or script of yours still
    /// running also returns 403. It returns 404 for an unknown file.
    /// </remarks>
    /// <summary>Fill a form</summary>
    /// <path>api/2.0/docs/fillForm</path>
    [RaisesWebhook(WebhookTrigger.FileUpdated, When = "when the queued fill saves the values without `submit`, or before a submission in a virtual data room that does not complete the form")]
    [RaisesWebhook(WebhookTrigger.FormSubmit, When = "when the queued fill submits the form with `submit`")]
    [RaisesWebhook(WebhookTrigger.FormFilledOut, When = "when the last role of a form in a virtual data room submits it with `submit`")]
    [Tags("Docs")]
    [SwaggerResponse(200, "The queued form filling operation to poll", typeof(FileOperationDto))]
    [SwaggerResponse(400, "`fields` is empty or too long, has more than 1000 values or a blank key; the file is not a PDF; the form is submitted to \"Done\" or filled out already; or a form in \"My documents\" is to be submitted")]
    [SwaggerResponse(403, "You cannot fill the form, filling has not started or was stopped, another role has the turn, the form is in the trash, in a private room or outside \"My documents\", a form filling room and a virtual data room, locked or being edited, the draft is obsolete or not yours, or another fill or script of yours is still queued or running")]
    [SwaggerResponse(404, "The form does not exist")]
    [HttpPost("fillForm")]
    public async Task<FileOperationDto> FillForm(FillFormRequestDto inDto)
    {
        var taskId = await fileBuilderOperationsManager.PublishFormFilling(inDto.FileId, inDto.Fields, inDto.Submit, commonLinkUtility.ServerRootPath);
        var tasks = await fileBuilderOperationsManager.GetOperationResults(taskId);

        return await fileOperationDtoHelper.GetAsync(tasks.FirstOrDefault());
    }

    /// <remarks>
    /// Returns the fields of a PDF form, described the way `POST api/2.0/docs/fillForm` takes their values. Call it
    /// before a fill to learn the keys. With `mine`, the call returns only the fields you are to fill. In a virtual
    /// data room whose role of yours has the turn, these are the fields of that role. With no turn of yours, they are
    /// the fields of all your roles. Elsewhere, every field is yours. The `canFill` field says whether a save without
    /// `submit` would be accepted now. Requires read access to the form. Other callers get 403. Without the right to
    /// copy the file, every `value` is null. A form in a room with a watermark also returns no values. The call is
    /// read-only, and you can repeat it. The document service gets at most 2 minutes to read the form while the call
    /// waits. Of your calls that read a form, one runs at a time. Another such call waits, and returns 429 if the wait
    /// runs out. Another listing of the same form makes the call wait. The wait lasts up to 3 minutes. If that
    /// listing read the same version, the call returns its fields. In a form filling room, name your draft to see
    /// your own values. Only a form stored in the
    /// portal is listed. A form in a connected third-party storage has a text id, which `fileId` does not take. A PDF
    /// from another editor has no ONLYOFFICE form layer. A form signed on its final submission loses it too. Such a PDF
    /// lists its fields by their full names, with no roles and no date format. The call returns 400 for a file that is
    /// not a PDF or that the document service cannot open. It returns 403 for a form in a private room. It returns 404
    /// for an unknown file. If the document service fails or answers too late, the call returns 502.
    /// </remarks>
    /// <summary>Get form fields</summary>
    /// <path>api/2.0/docs/formFields/{fileId}</path>
    [Tags("Docs")]
    [SwaggerResponse(200, "The fields of the form, your roles and whether you can fill it now", typeof(FormFieldsDto))]
    [SwaggerResponse(400, "The file is not a PDF, or the document service cannot open it")]
    [SwaggerResponse(403, "You cannot read the file, or it lies in a private room")]
    [SwaggerResponse(404, "The file does not exist")]
    [SwaggerResponse(429, "Another listing of form fields of yours, or of the same form, did not end while the call waited")]
    [SwaggerResponse(502, "The document service failed to read the form or did not read it within 2 minutes")]
    [HttpGet("formFields/{fileId:int}")]
    public async Task<FormFieldsDto> GetFormFields(GetFormFieldsRequestDto inDto)
    {
        var (yourRoles, canFill, fields) = await documentBuilderFormFiller.GetFieldsAsync(inDto.FileId, inDto.Mine, HttpContext.RequestAborted);

        // every property is decided by the server, so the response is built here, where they are set
        return new FormFieldsDto
        {
            YourRoles = yourRoles,
            CanFill = canFill,
            Fields = fields
        };
    }
}
