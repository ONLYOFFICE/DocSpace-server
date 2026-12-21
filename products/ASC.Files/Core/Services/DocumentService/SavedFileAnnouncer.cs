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

namespace ASC.Web.Files.Services.DocumentService;

/// <summary>
/// The audit record and the webhook of a version saved from the editor or filled through the document builder.
/// </summary>
[Scope]
public class SavedFileAnnouncer(
    ILogger<SavedFileAnnouncer> logger,
    IDaoFactory daoFactory,
    FilesMessageService filesMessageService,
    WebhookManager webhookManager)
{
    /// <summary>
    /// Whether a submission of the file is the submission of a filled copy of a form filling room: the file is a
    /// draft made from an original form.
    /// </summary>
    public async Task<bool> IsFormSubmitAsync<T>(T fileId)
    {
        var properties = await daoFactory.GetFileDao<T>().GetProperties(fileId);

        return properties?.FormFilling is { } formFilling && !EqualityComparer<T>.Default.Equals(formFilling.OriginalFormId, default);
    }

    /// <summary>
    /// A save writes the UserFileUpdated record and raises FileUpdated. A submission raises FormSubmit, and writes the
    /// FormSubmit record only for a copy of a form filling room. The record carries the headers of the request when
    /// there is one, otherwise the document service as its initiator. A failure of either one fails no save.
    /// </summary>
    public async Task AnnounceAsync<T>(File<T> file, bool userSubmit, bool formSubmit, string userName, IDictionary<string, StringValues> headers = null)
    {
        if (!userSubmit || formSubmit)
        {
            var action = formSubmit ? MessageAction.FormSubmit : MessageAction.UserFileUpdated;
            try
            {
                if (headers != null)
                {
                    await filesMessageService.SendAsync(action, file, headers, userName, file.Title);
                }
                else
                {
                    await filesMessageService.SendAsync(action, file, MessageInitiator.DocsService, userName, file.Title);
                }
            }
            catch (Exception e)
            {
                logger.WarnSaveNotAudited(e, file.Id.ToString());
            }
        }

        try
        {
            await webhookManager.PublishAsync(userSubmit ? WebhookTrigger.FormSubmit : WebhookTrigger.FileUpdated, file);
        }
        catch (Exception e)
        {
            logger.WarnSaveWebhookNotSent(e, file.Id.ToString());
        }
    }
}
