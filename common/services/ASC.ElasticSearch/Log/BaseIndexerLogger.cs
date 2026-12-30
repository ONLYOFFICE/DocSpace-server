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

namespace ASC.ElasticSearch.Log;
internal static partial class BaseIndexerLogger
{
    [LoggerMessage(LogLevel.Debug, "Index: {indexName}, Count {count}, Max: {max}, Min: {min}")]
    public static partial void DebugIndex(this ILogger logger, string indexName, int count, int max, int min);

    [LoggerMessage(LogLevel.Debug, "index completed {indexName}")]
    public static partial void DebugIndexCompleted(this ILogger logger, string indexName);

    [LoggerMessage(LogLevel.Debug, "Delete {indexName}")]
    public static partial void DebugIndexDeleted(this ILogger logger, string indexName);

    [LoggerMessage(LogLevel.Error, "CreateIfNotExist")]
    public static partial void ErrorCreateIfNotExist(this ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Error, "Create index {indexName}: {reason}")]
    public static partial void ErrorCreateIndex(this ILogger logger, string indexName, string reason);

    [LoggerMessage(LogLevel.Error, "Recreate index {indexName}")]
    public static partial void ErrorRecreateIndex(this ILogger logger, string indexName, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Reindex {indexName} skipped: OpenSearch does not answer")]
    public static partial void WarningReindexSkipped(this ILogger logger, string indexName);

    [LoggerMessage(LogLevel.Warning, "Select ids from {indexName}: {count} of {total} hits carry no id in the doc values, the ids are not returned")]
    public static partial void WarningHitsWithoutId(this ILogger logger, string indexName, int count, int total);

    [LoggerMessage(LogLevel.Error, "Ping before reindex {indexName}")]
    public static partial void ErrorPing(this ILogger logger, string indexName, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Index {indexName}: the extraction of document {id} was not read, the content is parsed")]
    public static partial void DebugReadExtraction(this ILogger logger, string indexName, string id, Exception exception);

    [LoggerMessage(LogLevel.Error, "CheckExist {indexName}")]
    public static partial void ErrorCheckExist(this ILogger logger, string indexName, Exception exception);

    [LoggerMessage(LogLevel.Error, "Bulk index {indexName}: document {id} refused: {reason}")]
    public static partial void ErrorBulkItem(this ILogger logger, string indexName, string id, string reason);
}