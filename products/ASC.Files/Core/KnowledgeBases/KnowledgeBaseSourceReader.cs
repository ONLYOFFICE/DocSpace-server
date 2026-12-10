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
/// What a Knowledge room made from a room would take and leave out.
/// </summary>
public record KnowledgeBaseSourceSummary(
    int EligibleCount,
    long EligibleSize,
    KnowledgeBaseSkippedFiles Skipped,
    bool Protected,
    IReadOnlyList<KnowledgeBaseSourceFileSummary> Files);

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
/// Reads the files of a source room for the current user: every file at any depth, the system folders of a Form
/// filling room left out, each with the decision of <see cref="KnowledgeBaseSource.GetSkipReason"/>. The summary and
/// the job both read through it, so they cannot decide differently.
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

    public async IAsyncEnumerable<KnowledgeBaseSourceFile> ReadAsync(int roomId)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var fileDao = daoFactory.GetFileDao<int>();

        var folderIds = new Queue<int>();
        folderIds.Enqueue(roomId);

        while (folderIds.TryDequeue(out var folderId))
        {
            var files = fileDao.GetFilesAsync(folderId, null, FilterType.None, false, Guid.Empty, string.Empty, null, false);

            await foreach (var (file, mayCopy) in fileSecurity.CanCopyAndDownloadAsync(files))
            {
                yield return new KnowledgeBaseSourceFile(file, GetSkipReason(file, mayCopy));
            }

            await foreach (var subFolder in folderDao.GetFoldersAsync(folderId))
            {
                if (!DocSpaceHelper.IsFormsFillingSystemFolder(subFolder.FolderType))
                {
                    folderIds.Enqueue(subFolder.Id);
                }
            }
        }
    }

    public async Task<KnowledgeBaseSourceSummary> GetSummaryAsync(Folder<int> room)
    {
        var eligibleCount = 0;
        var eligibleSize = 0L;
        var unsupportedFormat = 0;
        var tooLarge = 0;
        var noAccess = 0;
        var files = new List<KnowledgeBaseSourceFileSummary>();

        await foreach (var (file, reason) in ReadAsync(room.Id))
        {
            files.Add(new KnowledgeBaseSourceFileSummary(file.Id, file.Title, reason));

            switch (reason)
            {
                case KnowledgeBaseSkipReason.None:
                    eligibleCount++;
                    eligibleSize += file.ContentLength;
                    break;
                case KnowledgeBaseSkipReason.UnsupportedFormat:
                    unsupportedFormat++;
                    break;
                case KnowledgeBaseSkipReason.TooLarge:
                    tooLarge++;
                    break;
                case KnowledgeBaseSkipReason.NoAccess:
                    noAccess++;
                    break;
            }
        }

        return new KnowledgeBaseSourceSummary(
            eligibleCount,
            eligibleSize,
            new KnowledgeBaseSkippedFiles(unsupportedFormat, tooLarge, noAccess),
            KnowledgeBaseSource.IsProtected(room.FolderType, room.SettingsDenyDownload, room.SettingsWatermark != null),
            files);
    }

    /// <summary>
    /// The checks <c>PermissionCheckStarter.CheckFilesPermissionsAsync</c> makes for a copy of a live file into a
    /// Knowledge room, in its order: copy and download rights, the upload filter and the formats a Knowledge room
    /// indexes, then its size limit.
    /// </summary>
    public KnowledgeBaseSkipReason GetSkipReason(File<int> file, bool mayCopy)
    {
        var supportedFormat = (!global.EnableUploadFilter || fileUtility.ExtsUploadable.Contains(FileUtility.GetFileExtension(file.Title)))
                              && vectorizationSettings.IsSupportedContentExtraction(file.Title);

        return KnowledgeBaseSource.GetSkipReason(mayCopy, supportedFormat, file.ContentLength, vectorizationSettings.MaxContentLength);
    }
}
