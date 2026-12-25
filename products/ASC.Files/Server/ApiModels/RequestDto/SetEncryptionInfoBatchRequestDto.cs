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
/// The file keys of one file in a call that issues keys for several files.
/// </summary>
public class SetEncryptionInfoBatchItemRequest
{
    /// <summary>
    /// The file the keys are issued for. It has to lie in a private room, and its id is a number.
    /// </summary>
    /// <example>12345</example>
    public int FileId { get; set; }

    /// <summary>
    /// One key per recipient of the file, at most 500, in the shape `PUT api/2.0/files/{fileId}/access` takes.
    /// </summary>
    /// <example type="array">
    /// [
    /// {
    /// "userId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5",
    /// "publicKeyId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5",
    /// "privateKeyEnc": "SFBLRQIB..."
    /// }
    /// ]
    /// </example>
    public IEnumerable<AccessRequestKeyDto> Keys { get; set; }
}

/// <summary>
/// The files whose own file keys the caller reads.
/// </summary>
public class GetOwnEncryptionInfoBatchRequestDto
{
    /// <summary>
    /// The files to read the caller's file keys of, by their numeric ids, at most 200.
    /// </summary>
    /// <example>[12345, 12346]</example>
    public List<int> FileIds { get; set; }
}
