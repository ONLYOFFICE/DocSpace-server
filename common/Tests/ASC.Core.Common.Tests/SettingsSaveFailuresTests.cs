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


namespace ASC.Core.Common.Tests;

/// <summary>
/// The decisions of a settings save that reports its failure (SettingsManager.SaveOrThrowAsync): which serialized
/// settings are refused before the write, and which cause an exception of the write had. The exceptions are built here
/// by hand. For MySQL their shapes are pinned against a real database by SsoSettingsWriteFailureTests of
/// ASC.Web.Api.Tests: a duplicate key and a data-too-long error come wrapped in a DbUpdateException, a row deleted under
/// the write is a DbUpdateConcurrencyException, exhausted retries are a RetryLimitExceededException. The PostgreSQL
/// shapes (a unique violation and an untranslatable character wrapped in a DbUpdateException, a refused connection as a
/// bare NpgsqlException) were recorded once from PostgreSQL 17 and are pinned by no test: the test stack has no
/// PostgreSQL.
/// </summary>
[Trait("Category", "Settings")]
public class SettingsSaveFailuresTests
{
    [Fact]
    public void MaxStoredBytes_IsTheSizeOfAMySqlMediumtext()
    {
        SettingsSaveFailures.MaxStoredBytes.Should().Be(16_777_215);
    }

    [Fact]
    public void CheckStorable_AtTheLimit_IsStorable()
    {
        SettingsSaveFailures.CheckStorable(JsonString(SettingsSaveFailures.MaxStoredBytes)).Should().BeNull();
    }

    [Fact]
    public void CheckStorable_OneByteOverTheLimit_IsTooLarge()
    {
        SettingsSaveFailures.CheckStorable(JsonString(SettingsSaveFailures.MaxStoredBytes + 1)).Should().Be(SettingsSaveFailure.TooLarge);
    }

    [Fact]
    public void CheckStorable_CountsUtf8BytesNotCharacters()
    {
        // Two bytes each in UTF-8: fewer characters than the limit, more bytes.
        var text = "\"" + new string('\u0436', SettingsSaveFailures.MaxStoredBytes / 2) + "\"";

        text.Length.Should().BeLessThan(SettingsSaveFailures.MaxStoredBytes);
        SettingsSaveFailures.CheckStorable(text).Should().Be(SettingsSaveFailure.TooLarge);
    }

    [Fact]
    public void CheckStorable_NulInAStringValue_IsUnstorable()
    {
        SettingsSaveFailures.CheckStorable("{\"a\":\"x\\u0000y\"}").Should().Be(SettingsSaveFailure.UnstorableCharacter);
    }

    [Fact]
    public void CheckStorable_NulInAPropertyName_IsUnstorable()
    {
        SettingsSaveFailures.CheckStorable("{\"x\\u0000y\":1}").Should().Be(SettingsSaveFailure.UnstorableCharacter);
    }

    [Fact]
    public void CheckStorable_EscapedBackslashBeforeU0000_IsStorable()
    {
        // The value is the six characters \u0000 after a backslash, not a NUL.
        SettingsSaveFailures.CheckStorable("{\"a\":\"x\\\\u0000y\"}").Should().BeNull();
    }

    [Fact]
    public void Serialize_WritesNonAsciiAndNulAsSixByteEscapes()
    {
        // The settings serializer keeps the default encoder: what the database receives is longer than the text the
        // caller sent, so the limit is checked on the serialized form.
        var serialized = SettingsManager.Serialize(new ProbeSettings { Value = "\u0436\0" });

        serialized.Should().Be("{\"Value\":\"\\u0436\\u0000\"}");
    }

    [Fact]
    public void Serialize_ThenCheckStorable_RefusesANulFromTheCaller()
    {
        var serialized = SettingsManager.Serialize(new ProbeSettings { Value = "a\0b" });

        SettingsSaveFailures.CheckStorable(serialized).Should().Be(SettingsSaveFailure.UnstorableCharacter);
    }

    [Fact]
    public void Classify_RetryLimitExceeded_IsUnavailable()
    {
        var exception = new RetryLimitExceededException("retries exhausted", MySqlError(MySqlErrorCode.UnableToConnectToHost));

        SettingsSaveFailures.Classify(exception).Should().Be(SettingsSaveFailure.Unavailable);
    }

    [Fact]
    public void Classify_ConcurrencyException_IsConflict()
    {
        SettingsSaveFailures.Classify(new DbUpdateConcurrencyException("expected 1 row, affected 0")).Should().Be(SettingsSaveFailure.Conflict);
    }

    [Fact]
    public void Classify_MySqlDuplicateKey_IsConflict()
    {
        SettingsSaveFailures.Classify(Wrapped(MySqlError(MySqlErrorCode.DuplicateKeyEntry))).Should().Be(SettingsSaveFailure.Conflict);
    }

    [Fact]
    public void Classify_PostgresUniqueViolation_IsConflict()
    {
        SettingsSaveFailures.Classify(Wrapped(PostgresError(PostgresErrorCodes.UniqueViolation))).Should().Be(SettingsSaveFailure.Conflict);
    }

    [Fact]
    public void Classify_MySqlDataTooLong_IsTooLarge()
    {
        SettingsSaveFailures.Classify(Wrapped(MySqlError(MySqlErrorCode.DataTooLong))).Should().Be(SettingsSaveFailure.TooLarge);
    }

    [Fact]
    public void Classify_PostgresUntranslatableCharacter_IsUnstorable()
    {
        SettingsSaveFailures.Classify(Wrapped(PostgresError(PostgresErrorCodes.UntranslatableCharacter))).Should().Be(SettingsSaveFailure.UnstorableCharacter);
    }

    [Fact]
    public void Classify_RefusedPostgresConnection_IsUnavailable()
    {
        var exception = new NpgsqlException("Failed to connect to 127.0.0.1:1", new SocketException((int)SocketError.ConnectionRefused));

        exception.IsTransient.Should().BeTrue();
        SettingsSaveFailures.Classify(exception).Should().Be(SettingsSaveFailure.Unavailable);
        SettingsSaveFailures.Classify(Wrapped(exception)).Should().Be(SettingsSaveFailure.Unavailable);
    }

    [Fact]
    public void Classify_TransientMySqlErrorWithoutTheRetryStrategy_IsUnavailable()
    {
        SettingsSaveFailures.Classify(MySqlError(MySqlErrorCode.UnableToConnectToHost)).Should().Be(SettingsSaveFailure.Unavailable);
    }

    [Fact]
    public void Classify_OtherMySqlError_IsUnknown()
    {
        var error = MySqlError(MySqlErrorCode.ColumnCannotBeNull);

        error.IsTransient.Should().BeFalse();
        SettingsSaveFailures.Classify(Wrapped(error)).Should().Be(SettingsSaveFailure.Unknown);
    }

    [Fact]
    public void Classify_OtherPostgresError_IsUnknown()
    {
        SettingsSaveFailures.Classify(Wrapped(PostgresError(PostgresErrorCodes.NotNullViolation))).Should().Be(SettingsSaveFailure.Unknown);
    }

    [Fact]
    public void Classify_NotADatabaseError_IsUnknown()
    {
        SettingsSaveFailures.Classify(new InvalidOperationException("cache")).Should().Be(SettingsSaveFailure.Unknown);
    }

    private static string JsonString(int bytes)
    {
        return "\"" + new string('a', bytes - 2) + "\"";
    }

    private static DbUpdateException Wrapped(Exception inner)
    {
        return new DbUpdateException("An error occurred while saving the entity changes.", inner);
    }

    private static PostgresException PostgresError(string sqlState)
    {
        return new PostgresException("refused", "ERROR", "ERROR", sqlState);
    }

    // MySqlConnector builds its exceptions itself: every constructor is internal.
    private static MySqlException MySqlError(MySqlErrorCode code)
    {
        return (MySqlException)Activator.CreateInstance(typeof(MySqlException), BindingFlags.Instance | BindingFlags.NonPublic, null, [code, code.ToString()], null)!;
    }

    private sealed class ProbeSettings : ISettings<ProbeSettings>
    {
        public static Guid ID { get; } = new("5a1f3c3e-2b5d-4a51-9f7e-0c9b1a2d3e4f");

        public string? Value { get; set; }

        public DateTime LastModified { get; set; }

        public ProbeSettings GetDefault()
        {
            return new ProbeSettings();
        }
    }
}
