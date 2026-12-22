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

internal static partial class RecoveryKeyManagerLogger
{
    [LoggerMessage(LogLevel.Error, "The audit event {action} of the recovery key was not stored")]
    public static partial void ErrorRecoveryAuditNotStored(this ILogger<RecoveryKeyManager> logger, MessageAction action);

    [LoggerMessage(LogLevel.Warning, "Could not tell the clients that the recovery key of the portal changed")]
    public static partial void WarningRecoveryKeySocketFailed(this ILogger<RecoveryKeyManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not tell the user's clients that their recovery key pin record changed")]
    public static partial void WarningRecoveryKeyPinSocketFailed(this ILogger<RecoveryKeyManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not tell the clients that the list of recovery administrators changed")]
    public static partial void WarningRecoveryKeyAdminsSocketFailed(this ILogger<RecoveryKeyManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not tell the clients that the wraps of the recovery key changed")]
    public static partial void WarningRecoveryKeyCoverageSocketFailed(this ILogger<RecoveryKeyManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not take the former recovery administrators out of the stored list")]
    public static partial void WarningRecoveryAdminsPruneFailed(this ILogger<RecoveryKeyManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Error, "Could not store the file key of file {fileId} written for a recovery")]
    public static partial void ErrorRecoveryWriteItem(this ILogger<RecoveryKeyManager> logger, int fileId, Exception exception);

    [LoggerMessage(LogLevel.Error, "Could not check that the user still reads the room {roomId}, or delete the file keys stored for a user who does not")]
    public static partial void ErrorRecoveredKeysNotChecked(this ILogger<RecoveryKeyManager> logger, int roomId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The letter about a change of the recovery key was not queued")]
    public static partial void WarningRecoveryKeyLetterNotQueued(this ILogger<RecoveryKeyManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not release the lock of the recovery key")]
    public static partial void WarningRecoveryKeyLockReleaseFailed(this ILogger<RecoveryKeyManager> logger, Exception exception);
}
