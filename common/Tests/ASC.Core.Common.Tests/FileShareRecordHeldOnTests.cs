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
/// Whether a right is given on an entry itself (<c>FileShareRecord.IsHeldOn</c>): the decision behind sharedBy and
/// external of an entry and behind the right that answers for the neighbours of an entry. A file and a folder with
/// the same id are different entries.
/// </summary>
public class FileShareRecordHeldOnTests
{
    private const int SameId = 7;

    [Fact]
    public void RecordOnFolder_IsHeldOnThatFolder_NotOnTheFileWithItsId()
    {
        var record = Record(FileEntryType.Folder, SameId);

        record.IsHeldOn(new Folder<int>(null) { Id = SameId }).Should().BeTrue();
        record.IsHeldOn(new File<int>(null) { Id = SameId }).Should().BeFalse();
    }

    [Fact]
    public void RecordOnFile_IsHeldOnThatFile_NotOnTheFolderWithItsId()
    {
        var record = Record(FileEntryType.File, SameId);

        record.IsHeldOn(new File<int>(null) { Id = SameId }).Should().BeTrue();
        record.IsHeldOn(new Folder<int>(null) { Id = SameId }).Should().BeFalse();
    }

    [Fact]
    public void RecordOnAnotherEntryOfTheSameType_IsNotHeldOnTheEntry()
    {
        Record(FileEntryType.Folder, SameId).IsHeldOn(new Folder<int>(null) { Id = SameId + 1 }).Should().BeFalse();
        Record(FileEntryType.File, SameId).IsHeldOn(new File<int>(null) { Id = SameId + 1 }).Should().BeFalse();
    }

    [Fact]
    public void NoEntry_IsNotHeldOn()
    {
        Record(FileEntryType.Folder, SameId).IsHeldOn(null).Should().BeFalse();
    }

    /// <summary>
    /// The records of an account are kept with the id as text, for files and folders together: a room is looked up
    /// among them by the type and the id.
    /// </summary>
    [Fact]
    public void RecordWithTheIdAsText_IsHeldOnTheEntryOfItsTypeAndId()
    {
        var onFile = new ASC.Files.Core.Security.FileShareRecord<string> { EntryType = FileEntryType.File, EntryId = "7" };
        var onFolder = new ASC.Files.Core.Security.FileShareRecord<string> { EntryType = FileEntryType.Folder, EntryId = "7" };

        onFile.IsHeldOn(FileEntryType.Folder, "7").Should().BeFalse();
        onFolder.IsHeldOn(FileEntryType.Folder, "7").Should().BeTrue();
        onFolder.IsHeldOn(FileEntryType.Folder, "8").Should().BeFalse();
    }

    /// <summary>
    /// The right found for the first entry of a folder answers for its neighbours as a copy
    /// (<c>FileSecurity.FindRecordOfNeighbourAsync</c>): the copy names the same entry, with its type.
    /// </summary>
    [Fact]
    public void Clone_KeepsTheEntryTheRightIsHeldOn()
    {
        var record = Record(FileEntryType.Folder, SameId);
        record.Owner = Guid.NewGuid();

        var copy = System.Extensions.TypeExtensions.Clone(record);

        copy.Should().NotBeSameAs(record);
        copy.EntryType.Should().Be(FileEntryType.Folder);
        copy.EntryId.Should().Be(SameId);
        copy.Owner.Should().Be(record.Owner);
        copy.IsHeldOn(new Folder<int>(null) { Id = SameId }).Should().BeTrue();
        copy.IsHeldOn(new File<int>(null) { Id = SameId }).Should().BeFalse();
    }

    private static ASC.Files.Core.Security.FileShareRecord<int> Record(FileEntryType entryType, int entryId)
    {
        return new ASC.Files.Core.Security.FileShareRecord<int> { EntryType = entryType, EntryId = entryId };
    }
}
