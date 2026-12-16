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

public static partial class SignatureLogger
{
    [LoggerMessage(LogLevel.Information, "x-signature refused: {reason}")]
    public static partial void InformationSignatureRefused(this ILogger logger, string reason, Exception exception);

    [LoggerMessage(LogLevel.Error, "Application API {method} {path} failed")]
    public static partial void ErrorApplicationApi(this ILogger logger, string method, string path, Exception exception);

    [LoggerMessage(LogLevel.Information, "Created the service keys: {uses}")]
    public static partial void InformationServerKeysCreated(this ILogger logger, string uses);

    [LoggerMessage(LogLevel.Warning, "Stored key {keyId} cannot be read with the instance key and is skipped")]
    public static partial void WarningServerKeyUnreadable(this ILogger logger, string keyId, Exception exception);

    [LoggerMessage(LogLevel.Error, "Audit record {action} for client {clientId} was not written")]
    public static partial void ErrorClientAudit(this ILogger logger, MessageAction action, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Error, "Client {clientId} of an authorization request could not be read")]
    public static partial void ErrorAuthorizeClient(this ILogger logger, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The consent state of client {clientId} cannot be read; the decision is refused as temporarily unavailable")]
    public static partial void WarningConsentStateNotRead(this ILogger logger, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The consent state of client {clientId} cannot be taken; the decision is refused as temporarily unavailable")]
    public static partial void WarningConsentStateNotTaken(this ILogger logger, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Information, "Removed {tokens} tokens, {authorizations} authorizations and {consents} consents unused since {cutoff}")]
    public static partial void InformationGrantsPruned(this ILogger logger, int tokens, long authorizations, int consents, DateTime cutoff);

    [LoggerMessage(LogLevel.Information, "Removed {tokens} tokens and {authorizations} authorizations of removed client {applicationId}")]
    public static partial void InformationRemovedClientCleaned(this ILogger logger, string applicationId, int tokens, int authorizations);

    [LoggerMessage(LogLevel.Warning, "The grants of removed client {applicationId} were not removed")]
    public static partial void WarningRemovedClientCleanup(this ILogger logger, string applicationId, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Another node holds the pruning lock; this pass is skipped")]
    public static partial void DebugPruneSkipped(this ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Forwarding {path} to region {region} failed: {error}; answered 502")]
    public static partial void WarningForwardFailed(this ILogger logger, string path, string region, string error, Exception exception);

    [LoggerMessage(LogLevel.Error, "Removing the unused authorizations failed; the next pass tries again")]
    public static partial void ErrorPrune(this ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "Java data migrated: {result}")]
    public static partial void InformationJavaDataMigrated(this ILogger logger, string result);

    // A row that failed, or waits before the limit, is read again at the next start: the rows at Debug, their count once
    // per run at Warning.
    [LoggerMessage(LogLevel.Warning, "Java data migrated, with rows that failed and are read again at the next start: {result}")]
    public static partial void WarningJavaDataFailed(this ILogger logger, string result);

    [LoggerMessage(LogLevel.Warning, "Java data migrated, with rows that wait and are read again at the next starts until {waitEnds:u}: {result}")]
    public static partial void WarningJavaDataWaits(this ILogger logger, DateTime waitEnds, string result);

    [LoggerMessage(LogLevel.Warning, "{count} Java rows waited past {waitEnds:u} and are refused for good")]
    public static partial void WarningJavaWaitEnded(this ILogger logger, int count, DateTime waitEnds);

    [LoggerMessage(LogLevel.Debug, "Java row of client {clientId} and principal {principalId} failed to migrate; the next start reads it again")]
    public static partial void DebugJavaRowFailed(this ILogger logger, string clientId, string principalId, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Java client {clientId} is not migrated: {reason}")]
    public static partial void DebugJavaClientRefused(this ILogger logger, string clientId, string reason, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Java client {clientId}: scopes {scopes} are not in the catalogue and are dropped")]
    public static partial void WarningJavaClientScopesDropped(this ILogger logger, string clientId, string scopes);

    [LoggerMessage(LogLevel.Debug, "Java row of client {clientId} and principal {principalId} waited past the limit and is refused for good")]
    public static partial void DebugJavaRowWaitEnded(this ILogger logger, string clientId, string principalId);

    [LoggerMessage(LogLevel.Debug, "Java client {clientId} is not migrated yet, the next start reads it again: {reason}")]
    public static partial void DebugJavaClientWaits(this ILogger logger, string clientId, string reason, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Consent of {userId} to Java client {clientId} is not migrated yet, the next start reads it again: {reason}")]
    public static partial void DebugJavaConsentWaits(this ILogger logger, string userId, string clientId, string reason);

    [LoggerMessage(LogLevel.Debug, "Consent of {userId} to Java client {clientId} is not migrated: {reason}")]
    public static partial void DebugJavaConsentRefused(this ILogger logger, string userId, string clientId, string reason, Exception exception);

    [LoggerMessage(LogLevel.Debug, "The tables of the Java service are not here; there is nothing to migrate")]
    public static partial void DebugJavaTablesAbsent(this ILogger logger);

    [LoggerMessage(LogLevel.Error, "The Java data is not migrated: neither identity:javaMigration:encryptionSecret nor SPRING_APPLICATION_ENCRYPTION_SECRET is set, so the client secrets cannot be read; the next start tries again")]
    public static partial void ErrorJavaMigrationSecretMissing(this ILogger logger);

    [LoggerMessage(LogLevel.Debug, "Another node holds the Java migration lock; this node does not migrate")]
    public static partial void DebugJavaMigrationSkipped(this ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Error, "Migrating the Java data failed; the next start tries again")]
    public static partial void ErrorJavaMigration(this ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The secret of client {clientId} cannot be decrypted with the key of this instance; the client is shown without it")]
    public static partial void WarningClientSecretUnreadable(this ILogger logger, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The cached copy of client {clientId} was not dropped; it expires on its own")]
    public static partial void WarningClientCacheNotDropped(this ILogger logger, string clientId, Exception exception);
}
