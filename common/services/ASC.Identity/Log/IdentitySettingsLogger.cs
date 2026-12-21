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

namespace ASC.Identity.Log;

public static partial class IdentitySettingsLogger
{
    [LoggerMessage(LogLevel.Warning, "identity:region '{value}' is not 1 to 16 ASCII letters and digits; using '{default}'")]
    public static partial void WarningRegionInvalid(this ILogger logger, string value, string @default);

    [LoggerMessage(LogLevel.Warning, "identity:internalIssuer '{value}' is not an absolute http(s) address; using '{default}'")]
    public static partial void WarningInternalIssuerInvalid(this ILogger logger, string value, string @default);

    [LoggerMessage(LogLevel.Warning, "identity:peers names this node's own region '{region}'; the entry is ignored")]
    public static partial void WarningPeerIsOwnRegion(this ILogger logger, string region);

    [LoggerMessage(LogLevel.Warning, "{key} '{value}' is not a region name with an absolute http(s) address; the entry is ignored")]
    public static partial void WarningPeerInvalid(this ILogger logger, string key, string value);

    [LoggerMessage(LogLevel.Warning, "identity:dynamodb:encryption '{value}' is neither 'aes' nor 'noop'; using 'aes'")]
    public static partial void WarningDynamoDbEncryptionInvalid(this ILogger logger, string value);

    [LoggerMessage(LogLevel.Warning, "identity:dynamodb:maxRetries {maxRetries} at a timeout of {timeout} adds up to more than a minute of timeouts; using {used}")]
    public static partial void WarningDynamoDbRetriesReduced(this ILogger logger, int maxRetries, TimeSpan timeout, int used);

    [LoggerMessage(LogLevel.Warning, "identity:javaMigration:encryption '{value}' is neither 'aes' nor 'noop'; using 'aes'")]
    public static partial void WarningJavaMigrationEncryptionInvalid(this ILogger logger, string value);

    [LoggerMessage(LogLevel.Error, "identity:clients:store is 'dynamodb' but identity:dynamodb:encryptionSecret is not set: client secrets can be neither issued nor checked")]
    public static partial void ErrorDynamoDbEncryptionSecretMissing(this ILogger logger);

    [LoggerMessage(LogLevel.Warning, "identity:dynamodb:table '{value}' is not a DynamoDB table name; using '{default}'")]
    public static partial void WarningDynamoDbTableInvalid(this ILogger logger, string value, string @default);

    [LoggerMessage(LogLevel.Warning, "identity:dynamodb:region '{value}' is not an AWS region name; the SDK chooses the region")]
    public static partial void WarningDynamoDbRegionInvalid(this ILogger logger, string value);

    [LoggerMessage(LogLevel.Warning, "identity:dynamodb:serviceUrl '{value}' is not an absolute http(s) address; AWS is used")]
    public static partial void WarningDynamoDbServiceUrlInvalid(this ILogger logger, string value);

    [LoggerMessage(LogLevel.Warning, "identity:dynamodb:accessKey and secretKey are given one without the other; the SDK chooses the credentials")]
    public static partial void WarningDynamoDbKeyWithoutSecret(this ILogger logger);

    [LoggerMessage(LogLevel.Warning, "identity:dynamodb:createTable is set without identity:dynamodb:serviceUrl; no table is created in AWS")]
    public static partial void WarningDynamoDbCreateTableWithoutServiceUrl(this ILogger logger);

    [LoggerMessage(LogLevel.Information, "The DynamoDB client table {table} is ready")]
    public static partial void InformationDynamoDbTableReady(this ILogger logger, string table);

    [LoggerMessage(LogLevel.Error, "The DynamoDB client table {table} could not be created")]
    public static partial void ErrorDynamoDbTableSetup(this ILogger logger, string table, Exception exception);
}
