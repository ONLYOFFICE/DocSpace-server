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
internal static partial class EntryManagerLogger
{
    [LoggerMessage(LogLevel.Error, "The submission of form {formId} was not sent on to the forms database and the report")]
    public static partial void ErrorSubmissionNotPublished(this ILogger<EntryManager> logger, Exception exception, string formId);

    [LoggerMessage(LogLevel.Error, "The form version state of {fileId} was not updated after version {version} was saved or restored")]
    public static partial void ErrorFormVersionStateNotUpdated(this ILogger<EntryManager> logger, Exception exception, string fileId, int version);

    [LoggerMessage(LogLevel.Warning, "The check of version {version} of form {fileId} was not requested; its first submission decides its table")]
    public static partial void WarnFormVersionCheckNotRequested(this ILogger<EntryManager> logger, Exception exception, string fileId, int version);

    [LoggerMessage(LogLevel.Warning, "The letter about a submission of form {formId} was not sent")]
    public static partial void WarnFormSubmittedNotNotified(this ILogger<EntryManager> logger, Exception exception, string formId);

    [LoggerMessage(LogLevel.Warning, "The submission lock for form {formId} was not released")]
    public static partial void WarnSubmissionLockNotReleased(this ILogger<EntryManager> logger, Exception exception, string formId);

    [LoggerMessage(LogLevel.Warning, "A step after the saved submission of form {formId} failed")]
    public static partial void WarnAfterSubmissionFailed(this ILogger<EntryManager> logger, Exception exception, string formId);

    [LoggerMessage(LogLevel.Error, "Error on update {fileId} to version {version}")]
    public static partial void ErrorUpdateFile(this ILogger<EntryManager> logger, string fileId, int version, Exception exception);

    [LoggerMessage(LogLevel.Information, "Delete folder {folderId} in {parentId}")]
    public static partial void InformationDeleteFolder(this ILogger<EntryManager> logger, string folderId, string parentId);

    [LoggerMessage(LogLevel.Information, "Delete file {fileId} in {parentId}")]
    public static partial void InformationDeletefile(this ILogger<EntryManager> logger, string fileId, string parentId);

    [LoggerMessage(LogLevel.Information, "Move shared folder {folderId} from {parentId} to {toId}")]
    public static partial void InformationMoveSharedFolder(this ILogger<EntryManager> logger, string folderId, string parentId, string toId);

    [LoggerMessage(LogLevel.Information, "Move shared folder {fileId} from {parentId} to {toId}")]
    public static partial void InformationMoveSharedFile(this ILogger<EntryManager> logger, string fileId, string parentId, string toId);
}