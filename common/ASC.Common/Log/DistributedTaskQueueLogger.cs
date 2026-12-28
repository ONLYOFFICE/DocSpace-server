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

namespace ASC.Common.Log;
internal static partial class DistributedTaskQueueLogger
{
    [LoggerMessage(LogLevel.Trace, "EnqueueTask '{DistributedTaskId}' by instanse id '{instanceId}'")]
    public static partial void TraceEnqueueTask(this ILogger logger, string DistributedTaskId, int instanceId);

    [LoggerMessage(LogLevel.Trace, "Publication DistributedTask '{DistributedTaskId}' by instanse id '{instanceId}' ")]
    public static partial void TracePublicationDistributedTask(this ILogger logger, string DistributedTaskId, int instanceId);

    [LoggerMessage(LogLevel.Warning, "The record of the task '{distributedTaskId}', which waits for a thread, was not refreshed; the next tick tries again")]
    public static partial void WarningRefreshWaitingTask(this ILogger logger, string distributedTaskId, Exception exception);

    [LoggerMessage(LogLevel.Information, "The task '{distributedTaskId}' was cancelled while it waited for a thread; its job is not run")]
    public static partial void InformationWaitingTaskDequeued(this ILogger logger, string distributedTaskId);

    [LoggerMessage(LogLevel.Warning, "The cancel mark of the task '{distributedTaskId}' was not read; the task is handled as one without the mark")]
    public static partial void WarningCancelMarkNotRead(this ILogger logger, string distributedTaskId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The record of the task '{distributedTaskId}' was not written when a thread took the task; the job runs, and the record keeps the time of its last refresh")]
    public static partial void WarningTakenTaskNotPublished(this ILogger logger, string distributedTaskId, Exception exception);
}