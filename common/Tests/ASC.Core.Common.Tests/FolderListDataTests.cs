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
/// <see cref="ASC.Files.Core.ApiModels.ResponseDto.FolderDtoHelper.NeedsCurrentUserRecords(FileEntry, Guid)"/>: which entries of a list make the helper read
/// the access records of the calling account once for the whole list, as <c>inRoom</c> of a room is decided by them.
/// </summary>
public class FolderListDataTests
{
    private static readonly Guid _caller = Guid.NewGuid();

    [Fact]
    public void RoomOfAnotherAccount_NeedsTheRecords()
    {
        ASC.Files.Core.ApiModels.ResponseDto.FolderDtoHelper.NeedsCurrentUserRecords(Room(Guid.NewGuid()), _caller).Should().BeTrue();
        ASC.Files.Core.ApiModels.ResponseDto.FolderDtoHelper.NeedsCurrentUserRecords(new Folder<string>(null) { FolderType = FolderType.CustomRoom, CreateBy = Guid.NewGuid() }, _caller).Should().BeTrue();
    }

    [Fact]
    public void RoomTheCallerCreated_RoomReachedThroughAGroup_PlainFolderAndFile_NeedNone()
    {
        var throughGroup = Room(Guid.NewGuid());
        throughGroup.ShareRecord = new ASC.Files.Core.Security.FileShareRecord<int> { SubjectType = SubjectType.Group };

        ASC.Files.Core.ApiModels.ResponseDto.FolderDtoHelper.NeedsCurrentUserRecords(Room(_caller), _caller).Should().BeFalse();
        ASC.Files.Core.ApiModels.ResponseDto.FolderDtoHelper.NeedsCurrentUserRecords(throughGroup, _caller).Should().BeFalse();
        ASC.Files.Core.ApiModels.ResponseDto.FolderDtoHelper.NeedsCurrentUserRecords(new Folder<int>(null) { FolderType = FolderType.DEFAULT, CreateBy = Guid.NewGuid() }, _caller).Should().BeFalse();
        ASC.Files.Core.ApiModels.ResponseDto.FolderDtoHelper.NeedsCurrentUserRecords(new File<int>(null) { CreateBy = Guid.NewGuid() }, _caller).Should().BeFalse();
    }

    private static Folder<int> Room(Guid createBy)
    {
        return new Folder<int>(null) { FolderType = FolderType.KnowledgeRoom, RootFolderType = FolderType.AiHub, CreateBy = createBy };
    }
}
