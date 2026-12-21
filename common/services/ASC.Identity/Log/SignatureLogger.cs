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

    // The rows are named one by one where they are decided; these count them once per run.
    [LoggerMessage(LogLevel.Warning, "Java data migrated, with rows that failed and are read again at the next start: {result}")]
    public static partial void WarningJavaDataFailed(this ILogger logger, string result);

    [LoggerMessage(LogLevel.Warning, "Java data migrated, with rows that wait and are read again at the next starts, the first of them until {waitEnds:u}: {result}")]
    public static partial void WarningJavaDataWaits(this ILogger logger, DateTime waitEnds, string result);

    [LoggerMessage(LogLevel.Warning, "Java row of client {clientId} and principal {principalId} failed to migrate; the next start reads it again")]
    public static partial void WarningJavaRowFailed(this ILogger logger, string clientId, string principalId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Java client {clientId} ({name}) of portal {tenantId} is not migrated and is not read again: {reason}")]
    public static partial void WarningJavaClientRefused(this ILogger logger, string clientId, string name, long tenantId, string reason, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Java client {clientId}: scopes {scopes} are not in the catalogue and are dropped")]
    public static partial void WarningJavaClientScopesDropped(this ILogger logger, string clientId, string scopes);

    [LoggerMessage(LogLevel.Warning, "Java client {clientId} ({name}) of portal {tenantId} is not migrated yet, the next starts read it again until {waitEnds:u}: {reason}")]
    public static partial void WarningJavaClientWaits(this ILogger logger, string clientId, string name, long tenantId, DateTime waitEnds, string reason, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Consent of {userId} to Java client {clientId} is not migrated yet, the next start reads it again: {reason}")]
    public static partial void DebugJavaConsentWaits(this ILogger logger, string userId, string clientId, string reason);

    [LoggerMessage(LogLevel.Debug, "Consent of {userId} to Java client {clientId} is not migrated: {reason}")]
    public static partial void DebugJavaConsentRefused(this ILogger logger, string userId, string clientId, string reason, Exception exception);

    [LoggerMessage(LogLevel.Debug, "The tables of the Java service are not here; there is nothing to migrate")]
    public static partial void DebugJavaTablesAbsent(this ILogger logger);

    [LoggerMessage(LogLevel.Error, "{count} Java clients are not migrated: neither identity:javaMigration:encryptionSecret nor SPRING_APPLICATION_ENCRYPTION_SECRET is set, so their secrets cannot be read; the next start tries again")]
    public static partial void ErrorJavaMigrationSecretMissing(this ILogger logger, int count);

    [LoggerMessage(LogLevel.Error, "{count} Java clients are not migrated: no Java client decrypts with the configured identity:javaMigration:encryptionSecret (or SPRING_APPLICATION_ENCRYPTION_SECRET), so it is not the secret the Java service used; nothing is recorded, set the right secret and start the service again")]
    public static partial void ErrorJavaMigrationSecretWrong(this ILogger logger, int count);

    [LoggerMessage(LogLevel.Warning, "Java client {clientId} ({name}) of portal {tenantId} is migrated with the portal's owner {ownerId} as its creator: its creator {createdBy} is not a user of its portal here")]
    public static partial void WarningJavaClientCreatorReplaced(this ILogger logger, string clientId, string name, long tenantId, string createdBy, Guid ownerId);

    [LoggerMessage(LogLevel.Debug, "Another node holds the Java migration lock; this node does not migrate")]
    public static partial void DebugJavaMigrationSkipped(this ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Error, "Migrating the Java data failed; the next start tries again")]
    public static partial void ErrorJavaMigration(this ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The secret of client {clientId} cannot be decrypted with the key of this instance; the client is shown without it")]
    public static partial void WarningClientSecretUnreadable(this ILogger logger, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The cached copy of client {clientId} was not dropped; it expires on its own")]
    public static partial void WarningClientCacheNotDropped(this ILogger logger, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The {lane} records wait for their trail and the queue is full: record {action} of portal {tenantId} is lost, {dropped} since the start")]
    public static partial void WarningClientAuditDropped(this ILogger logger, string lane, MessageAction action, int tenantId, long dropped);

    [LoggerMessage(LogLevel.Warning, "The {lane} record {action} of portal {tenantId} was not sent and is lost")]
    public static partial void WarningClientAuditNotSent(this ILogger logger, string lane, MessageAction action, int tenantId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The service stops with {count} {lane} records not sent; they are lost")]
    public static partial void WarningClientAuditLeft(this ILogger logger, string lane, int count);

    [LoggerMessage(LogLevel.Error, "The authorization request of client {clientId} was not answered; the client gets server_error")]
    public static partial void ErrorAuthorizationNotAnswered(this ILogger logger, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The consent request of client {clientId} was not put back after a decision that failed; the user starts the authorization again")]
    public static partial void WarningConsentStateNotRestored(this ILogger logger, string clientId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The pruning stopped before its end, after removing {tokens} tokens, {authorizations} authorizations and {consents} consents unused since {cutoff}")]
    public static partial void WarningGrantsPrunedInPart(this ILogger logger, int tokens, long authorizations, int consents, DateTime cutoff);

    [LoggerMessage(LogLevel.Warning, "The grants of client {applicationId} are kept: the client store holds neither the client nor a record of its removal. A wrong identity:clients:store, identity:dynamodb:table or region gives the same answer for every client")]
    public static partial void WarningRemovedClientWithoutRecord(this ILogger logger, string applicationId);

    [LoggerMessage(LogLevel.Warning, "Java {row} kept failing until {waitEnds:u}, is not migrated and is not read again")]
    public static partial void WarningJavaRowRefusedAfterFailures(this ILogger logger, string row, DateTime waitEnds);

    [LoggerMessage(LogLevel.Debug, "No Java client or consent is left to migrate")]
    public static partial void DebugJavaNothingToMigrate(this ILogger logger);

    [LoggerMessage(LogLevel.Warning, "Java client {clientId} ({name}) of portal {tenantId} waited until {waitEnds:u}, is not migrated and is not read again: {reason}")]
    public static partial void WarningJavaClientWaitEnded(this ILogger logger, string clientId, string name, long tenantId, DateTime waitEnds, string reason);

    [LoggerMessage(LogLevel.Warning, "Java client {clientId} ({name}) of portal {tenantId} is migrated without its {kind} address {address}: {reason}")]
    public static partial void WarningJavaClientAddressDropped(this ILogger logger, string clientId, string name, long tenantId, string kind, string address, string reason);

    [LoggerMessage(LogLevel.Warning, "{count} consents to Java client {clientId} are not migrated and are not read again: {reason}")]
    public static partial void WarningJavaConsentsRefused(this ILogger logger, int count, string clientId, string reason);
}
