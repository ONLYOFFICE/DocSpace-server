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
/// The file keys that let people open one file of an end-to-end encrypted private room.
/// </summary>
public class AccessRequestDto<T>
{
    /// <summary>
    /// The file the keys are issued for; it has to lie in a private room.
    /// </summary>
    /// <example>12345</example>
    [FromRoute(Name = "fileId")]
    public required T FileId { get; set; }

    /// <summary>
    /// One key per account that is to open the file. The keys of the accounts named here are replaced and the keys of
    /// everybody else are left as they are, so sending no entry for a person does not revoke that person's key.
    /// </summary>
    /// <example type="array">
    /// [
    /// {
    /// "userId": "00000000-0000-0000-0000-000000000000",
    /// "publicKeyId": "00000000-0000-0000-0000-000000000000",
    /// "privateKeyEnc": "encrypted_key_string"
    /// }
    /// ]
    /// </example>
    [FromBody]
    public IEnumerable<AccessRequestKeyDto> Keys { get; set; }
}

/// <summary>
/// The file key issued to one account.
/// </summary>
public class AccessRequestKeyDto
{
    /// <summary>
    /// The account that is to open the file with this key; it has to have read access to the file.
    /// </summary>
    /// <example>00000000-0000-0000-0000-000000000000</example>
    public Guid UserId { get; set; }

    /// <summary>
    /// The public key the file key was encrypted with, as reported for that account by
    /// `GET api/2.0/files/file/{fileId}/publickeys`. For the recovery key of the portal, the id of the key itself.
    /// </summary>
    /// <example>00000000-0000-0000-0000-000000000000</example>
    public Guid PublicKeyId { get; set; }

    /// <summary>
    /// The key of the file itself, encrypted by the client with that public key, so that the plain key never reaches
    /// the portal.
    /// </summary>
    /// <example>encrypted_key_string</example>
    public string PrivateKeyEnc { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.None, PropertyNameMappingStrategy = PropertyNameMappingStrategy.CaseInsensitive)]
public static partial class AccessRequestKeyDtoMapper
{
    public static partial IEnumerable<FileKeyData> Project(this IEnumerable<AccessRequestKeyDto> source);
}
