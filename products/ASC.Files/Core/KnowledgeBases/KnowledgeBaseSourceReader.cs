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

namespace ASC.Files.Core.KnowledgeBases;

/// <summary>
/// A file of a source room with the reason it is left out of the Knowledge room, if any.
/// </summary>
public record KnowledgeBaseSourceFile(File<int> File, KnowledgeBaseSkipReason Reason);

/// <summary>
/// What a Knowledge room made from a room would take and leave out. <paramref name="Complete"/> is false when the
/// counts stopped before the last file of the room (<see cref="KnowledgeBaseSourceReader.MaxSummaryFiles"/>,
/// <see cref="KnowledgeBaseSourceReader.SummaryDeadline"/>).
/// </summary>
public record KnowledgeBaseSourceSummary(
    int EligibleCount,
    long EligibleSize,
    KnowledgeBaseSkippedFiles Skipped,
    bool Protected,
    IReadOnlyList<KnowledgeBaseSourceFileSummary> Files,
    bool Complete);

/// <summary>
/// One file of a source room as the summary lists it: taken when <paramref name="Reason"/> is
/// <see cref="KnowledgeBaseSkipReason.None"/>, left out for that reason otherwise.
/// </summary>
public record KnowledgeBaseSourceFileSummary(int Id, string Title, KnowledgeBaseSkipReason Reason);

/// <summary>
/// The files a Knowledge room made from a room would leave out, counted by the reason, one reason per file.
/// </summary>
public record KnowledgeBaseSkippedFiles(int UnsupportedFormat, int TooLarge, int NoAccess);

/// <summary>
/// Counts the files of a summary by their decision and names the first <see cref="MaxListedFiles"/> of them, so that
/// the answer for a room of any size stays bounded while the counts still cover every file.
/// </summary>
public class KnowledgeBaseSummaryBuilder
{
    /// <summary>The most files a summary names; the counts are not limited.</summary>
    public const int MaxListedFiles = 1000;

    private readonly List<KnowledgeBaseSourceFileSummary> _files = [];
    private int _eligibleCount;
    private long _eligibleSize;
    private int _unsupportedFormat;
    private int _tooLarge;
    private int _noAccess;

    public void Add(int id, string title, long contentLength, KnowledgeBaseSkipReason reason)
    {
        if (_files.Count < MaxListedFiles)
        {
            _files.Add(new KnowledgeBaseSourceFileSummary(id, title, reason));
        }

        switch (reason)
        {
            case KnowledgeBaseSkipReason.None:
                _eligibleCount++;
                _eligibleSize += contentLength;
                break;
            case KnowledgeBaseSkipReason.UnsupportedFormat:
                _unsupportedFormat++;
                break;
            case KnowledgeBaseSkipReason.TooLarge:
                _tooLarge++;
                break;
            case KnowledgeBaseSkipReason.NoAccess:
                _noAccess++;
                break;
        }
    }

    public KnowledgeBaseSourceSummary Build(bool isProtected, bool complete)
    {
        return new KnowledgeBaseSourceSummary(
            _eligibleCount,
            _eligibleSize,
            new KnowledgeBaseSkippedFiles(_unsupportedFormat, _tooLarge, _noAccess),
            isProtected,
            _files,
            complete);
    }
}

/// <summary>
/// Reads the files of a source room for the current user: every file at any depth that the user may read, the files
/// under a form-filling system folder (<see cref="DocSpaceHelper.FormsFillingSystemFolders"/>, in a Form filling room
/// or a Virtual Data Room) left out, each with the decision of <see cref="KnowledgeBaseSource.GetSkipReason"/>, in the
/// order of their ids. The summary and the job both read through it, so they cannot decide differently.
/// </summary>
[Scope]
public class KnowledgeBaseSourceReader(
    IDaoFactory daoFactory,
    FileSecurity fileSecurity,
    FileUtility fileUtility,
    Global global,
    VectorizationGlobalSettings vectorizationSettings)
{
    /// <summary>
    /// The most files one query reads. Each page is read whole before the access checks of its files, so no
    /// database reader stays open while they run.
    /// </summary>
    public const int PageSize = 500;

    /// <summary>
    /// The most files of the room the summary looks at, readable or not; the summary of a larger room is not
    /// <see cref="KnowledgeBaseSourceSummary.Complete"/>. It reads at most <c>MaxSummaryFiles / PageSize + 1</c> pages.
    /// </summary>
    public const int MaxSummaryFiles = 2000;

    /// <summary>How long the summary counts before it answers with what it has counted, as not complete.</summary>
    public static readonly TimeSpan SummaryDeadline = TimeSpan.FromSeconds(20);

    /// <summary>
    /// The room with this id, when the current user may make a Knowledge room from it.
    /// </summary>
    /// <exception cref="ItemNotFoundException">No room has this id.</exception>
    /// <exception cref="SecurityException">The room is not a source for the current user.</exception>
    public async Task<Folder<int>> GetSourceRoomAsync(int roomId)
    {
        var room = await daoFactory.GetFolderDao<int>().GetFolderAsync(roomId);

        if (room is not { IsRoom: true })
        {
            throw new ItemNotFoundException(FilesCommonResource.ErrorMessage_FolderNotFound);
        }

        if (!await fileSecurity.CanCreateKnowledgeBaseAsync(room))
        {
            throw new SecurityException(FilesCommonResource.ErrorMessage_SecurityException);
        }

        return room;
    }

    /// <summary>
    /// The files of the room the current user may read, at any depth, in the order of their ids. A file the user may
    /// not read is not returned at all, so neither the summary nor the job names or counts it. The token is checked
    /// before each page and each file.
    /// </summary>
    public async IAsyncEnumerable<KnowledgeBaseSourceFile> ReadAsync(Folder<int> room, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var file in DecideAsync(room, ReadFilesAsync(room.Id, int.MaxValue, new SummaryLimit(), cancellationToken)))
        {
            yield return file;
        }
    }

    /// <summary>
    /// What a Knowledge room made from the room would take and leave out, for the files of the room the current user
    /// may read. The counts stop after <see cref="MaxSummaryFiles"/> files or at <see cref="SummaryDeadline"/>, and
    /// the summary then says it is not complete; <see cref="KnowledgeBaseSourceSummary.Files"/> names at most
    /// <see cref="KnowledgeBaseSummaryBuilder.MaxListedFiles"/> of the counted files, those with the lowest ids.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<KnowledgeBaseSourceSummary> GetSummaryAsync(Folder<int> room, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(SummaryDeadline);

        var builder = new KnowledgeBaseSummaryBuilder();
        var limit = new SummaryLimit();

        try
        {
            await foreach (var (file, reason) in DecideAsync(room, ReadFilesAsync(room.Id, MaxSummaryFiles, limit, deadline.Token)))
            {
                builder.Add(file.Id, file.Title, file.ContentLength, reason);
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // the deadline, not the caller: the summary answers with what it counted
            limit.Reached = true;
        }

        return builder.Build(KnowledgeBaseSource.IsProtected(room.FolderType, room.SettingsDenyDownload, room.SettingsWatermark != null), !limit.Reached);
    }

    private sealed class SummaryLimit
    {
        public bool Reached { get; set; }
    }

    /// <summary>
    /// The readable files, each with its reason. Whether the user may copy and download a file out of the room is
    /// decided by the user's role in the room and the room's settings, so it is checked once, on the room; the copy
    /// still checks it on each file when it runs. The token reaches the access checks through the files: their reading
    /// checks it before each file.
    /// </summary>
    private async IAsyncEnumerable<KnowledgeBaseSourceFile> DecideAsync(Folder<int> room, IAsyncEnumerable<File<int>> files)
    {
        var mayCopy = await fileSecurity.CanCopyAsync(room) && await fileSecurity.CanDownloadAsync(room);

        await foreach (var entry in fileSecurity.FilterReadAsync(files.Select(f => (FileEntry<int>)f)))
        {
            var file = (File<int>)entry;

            yield return new KnowledgeBaseSourceFile(file, GetSkipReason(file, mayCopy));
        }
    }

    private IAsyncEnumerable<File<int>> ReadFilesAsync(int roomId, int maxFiles, SummaryLimit limit, CancellationToken cancellationToken)
    {
        var fileDao = daoFactory.GetFileDao<int>();

        return KnowledgeBaseSource.ReadPagesAsync(
            afterId => fileDao.GetTreeFilesPageAsync(roomId, afterId, PageSize, DocSpaceHelper.FormsFillingSystemFolders),
            f => f.Id,
            PageSize,
            maxFiles,
            () => limit.Reached = true,
            cancellationToken);
    }

    /// <summary>
    /// The checks <c>PermissionCheckStarter.CheckFilesPermissionsAsync</c> makes for a copy of a live file into a
    /// Knowledge room, in its order: copy and download rights, the upload filter, then the rule of the Knowledge room
    /// (<see cref="VectorizationGlobalSettings.GetKnowledgeRefusal"/>).
    /// </summary>
    public KnowledgeBaseSkipReason GetSkipReason(File<int> file, bool mayCopy)
    {
        var uploadable = !global.EnableUploadFilter || fileUtility.ExtsUploadable.Contains(FileUtility.GetFileExtension(file.Title));

        return KnowledgeBaseSource.GetSkipReason(mayCopy, uploadable, vectorizationSettings.GetKnowledgeRefusal(file.Title, file.ContentLength));
    }
}
