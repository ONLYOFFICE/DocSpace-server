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


namespace ASC.Files.Core.Log;

internal static partial class DocumentBuilderFormFillerLogger
{
    [LoggerMessage(LogLevel.Information, "Form {formId} filled through the document builder into file {resultId}, submitted: {submitted}")]
    public static partial void InformationFormFilled(this ILogger<DocumentBuilderFormFiller> logger, int formId, int resultId, bool submitted);

    [LoggerMessage(LogLevel.Warning, "The fill-form draft {draftId} was not deleted")]
    public static partial void WarnDraftNotDeleted(this ILogger<DocumentBuilderFormFiller> logger, Exception exception, int draftId);

    [LoggerMessage(LogLevel.Warning, "The submission of form {resultId} was not recorded in the audit trail")]
    public static partial void WarnSubmissionNotAudited(this ILogger<DocumentBuilderFormFiller> logger, Exception exception, int resultId);

    [LoggerMessage(LogLevel.Warning, "The clients showing form {formId} were not told it was filled")]
    public static partial void WarnFormUpdateNotSent(this ILogger<DocumentBuilderFormFiller> logger, Exception exception, int formId);

    [LoggerMessage(LogLevel.Warning, "The save of form {fileId} was not recorded in the audit trail")]
    public static partial void WarnSaveNotAudited(this ILogger<DocumentBuilderFormFiller> logger, Exception exception, int fileId);

    [LoggerMessage(LogLevel.Warning, "The save of form {fileId} was not sent to the webhooks")]
    public static partial void WarnSaveWebhookNotSent(this ILogger<DocumentBuilderFormFiller> logger, Exception exception, int fileId);

    [LoggerMessage(LogLevel.Warning, "The submission of form {resultId} was not sent to the webhooks")]
    public static partial void WarnSubmissionWebhookNotSent(this ILogger<DocumentBuilderFormFiller> logger, Exception exception, int resultId);

    [LoggerMessage(LogLevel.Warning, "The document service did not list the fields of form {fileId}")]
    public static partial void WarnFieldsNotListed(this ILogger<DocumentBuilderFormFiller> logger, Exception exception, int fileId);
}
