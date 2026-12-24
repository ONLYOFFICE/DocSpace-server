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


namespace ASC.Web.Files.Classes;

/// <summary>
/// The recovery key of the portal: the public key that the keys of files of private rooms are wrapped for, so that the
/// portal owner and the recovery administrators can return access to them. A portal without a key keeps a record whose id is
/// empty: the default one, or after a deletion one with the former keys. A change starts from the stored record, so it
/// keeps what it does not change.
/// </summary>
public record RecoveryKeySettings : ISettings<RecoveryKeySettings>
{
    /// <summary>The id the server issued to the key; wraps for the key are file-key rows under this id.</summary>
    public Guid Id { get; init; }

    /// <summary>The public X25519 key, 32 bytes in base64.</summary>
    public string PublicKey { get; init; }

    /// <summary>The state of the key.</summary>
    public RecoveryKeyState State { get; init; }

    /// <summary>The server's UTC time the key was created at, or null in a record stored without it.</summary>
    public DateTime? CreatedOn { get; init; }

    /// <summary>
    /// The server's UTC time at which the last finished verification of the wraps for this key began, or null while it has none. A
    /// replacement stores a new record without it.
    /// </summary>
    public DateTime? VerifiedOn { get; init; }

    /// <summary>
    /// The server's UTC time a recovery administrator last confirmed the recovery phrase of the key at, or null. A
    /// replacement stores a new record without it.
    /// </summary>
    public DateTime? PhraseConfirmedOn { get; init; }

    /// <summary>The account that disabled the key, or null while the key is active.</summary>
    public Guid? DisabledBy { get; init; }

    /// <summary>The server's UTC time the key was disabled at, or null while the key is active.</summary>
    public DateTime? DisabledOn { get; init; }

    /// <summary>The UTC time the disabled key is deleted at with its wraps, or null while the key is active.</summary>
    public DateTime? DeletesOn { get; init; }

    /// <summary>The server's UTC time the letter about the near deletion was due, or null before it and while the key is active.</summary>
    public DateTime? DeletionNoticeOn { get; init; }

    /// <summary>The keys of the portal that were replaced or deleted, oldest first; null while there is none.</summary>
    public IReadOnlyList<FormerRecoveryKey> FormerKeys { get; init; }

    public static Guid ID => new("{2CE5DDBB-26C8-455B-9AF3-D63F26A8E02A}");

    public RecoveryKeySettings GetDefault() => new();

    /// <summary>
    /// The recovery key of the portal as stored, read past the cache, or null when it has none or the installation is not
    /// self-hosted. Also for the code <see cref="RecoveryKeyManager"/> depends on, which cannot take the manager itself.
    /// </summary>
    public static async Task<RecoveryKeySettings> ReadStoredAsync(SettingsManager settingsManager, CoreBaseSettings coreBaseSettings)
    {
        return await ReadRecordAsync(settingsManager, coreBaseSettings) is { } record && record.Id != Guid.Empty ? record : null;
    }

    /// <summary>
    /// The ids no link may take and whose file keys no link takes along when it is revoked: that of the recovery key and of
    /// every former one, read past the cache.
    /// </summary>
    public static async Task<HashSet<Guid>> ReadReservedIdsAsync(SettingsManager settingsManager, CoreBaseSettings coreBaseSettings)
    {
        var record = await ReadRecordAsync(settingsManager, coreBaseSettings);
        HashSet<Guid> ids = record == null ? [] : [record.Id, .. (record.FormerKeys ?? []).Select(k => k.Id)];
        ids.Remove(Guid.Empty);

        return ids;
    }

    /// <summary>The record as stored, read past the cache, also without a key; null when the installation is not self-hosted.</summary>
    public static async Task<RecoveryKeySettings> ReadRecordAsync(SettingsManager settingsManager, CoreBaseSettings coreBaseSettings)
    {
        // The portal's record is the row of the empty user id.
        return coreBaseSettings.Standalone ? (await settingsManager.LoadForUsersAsync<RecoveryKeySettings>([Guid.Empty]))[Guid.Empty] : null;
    }

    /// <summary>How long before the deletion the portal owner is told about it.</summary>
    public static readonly TimeSpan DeletionNotice = TimeSpan.FromHours(24);

    /// <summary>Whether this is a disabled key whose date has come.</summary>
    public bool IsDeletionDue(DateTime utcNow) => Id != Guid.Empty && State == RecoveryKeyState.Disabled && DeletesOn <= utcNow;

    /// <summary>Whether this is a disabled key with <see cref="DeletionNotice"/> or less left whose owner was not told yet.</summary>
    public bool IsDeletionNoticeDue(DateTime utcNow) =>
        Id != Guid.Empty && State == RecoveryKeyState.Disabled && DeletionNoticeOn == null && DeletesOn > utcNow && DeletesOn - utcNow <= DeletionNotice;

    /// <summary>The former keys of the portal with this key added to them.</summary>
    public IReadOnlyList<FormerRecoveryKey> FormerKeysWithThis(RecoveryKeyRetirement reason, bool phraseMayBeKnown = false) =>
        [.. FormerKeys ?? [], new FormerRecoveryKey(Id, PublicKey, DateTime.UtcNow, reason, phraseMayBeKnown)];

    public DateTime LastModified { get; set; }
}

/// <summary>
/// A recovery key the portal had before: its id stays reserved. <paramref name="RetiredOn"/> is in UTC;
/// <paramref name="PhraseMayBeKnown"/> is what the replacement said about its recovery phrase, false in a record without it.
/// </summary>
public record FormerRecoveryKey(Guid Id, string PublicKey, DateTime RetiredOn, RecoveryKeyRetirement Reason, bool PhraseMayBeKnown = false);

/// <summary>How a recovery key of the portal ended.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RecoveryKeyRetirement>))]
public enum RecoveryKeyRetirement
{
    /// <summary>Another key took its place.</summary>
    Replaced,

    /// <summary>It was deleted with its wraps.</summary>
    Deleted
}
