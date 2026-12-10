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
/// The decisions of a Knowledge room made from a room: which rooms can be a source, which of them protect their
/// content, and the one reason a file is left out for, in the order access, format, size.
/// </summary>
public class KnowledgeBaseSourceTests
{
    private const long MaxContentLength = 100;

    public static TheoryData<FolderType> SourceRoomTypes =>
    [
        FolderType.CustomRoom, FolderType.EditingRoom, FolderType.PublicRoom, FolderType.FillingFormsRoom, FolderType.VirtualDataRoom
    ];

    public static TheoryData<FolderType> OtherRoomTypes =>
    [
        FolderType.AiRoom, FolderType.InstructionsRoom, FolderType.KnowledgeRoom, FolderType.AiProjectRoom, FolderType.DEFAULT
    ];

    public static TheoryData<FolderType> OtherRoots =>
    [
        FolderType.Archive, FolderType.RoomTemplates, FolderType.AiHub, FolderType.AiAgents, FolderType.USER, FolderType.TRASH
    ];

    [Theory]
    [MemberData(nameof(SourceRoomTypes))]
    public void IsSourceRoom_RoomOfTheRoomsRoot_IsASource(FolderType roomType)
    {
        KnowledgeBaseSource.IsSourceRoom(roomType, FolderType.VirtualRooms, providerEntry: false, settingsPrivate: false).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(OtherRoomTypes))]
    public void IsSourceRoom_AiRoomOrPlainFolder_IsNotASource(FolderType folderType)
    {
        KnowledgeBaseSource.IsSourceRoom(folderType, FolderType.VirtualRooms, providerEntry: false, settingsPrivate: false).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(OtherRoots))]
    public void IsSourceRoom_RoomOutsideTheRoomsRoot_IsNotASource(FolderType root)
    {
        KnowledgeBaseSource.IsSourceRoom(FolderType.CustomRoom, root, providerEntry: false, settingsPrivate: false).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(SourceRoomTypes))]
    public void IsSourceRoom_ThirdPartyStorage_IsNotASource(FolderType roomType)
    {
        KnowledgeBaseSource.IsSourceRoom(roomType, FolderType.VirtualRooms, providerEntry: true, settingsPrivate: false).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(SourceRoomTypes))]
    public void IsSourceRoom_PrivateRoom_IsNotASource(FolderType roomType)
    {
        KnowledgeBaseSource.IsSourceRoom(roomType, FolderType.VirtualRooms, providerEntry: false, settingsPrivate: true).Should().BeFalse();
    }

    [Theory]
    [InlineData(FolderType.CustomRoom, false, false, false)]
    [InlineData(FolderType.CustomRoom, true, false, true)]
    [InlineData(FolderType.CustomRoom, false, true, true)]
    [InlineData(FolderType.PublicRoom, false, false, false)]
    [InlineData(FolderType.EditingRoom, true, true, true)]
    [InlineData(FolderType.FillingFormsRoom, false, false, false)]
    [InlineData(FolderType.VirtualDataRoom, false, false, true)]
    public void IsProtected_VirtualDataRoomDownloadRestrictionOrWatermark(FolderType roomType, bool denyDownload, bool hasWatermark, bool expected)
    {
        KnowledgeBaseSource.IsProtected(roomType, denyDownload, hasWatermark).Should().Be(expected);
    }

    [Fact]
    public void GetSkipReason_FileTheRoomTakes_IsNone()
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: true, supportedFormat: true, MaxContentLength - 1, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.None);
    }

    [Fact]
    public void GetSkipReason_FileOfExactlyTheLimit_IsTaken()
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: true, supportedFormat: true, MaxContentLength, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.None);
    }

    [Fact]
    public void GetSkipReason_FileOneByteOverTheLimit_IsTooLarge()
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: true, supportedFormat: true, MaxContentLength + 1, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.TooLarge);
    }

    [Fact]
    public void GetSkipReason_UnsupportedFormat_IsUnsupportedFormat()
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: true, supportedFormat: false, MaxContentLength, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.UnsupportedFormat);
    }

    [Fact]
    public void GetSkipReason_UnsupportedFormatAndTooLarge_IsCountedOnceAsUnsupportedFormat()
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: true, supportedFormat: false, MaxContentLength + 1, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.UnsupportedFormat);
    }

    [Theory]
    [InlineData(true, MaxContentLength)]
    [InlineData(false, MaxContentLength)]
    [InlineData(true, MaxContentLength + 1)]
    [InlineData(false, MaxContentLength + 1)]
    public void GetSkipReason_NoAccess_WinsOverFormatAndSize(bool supportedFormat, long contentLength)
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: false, supportedFormat, contentLength, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.NoAccess);
    }

    [Fact]
    public void SummaryBuilder_RoomOverTheListLimit_NamesTheFirstFilesAndCountsThemAll()
    {
        var builder = new KnowledgeBaseSummaryBuilder();

        for (var id = 1; id <= KnowledgeBaseSummaryBuilder.MaxListedFiles + 1; id++)
        {
            builder.Add(id, $"{id}.docx", 10, KnowledgeBaseSkipReason.None);
        }

        builder.Add(0, "a.png", 10, KnowledgeBaseSkipReason.UnsupportedFormat);

        var summary = builder.Build(isProtected: false);

        summary.Files.Should().HaveCount(KnowledgeBaseSummaryBuilder.MaxListedFiles);
        summary.Files[^1].Id.Should().Be(KnowledgeBaseSummaryBuilder.MaxListedFiles);
        summary.EligibleCount.Should().Be(KnowledgeBaseSummaryBuilder.MaxListedFiles + 1);
        summary.EligibleSize.Should().Be(10L * (KnowledgeBaseSummaryBuilder.MaxListedFiles + 1));
        summary.Skipped.Should().Be(new KnowledgeBaseSkippedFiles(1, 0, 0));
    }

    [Fact]
    public void SummaryBuilder_ListLimit_IsAThousandFiles()
    {
        KnowledgeBaseSummaryBuilder.MaxListedFiles.Should().Be(1000);
    }

    [Fact]
    public void SummaryBuilder_RoomWithinTheListLimit_NamesEveryFileWithItsReason()
    {
        var builder = new KnowledgeBaseSummaryBuilder();
        builder.Add(1, "a.docx", 10, KnowledgeBaseSkipReason.None);
        builder.Add(2, "b.docx", 20, KnowledgeBaseSkipReason.NoAccess);
        builder.Add(3, "c.pdf", 30, KnowledgeBaseSkipReason.TooLarge);

        var summary = builder.Build(isProtected: true);

        summary.Files.Should().Equal(
            new KnowledgeBaseSourceFileSummary(1, "a.docx", KnowledgeBaseSkipReason.None),
            new KnowledgeBaseSourceFileSummary(2, "b.docx", KnowledgeBaseSkipReason.NoAccess),
            new KnowledgeBaseSourceFileSummary(3, "c.pdf", KnowledgeBaseSkipReason.TooLarge));
        summary.EligibleCount.Should().Be(1);
        summary.EligibleSize.Should().Be(10);
        summary.Skipped.Should().Be(new KnowledgeBaseSkippedFiles(0, 1, 1));
        summary.Protected.Should().BeTrue();
    }
}
