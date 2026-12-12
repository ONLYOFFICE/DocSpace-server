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
/// content, the one rule of a Knowledge room for a file (format, then size), and the one reason a file is left out for,
/// in the order access, upload filter, the rule of the Knowledge room.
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
    public void GetKnowledgeRefusal_FileTheRoomTakes_IsNone()
    {
        KnowledgeBaseSource.GetKnowledgeRefusal(supportedFormat: true, MaxContentLength - 1, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.None);
    }

    [Fact]
    public void GetKnowledgeRefusal_FileOfExactlyTheLimit_IsTaken()
    {
        KnowledgeBaseSource.GetKnowledgeRefusal(supportedFormat: true, MaxContentLength, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.None);
    }

    [Fact]
    public void GetKnowledgeRefusal_FileOneByteOverTheLimit_IsTooLarge()
    {
        KnowledgeBaseSource.GetKnowledgeRefusal(supportedFormat: true, MaxContentLength + 1, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.TooLarge);
    }

    [Fact]
    public void GetKnowledgeRefusal_UnsupportedFormat_IsUnsupportedFormat()
    {
        KnowledgeBaseSource.GetKnowledgeRefusal(supportedFormat: false, MaxContentLength, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.UnsupportedFormat);
    }

    [Fact]
    public void GetKnowledgeRefusal_UnsupportedFormatAndTooLarge_IsCountedOnceAsUnsupportedFormat()
    {
        KnowledgeBaseSource.GetKnowledgeRefusal(supportedFormat: false, MaxContentLength + 1, MaxContentLength).Should().Be(KnowledgeBaseSkipReason.UnsupportedFormat);
    }

    [Theory]
    [InlineData(KnowledgeBaseSkipReason.None)]
    [InlineData(KnowledgeBaseSkipReason.UnsupportedFormat)]
    [InlineData(KnowledgeBaseSkipReason.TooLarge)]
    public void GetSkipReason_NoAccess_WinsOverTheUploadFilterAndTheKnowledgeRoom(KnowledgeBaseSkipReason knowledgeRefusal)
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: false, uploadable: false, knowledgeRefusal).Should().Be(KnowledgeBaseSkipReason.NoAccess);
        KnowledgeBaseSource.GetSkipReason(mayCopy: false, uploadable: true, knowledgeRefusal).Should().Be(KnowledgeBaseSkipReason.NoAccess);
    }

    [Theory]
    [InlineData(KnowledgeBaseSkipReason.None)]
    [InlineData(KnowledgeBaseSkipReason.TooLarge)]
    public void GetSkipReason_FileTheUploadFilterRefuses_IsUnsupportedFormat(KnowledgeBaseSkipReason knowledgeRefusal)
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: true, uploadable: false, knowledgeRefusal).Should().Be(KnowledgeBaseSkipReason.UnsupportedFormat);
    }

    [Theory]
    [InlineData(KnowledgeBaseSkipReason.None)]
    [InlineData(KnowledgeBaseSkipReason.UnsupportedFormat)]
    [InlineData(KnowledgeBaseSkipReason.TooLarge)]
    public void GetSkipReason_CopyableUploadableFile_HasTheReasonOfTheKnowledgeRoom(KnowledgeBaseSkipReason knowledgeRefusal)
    {
        KnowledgeBaseSource.GetSkipReason(mayCopy: true, uploadable: true, knowledgeRefusal).Should().Be(knowledgeRefusal);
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

        var summary = builder.Build(isProtected: false, complete: true);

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

        var summary = builder.Build(isProtected: true, complete: false);

        summary.Files.Should().Equal(
            new KnowledgeBaseSourceFileSummary(1, "a.docx", KnowledgeBaseSkipReason.None),
            new KnowledgeBaseSourceFileSummary(2, "b.docx", KnowledgeBaseSkipReason.NoAccess),
            new KnowledgeBaseSourceFileSummary(3, "c.pdf", KnowledgeBaseSkipReason.TooLarge));
        summary.EligibleCount.Should().Be(1);
        summary.EligibleSize.Should().Be(10);
        summary.Skipped.Should().Be(new KnowledgeBaseSkippedFiles(0, 1, 1));
        summary.Protected.Should().BeTrue();
        summary.Complete.Should().BeFalse();
    }

    [Fact]
    public void SummaryBounds_HaveTheirDocumentedValues()
    {
        KnowledgeBaseSourceReader.PageSize.Should().Be(500);
        KnowledgeBaseSourceReader.MaxSummaryFiles.Should().Be(2000);
        KnowledgeBaseSourceReader.SummaryDeadline.Should().Be(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task ReadPages_AsManyFilesAsTheLimit_ReadsThemAllAndDoesNotReachIt()
    {
        var pages = new PageSource(2000);
        var limitReached = false;

        var read = await ReadAllAsync(pages, 500, 2000, () => limitReached = true);

        read.Should().Equal(Enumerable.Range(1, 2000));
        limitReached.Should().BeFalse();
        pages.AfterIds.Should().Equal(0, 500, 1000, 1500, 2000);
    }

    [Fact]
    public async Task ReadPages_OneFileOverTheLimit_StopsAtTheLimitAndReachesIt()
    {
        var pages = new PageSource(2001);
        var limitReached = false;

        var read = await ReadAllAsync(pages, 500, 2000, () => limitReached = true);

        read.Should().Equal(Enumerable.Range(1, 2000));
        limitReached.Should().BeTrue();
        pages.AfterIds.Should().HaveCount(2000 / 500 + 1, "a limit of n reads at most n / pageSize + 1 pages");
    }

    [Fact]
    public async Task ReadPages_RoomFarOverTheLimit_ReadsNoPageAfterTheLimit()
    {
        var pages = new PageSource(50_000);
        var limitReached = false;

        var read = await ReadAllAsync(pages, 500, 1999, () => limitReached = true);

        read.Should().HaveCount(1999);
        limitReached.Should().BeTrue();
        pages.AfterIds.Should().Equal(0, 500, 1000, 1500);
    }

    [Fact]
    public async Task ReadPages_PageOneShortOfFull_IsTheLast()
    {
        var pages = new PageSource(999);

        var read = await ReadAllAsync(pages, 500, int.MaxValue, () => { });

        read.Should().HaveCount(999);
        pages.AfterIds.Should().Equal(0, 500);
    }

    [Fact]
    public async Task ReadPages_CancelledToken_ReadsNoPage()
    {
        var pages = new PageSource(10);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var act = async () => await KnowledgeBaseSource.ReadPagesAsync(pages.LoadAsync, i => i, 500, int.MaxValue, () => { }, cancelled.Token).ToListAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<OperationCanceledException>();
        pages.AfterIds.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadPages_TokenCancelledWhileAPageIsRead_StopsBeforeTheNextFile()
    {
        var pages = new PageSource(10);
        using var cancellation = new CancellationTokenSource();
        var read = new List<int>();

        var act = async () =>
        {
            await foreach (var id in KnowledgeBaseSource.ReadPagesAsync(pages.LoadAsync, i => i, 500, int.MaxValue, () => { }, cancellation.Token))
            {
                read.Add(id);
                await cancellation.CancelAsync();
            }
        };

        await act.Should().ThrowAsync<OperationCanceledException>();
        read.Should().Equal(1);
    }

    private static Task<List<int>> ReadAllAsync(PageSource pages, int pageSize, int maxItems, System.Action limitReached)
    {
        return KnowledgeBaseSource.ReadPagesAsync(pages.LoadAsync, i => i, pageSize, maxItems, limitReached, TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken).AsTask();
    }

    /// <summary>Files with the ids 1 to <paramref name="count"/>, served in pages as the file DAO serves them.</summary>
    private sealed class PageSource(int count)
    {
        public List<int> AfterIds { get; } = [];

        public Task<List<int>> LoadAsync(int afterId)
        {
            AfterIds.Add(afterId);

            return Task.FromResult(Enumerable.Range(afterId + 1, Math.Max(0, Math.Min(500, count - afterId))).ToList());
        }
    }
}
