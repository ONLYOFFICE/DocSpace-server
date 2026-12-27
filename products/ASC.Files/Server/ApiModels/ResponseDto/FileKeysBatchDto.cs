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
/// The refusal of one file in a call that handles several files, or the failure to store its keys.
/// </summary>
public class FileKeysBatchErrorDto
{
    /// <summary>
    /// The HTTP status code that says why this item was refused. 500 when the key of this file could not be stored, so
    /// the item can be sent again.
    /// </summary>
    /// <example>403</example>
    public required int StatusCode { get; set; }

    /// <summary>
    /// The text of the refusal. For 500, a fixed text without detail.
    /// </summary>
    /// <example>Access denied</example>
    public required string Message { get; set; }
}

/// <summary>
/// The outcome of issuing the file keys of one file in a call that handles several files.
/// </summary>
public class FileKeysBatchWrittenDto
{
    /// <summary>
    /// The file this item is about.
    /// </summary>
    /// <example>12345</example>
    public required int FileId { get; set; }

    /// <summary>
    /// The recipients whose key was not stored: they cannot read the file, the id is no longer the recovery key of
    /// the portal, or that key is disabled. Empty when the file was refused.
    /// </summary>
    /// <example>["9924256B-447C-4F19-9dbd-8ad8c39e8ff5"]</example>
    public required List<Guid> SkippedUserIds { get; set; }

    /// <summary>
    /// The recipients whose key was kept as it was, because the file already holds one for them and it is written only
    /// once. Only the recovery key of the portal is reported here.
    /// </summary>
    /// <example>["3f6e2b1a-8c4d-4e5f-9a7b-1c2d3e4f5a6b"]</example>
    public required List<Guid> AlreadyWrittenUserIds { get; set; }

    /// <summary>
    /// The recipients whose key was not stored. Either the caller may not replace their stored key, or another write
    /// stored their first key meanwhile. A stored key is kept when it was made for a key pair the recipient still
    /// holds, or when their key pairs cannot be read, and the caller is neither that recipient nor a manager of the
    /// room. Empty when nothing was refused or the file was refused.
    /// </summary>
    /// <example>["5b8e1f2a-3c4d-4e5f-8a9b-0c1d2e3f4a5b"]</example>
    public required List<Guid> RefusedUserIds { get; set; }

    /// <summary>
    /// Set only when the file was refused or storing its keys failed. A refusal comes before anything is stored for the
    /// file; after a failure, some of its keys may be stored.
    /// </summary>
    public FileKeysBatchErrorDto Error { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public static partial class FileKeysBatchWrittenDtoMapper
{
    [MapperIgnoreTarget(nameof(FileKeysBatchWrittenDto.Error))]
    public static partial FileKeysBatchWrittenDto Map(this FileStorageService.FileKeysWriteResult source, int fileId);

    /// <summary>The item of a file that was refused, or whose keys could not be stored.</summary>
    public static FileKeysBatchWrittenDto Map(this (int Status, string Message) refusal, int fileId)
    {
        var item = new FileStorageService.FileKeysWriteResult([], [], [], null).Map(fileId);
        item.Error = new FileKeysBatchErrorDto { StatusCode = refusal.Status, Message = refusal.Message };

        return item;
    }
}

/// <summary>
/// The caller's own file keys of one file in a call that reads several files.
/// </summary>
public class OwnFileKeysBatchDto
{
    /// <summary>
    /// The file this item is about.
    /// </summary>
    /// <example>12345</example>
    public required int FileId { get; set; }

    /// <summary>
    /// The file keys issued to the caller for the file, in the shape of `fileKeys` of
    /// `GET api/2.0/files/{fileId}/access`. Absent when the file was refused.
    /// </summary>
    /// <example type="array">
    /// [
    /// {
    /// "userId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5",
    /// "publicKeyId": "9924256B-447C-4F19-9dbd-8ad8c39e8ff5",
    /// "privateKeyEnc": "SFBLRQMB...",
    /// "tenantId": 1,
    /// "fileId": 12345,
    /// "createOn": "2026-12-11T10:00:00"
    /// }
    /// ]
    /// </example>
    public List<FileKeysDto> FileKeys { get; set; }

    /// <summary>
    /// The address the caller reads the stored, encrypted content of the file at: `viewUrl` of
    /// `GET api/2.0/files/file/{fileId}`. Absent when the file was refused.
    /// </summary>
    /// <example>https://example.onlyoffice.com/filehandler.ashx?action=download&amp;fileid=12345</example>
    public string ViewUrl { get; set; }

    /// <summary>
    /// Set only when the file was refused.
    /// </summary>
    public FileKeysBatchErrorDto Error { get; set; }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
[UseStaticMapper(typeof(FileKeysDtoMapper))]
public static partial class OwnFileKeysBatchDtoMapper
{
    [MapProperty(nameof(FileStorageService.OwnFileKeysOfFile.Keys), nameof(OwnFileKeysBatchDto.FileKeys))]
    [MapPropertyFromSource(nameof(OwnFileKeysBatchDto.Error), Use = nameof(MapRefusal))]
    public static partial OwnFileKeysBatchDto Map(this FileStorageService.OwnFileKeysOfFile source);

    private static FileKeysBatchErrorDto MapRefusal(FileStorageService.OwnFileKeysOfFile source)
    {
        return source.RefusalStatus is { } status ? new FileKeysBatchErrorDto { StatusCode = status, Message = source.Refusal } : null;
    }
}
