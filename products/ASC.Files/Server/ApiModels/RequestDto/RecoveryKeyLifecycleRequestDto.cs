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
namespace ASC.Files.ApiModels.RequestDto;

/// <summary>
/// The recovery key whose state is changed, and the caller's password.
/// </summary>
public class ChangeRecoveryKeyStateRequestDto
{
    /// <summary>
    /// The id of the recovery key the caller sees: the `id` of `recoveryKey` of `GET api/2.0/files/settings`.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public Guid? Id { get; set; }

    /// <summary>
    /// The caller's own password, hashed the way the client hashes it for `POST api/2.0/authentication`, sent as
    /// `passwordHash` there.
    /// </summary>
    /// <example>a7a4a1c2f0e4b9d6c3e8f1a2b5c4d7e6f9a8b1c2d5e4f7a6b9c8d1e2f5a4b7c6</example>
    public string PasswordHash { get; set; }
}

/// <summary>
/// The former recovery key whose wraps are deleted, and the caller's password.
/// </summary>
public class DeleteFormerRecoveryKeyWrapsRequestDto
{
    /// <summary>
    /// The id of the key that was replaced last: the `id` of `formerKey` of `recoveryKey` in `GET api/2.0/files/settings`.
    /// </summary>
    /// <example>5b0c7d9e-1f2a-4b3c-8d4e-5f6a7b8c9d0e</example>
    public Guid? Id { get; set; }

    /// <summary>
    /// The caller's own password, hashed the way the client hashes it for `POST api/2.0/authentication`, sent as
    /// `passwordHash` there.
    /// </summary>
    /// <example>a7a4a1c2f0e4b9d6c3e8f1a2b5c4d7e6f9a8b1c2d5e4f7a6b9c8d1e2f5a4b7c6</example>
    public string PasswordHash { get; set; }
}

/// <summary>
/// The recovery key whose recovery phrase was confirmed.
/// </summary>
public class SetRecoveryKeyPhraseConfirmedRequestDto
{
    /// <summary>
    /// The id of the recovery key the confirmed phrase belongs to: the `id` of `recoveryKey` of
    /// `GET api/2.0/files/settings`.
    /// </summary>
    /// <example>3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b</example>
    public Guid? Id { get; set; }
}
