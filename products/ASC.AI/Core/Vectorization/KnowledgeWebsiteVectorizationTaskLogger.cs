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

namespace ASC.AI.Core.Vectorization;

internal static partial class KnowledgeWebsiteVectorizationTaskLogger
{
    [LoggerMessage(LogLevel.Error, "The indexing of website {websiteId} failed")]
    public static partial void ErrorKnowledgeWebsiteVectorizationFailed(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, Exception exception);

    [LoggerMessage(LogLevel.Error, "The indexing of website {websiteId} did not start, its chunks and its status are left as they are")]
    public static partial void ErrorKnowledgeWebsiteVectorizationNotStarted(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, Exception exception);

    [LoggerMessage(LogLevel.Information, "The indexing of website {websiteId} was not started: the website is {status}")]
    public static partial void InformationKnowledgeWebsiteNotInProgress(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, VectorizationStatus status);

    [LoggerMessage(LogLevel.Warning, "The page of website {websiteId} was not read: {outcome}")]
    public static partial void WarningKnowledgeWebsitePageNotRead(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, string outcome, Exception? exception);

    [LoggerMessage(LogLevel.Warning, "The page of website {websiteId} holds no text")]
    public static partial void WarningKnowledgeWebsitePageWithoutText(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId);

    [LoggerMessage(LogLevel.Warning, "The text of the page of website {websiteId} has {length} bytes, more than the {maxLength} allowed")]
    public static partial void WarningKnowledgeWebsitePageTooLong(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, int length, long maxLength);

    [LoggerMessage(LogLevel.Information, "The indexing of website {websiteId} stopped: the website was deleted")]
    public static partial void InformationKnowledgeWebsiteDeletedWhileIndexed(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId);

    [LoggerMessage(LogLevel.Information, "The failed indexing of website {websiteId} left the website to another run")]
    public static partial void InformationKnowledgeWebsiteTakenByAnotherRun(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId);

    [LoggerMessage(LogLevel.Warning, "The indexing of website {websiteId} ended without its heartbeat, so the website is not written as indexed")]
    public static partial void WarningKnowledgeWebsiteHeartBeatLost(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, Exception? exception);

    [LoggerMessage(LogLevel.Warning, "The chunks of website {websiteId} whose indexing failed were not deleted")]
    public static partial void WarningKnowledgeWebsiteChunksNotDeleted(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The heartbeat of the indexing of website {websiteId} was not released")]
    public static partial void WarningKnowledgeWebsiteHeartBeatNotReleased(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The status {status} of website {websiteId} was not written")]
    public static partial void WarningKnowledgeWebsiteStatusNotWritten(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, VectorizationStatus status, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The update event of website {websiteId} was not sent")]
    public static partial void WarningKnowledgeWebsiteEventNotSent(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int websiteId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The update of room {roomId} after the indexing of its website {websiteId} was not sent")]
    public static partial void WarningKnowledgeWebsiteRoomUpdateNotSent(this ILogger<KnowledgeWebsiteVectorizationTask> logger, int roomId, int websiteId, Exception exception);
}
