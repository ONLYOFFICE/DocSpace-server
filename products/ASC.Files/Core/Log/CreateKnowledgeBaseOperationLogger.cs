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

internal static partial class CreateKnowledgeBaseOperationLogger
{
    [LoggerMessage(LogLevel.Error, "CreateKnowledgeBaseOperation: the Knowledge room was not made from the room {sourceRoomId}")]
    public static partial void ErrorCreateKnowledgeBase(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int sourceRoomId);

    [LoggerMessage(LogLevel.Error, "CreateKnowledgeBaseOperation: the Knowledge room {roomId} of a failed job was not taken back")]
    public static partial void ErrorRollbackKnowledgeBase(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the file {fileId} was not copied and is skipped")]
    public static partial void WarningCanNotCopyFile(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int fileId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the Knowledge room {roomId} was created, but its audit record was not written")]
    public static partial void WarningCanNotRecordRoomCreated(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the Knowledge room {roomId} was created, but an announcement of it failed")]
    public static partial void WarningCanNotAnnounceRoom(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the copy {fileId} was made, but its audit record was not written")]
    public static partial void WarningCanNotRecordCopy(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int fileId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the copy {fileId} was made, but its webhook was not published")]
    public static partial void WarningCanNotPublishCopyWebhook(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int fileId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the copy {fileId} was made, but its socket event was not sent")]
    public static partial void WarningCanNotSendCopyEvent(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int fileId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the record of the job for the room {sourceRoomId} was not published")]
    public static partial void WarningCanNotPublishProgress(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int sourceRoomId);

    [LoggerMessage(LogLevel.Error, "CreateKnowledgeBaseOperation: the copy {fileId} in the Knowledge room {roomId} of a failed job was not deleted, the room is kept")]
    public static partial void ErrorRollbackKnowledgeBaseCopy(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int fileId, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the job {taskId} for the room {sourceRoomId} does not start: {start}")]
    public static partial void WarningJobWithoutRecord(this ILogger<CreateKnowledgeBaseOperation> logger, string taskId, int sourceRoomId, KnowledgeBaseJobStart start);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the record of the job {taskId} for the room {sourceRoomId} is gone, the job stops and takes its work back")]
    public static partial void WarningJobReplaced(this ILogger<CreateKnowledgeBaseOperation> logger, string taskId, int sourceRoomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the record of the job {taskId} could not be read, the job goes on")]
    public static partial void WarningCanNotReadRecord(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, string taskId);

    [LoggerMessage(LogLevel.Error, "CreateKnowledgeBaseOperation: the Knowledge room {roomId} of a failed job could not be read and is kept")]
    public static partial void ErrorReadKnowledgeBaseForRollback(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the announcement of the deletion of the Knowledge room {roomId} of a failed job could not be prepared")]
    public static partial void WarningCanNotPrepareRollbackAnnouncement(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the copy of the file {fileId} failed after its file {copyId} was saved in the Knowledge room {roomId}; the file is counted as a copy")]
    public static partial void WarningCopySavedByFailedCopy(this ILogger<CreateKnowledgeBaseOperation> logger, int fileId, int copyId, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the Knowledge room {roomId} could not be read after the copy of the file {fileId} failed")]
    public static partial void WarningCanNotReadRoomAfterFailedCopy(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int fileId, int roomId);

    [LoggerMessage(LogLevel.Error, "CreateKnowledgeBaseOperation: the files of the Knowledge room {roomId} of a failed job could not be listed, the room is kept")]
    public static partial void ErrorRollbackKnowledgeBaseContent(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the Knowledge room {roomId} of a failed job holds a file or a folder the job did not make, so it is kept")]
    public static partial void WarningRollbackKeepsForeignContent(this ILogger<CreateKnowledgeBaseOperation> logger, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the Knowledge room {roomId} of a failed job was deleted, but an announcement of it failed")]
    public static partial void WarningCanNotAnnounceRollback(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the copies in the Knowledge room {roomId} of a failed job could not be read, so their deletion is not announced")]
    public static partial void WarningCanNotReadCopiesForRollback(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int roomId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the announcement of the deletion of the copy {fileId} by a failed job could not be prepared")]
    public static partial void WarningCanNotPrepareCopyDeletedAnnouncement(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int fileId);

    [LoggerMessage(LogLevel.Warning, "CreateKnowledgeBaseOperation: the copy {fileId} was deleted by a failed job, but an announcement of it failed")]
    public static partial void WarningCanNotAnnounceCopyDeleted(this ILogger<CreateKnowledgeBaseOperation> logger, Exception exception, int fileId);

    [LoggerMessage(LogLevel.Warning, "KnowledgeBaseFromRoomService: the record {taskId} of a job that was not queued was not removed")]
    public static partial void WarningCanNotRemoveRecord(this ILogger<KnowledgeBaseFromRoomService> logger, Exception exception, string taskId);
}
