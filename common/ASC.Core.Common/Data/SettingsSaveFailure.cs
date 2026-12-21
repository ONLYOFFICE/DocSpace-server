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

namespace ASC.Core.Common.Settings;

/// <summary>
/// Why settings could not be saved, for a caller that answers each cause with its own status.
/// </summary>
public enum SettingsSaveFailure
{
    /// <summary>
    /// None of the causes below: a fault of the server.
    /// </summary>
    Unknown,

    /// <summary>
    /// The serialized settings are longer than the settings column holds.
    /// </summary>
    TooLarge,

    /// <summary>
    /// A string of the settings holds a character the database cannot store: a NUL in a PostgreSQL <c>jsonb</c> value.
    /// </summary>
    UnstorableCharacter,

    /// <summary>
    /// The database did not answer: the MySQL connection retries ran out, or a PostgreSQL connection failed.
    /// </summary>
    Unavailable,

    /// <summary>
    /// The write found the row already inserted or already deleted, as when another save or reset of the same settings
    /// runs at the same moment.
    /// </summary>
    Conflict
}

/// <summary>
/// A save of settings that failed for a known cause. The cause of an unknown failure is thrown as it is.
/// </summary>
public class SettingsSaveException(SettingsSaveFailure failure, Exception innerException = null)
    : Exception($"Settings could not be saved: {failure}", innerException)
{
    public SettingsSaveFailure Failure { get; } = failure;
}

/// <summary>
/// The decisions of <see cref="SettingsManager.SaveOrThrowAsync{T}(T)"/>: whether serialized settings can be stored,
/// and which cause a failed write had. No I/O, so each boundary has a unit test.
/// </summary>
public static class SettingsSaveFailures
{
    /// <summary>
    /// The longest value of <c>webstudio_settings.Data</c>, in UTF-8 bytes: a MySQL <c>mediumtext</c> holds
    /// 16 777 215 bytes. A PostgreSQL <c>jsonb</c> value holds more, so this one limit covers both databases.
    /// </summary>
    public const int MaxStoredBytes = 16_777_215;

    /// <summary>
    /// Whether the serialized settings can be written as they are: <see cref="SettingsSaveFailure.TooLarge"/> above
    /// <see cref="MaxStoredBytes"/>, <see cref="SettingsSaveFailure.UnstorableCharacter"/> for a NUL in a string or a
    /// property name, otherwise null. The NUL is looked for in the unescaped strings, so an escaped backslash
    /// followed by <c>u0000</c> is not one.
    /// </summary>
    public static SettingsSaveFailure? CheckStorable(string serialized)
    {
        ArgumentNullException.ThrowIfNull(serialized);

        if (Encoding.UTF8.GetByteCount(serialized) > MaxStoredBytes)
        {
            return SettingsSaveFailure.TooLarge;
        }

        // The serializer writes a NUL only as an escape; text without one needs no parsing.
        if (!serialized.Contains("\\u0000", StringComparison.Ordinal))
        {
            return null;
        }

        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(serialized));

        while (reader.Read())
        {
            if (reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName && reader.GetString().Contains('\0'))
            {
                return SettingsSaveFailure.UnstorableCharacter;
            }
        }

        return null;
    }

    /// <summary>
    /// The cause of an exception thrown while settings were written. A cause not named here is
    /// <see cref="SettingsSaveFailure.Unknown"/>.
    /// </summary>
    public static SettingsSaveFailure Classify(Exception exception)
    {
        switch (exception)
        {
            // The MySQL retry strategy (EnableRetryOnFailure) gave up on a transient error.
            case RetryLimitExceededException:
                return SettingsSaveFailure.Unavailable;
            // A row read before the write was deleted by then: the write affected 0 rows. The row has no concurrency
            // token, so a row another request only changed is still written.
            case DbUpdateConcurrencyException:
                return SettingsSaveFailure.Conflict;
        }

        var dbException = exception as DbException ?? (exception as DbUpdateException)?.InnerException as DbException;

        return dbException switch
        {
            // Two first saves both found no row and both inserted.
            MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry } => SettingsSaveFailure.Conflict,
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } => SettingsSaveFailure.Conflict,
            MySqlException { ErrorCode: MySqlErrorCode.DataTooLong } => SettingsSaveFailure.TooLarge,
            PostgresException { SqlState: PostgresErrorCodes.UntranslatableCharacter } => SettingsSaveFailure.UnstorableCharacter,
            // PostgreSQL has no retry strategy, so a failed connection or a timeout arrives as it is.
            { IsTransient: true } => SettingsSaveFailure.Unavailable,
            _ => SettingsSaveFailure.Unknown
        };
    }
}
