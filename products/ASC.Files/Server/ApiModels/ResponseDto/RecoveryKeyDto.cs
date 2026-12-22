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


namespace ASC.Files.Core.ApiModels.ResponseDto;

/// <summary>
/// The recovery key of the portal: a public key that clients wrap the keys of files of private rooms for, so that the
/// portal owner and the recovery administrators can return access to those files.
/// </summary>
public class RecoveryKeyDto
{
    /// <summary>
    /// The id the server issued to the key. A wrap for the key is sent with this id as its `userId` and `publicKeyId`.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public required Guid Id { get; set; }

    /// <summary>
    /// The public X25519 key, 32 bytes in base64.
    /// </summary>
    /// <example>q83vEjRWeJCrze8SNFZ4kKvN7xI0VniQq83vEjRWeJA=</example>
    public required string PublicKey { get; set; }

    /// <summary>
    /// The state of the key. `active`: clients wrap new file keys for it. `disabled`: they wrap nothing for it, and the
    /// key is deleted at `deletesOn`.
    /// </summary>
    /// <example>active</example>
    public required RecoveryKeyState State { get; set; }

    /// <summary>
    /// True when the caller may give users access to their files back with this key: the portal owner, or a
    /// DocSpace admin on the list of recovery administrators. Absent for anybody else.
    /// </summary>
    /// <example>true</example>
    public bool? IsRecoveryAdmin { get; set; }

    /// <summary>
    /// The account that disabled the key. Present only while the key is disabled, and only for a caller with
    /// `isRecoveryAdmin`.
    /// </summary>
    /// <example>9924256B-447C-4F19-9dbd-8ad8c39e8ff5</example>
    public Guid? DisabledBy { get; set; }

    /// <summary>
    /// When the key was disabled. Present only while the key is disabled, and only for a caller with `isRecoveryAdmin`.
    /// </summary>
    /// <example>2026-12-18T10:15:00.0000000+03:00</example>
    public ApiDateTime DisabledOn { get; set; }

    /// <summary>
    /// When the key is deleted with all its wraps. From this time on the key can no longer be enabled; a time in the past
    /// means the deletion has not finished yet. Present only while the key is disabled, and only for a caller with
    /// `isRecoveryAdmin`.
    /// </summary>
    /// <example>2026-12-25T10:15:00.0000000+03:00</example>
    public ApiDateTime DeletesOn { get; set; }

    /// <summary>
    /// When somebody last confirmed the recovery phrase of the key, its 24 words. Absent while nobody has, and for a caller
    /// without `isRecoveryAdmin`.
    /// </summary>
    /// <example>2026-12-18T10:15:00.0000000+03:00</example>
    public ApiDateTime PhraseConfirmedOn { get; set; }
}

/// <summary>
/// The recovery key as the answers hold it; its times need the time zone of the portal.
/// </summary>
[Scope]
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class RecoveryKeyMapper(ApiDateTimeHelper apiDateTimeHelper)
{
    /// <summary>
    /// The key as the file settings report it: who disabled it and the times go to a recovery administrator alone.
    /// </summary>
    public RecoveryKeyDto MapKey(RecoveryKeySettings source, bool isRecoveryAdmin)
    {
        if (!isRecoveryAdmin)
        {
            return MapPublicKey(source);
        }

        var key = MapWholeKey(source);
        key.IsRecoveryAdmin = true;

        return key;
    }

    [MapperIgnoreTarget(nameof(RecoveryKeyDto.IsRecoveryAdmin))]
    [MapperIgnoreTarget(nameof(RecoveryKeyDto.DisabledBy))]
    [MapperIgnoreTarget(nameof(RecoveryKeyDto.DisabledOn))]
    [MapperIgnoreTarget(nameof(RecoveryKeyDto.DeletesOn))]
    [MapperIgnoreTarget(nameof(RecoveryKeyDto.PhraseConfirmedOn))]
    private partial RecoveryKeyDto MapPublicKey(RecoveryKeySettings source);

    [MapperIgnoreTarget(nameof(RecoveryKeyDto.IsRecoveryAdmin))]
    private partial RecoveryKeyDto MapWholeKey(RecoveryKeySettings source);

    private ApiDateTime MapDate(DateTime? value)
    {
        return value is { } date ? apiDateTimeHelper.Get(date) : null;
    }
}
