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
/// Why a file of a source room is left out of the Knowledge room made from that room.
/// </summary>
public enum KnowledgeBaseSkipReason
{
    /// <summary>No reason: the Knowledge room takes the file.</summary>
    [Description("Taken")]
    None,

    /// <summary>The caller may read the file but may not copy or download files of its room.</summary>
    [Description("No access")]
    NoAccess,

    /// <summary>A Knowledge room does not take files of this format.</summary>
    [Description("Unsupported format")]
    UnsupportedFormat,

    /// <summary>The file is over the size limit of a Knowledge room.</summary>
    [Description("Too large")]
    TooLarge
}

/// <summary>
/// The decisions behind "a Knowledge room made from a room": which rooms can be a source, which of them protect their
/// content, and which files a Knowledge room takes. Functions of their inputs only, so the summary, the start and the
/// job decide the same way.
/// </summary>
public static class KnowledgeBaseSource
{
    /// <summary>
    /// A Custom, Collaboration, Public, Form filling or Virtual Data Room kept under the rooms root on the portal's own
    /// storage and not private. An archived room and a room template have another root, a room of the AI sections
    /// another type.
    /// </summary>
    public static bool IsSourceRoom(FolderType folderType, FolderType rootFolderType, bool providerEntry, bool settingsPrivate)
    {
        return folderType is FolderType.CustomRoom or FolderType.EditingRoom or FolderType.PublicRoom or FolderType.FillingFormsRoom or FolderType.VirtualDataRoom
               && rootFolderType == FolderType.VirtualRooms
               && !providerEntry
               && !settingsPrivate;
    }

    /// <summary>
    /// A room whose content is protected in a way the new Knowledge room does not keep: a Virtual Data Room, a room
    /// with the download restriction, a room with a watermark.
    /// </summary>
    public static bool IsProtected(FolderType folderType, bool denyDownload, bool hasWatermark)
    {
        return folderType == FolderType.VirtualDataRoom || denyDownload || hasWatermark;
    }

    /// <summary>
    /// Whether a Knowledge room takes a file, the one rule for it: <see cref="KnowledgeBaseSkipReason.None"/>, or why it
    /// refuses the file, the format first, then the size. A file of exactly <paramref name="maxContentLength"/> bytes is
    /// taken. The copy into a Knowledge room (<c>PermissionCheckStarter.CheckFilesPermissionsAsync</c>), the right to ask
    /// the AI about a file and the summary of a source room all decide by it, through
    /// <see cref="VectorizationGlobalSettings.GetKnowledgeRefusal"/>.
    /// </summary>
    public static KnowledgeBaseSkipReason GetKnowledgeRefusal(bool supportedFormat, long contentLength, long maxContentLength)
    {
        if (!supportedFormat)
        {
            return KnowledgeBaseSkipReason.UnsupportedFormat;
        }

        return contentLength > maxContentLength ? KnowledgeBaseSkipReason.TooLarge : KnowledgeBaseSkipReason.None;
    }

    /// <summary>
    /// One reason per file, in the order the copy into a Knowledge room checks it: access first, then the upload
    /// filter of the portal, then the rule of the Knowledge room (<paramref name="knowledgeRefusal"/>).
    /// </summary>
    public static KnowledgeBaseSkipReason GetSkipReason(bool mayCopy, bool uploadable, KnowledgeBaseSkipReason knowledgeRefusal)
    {
        if (!mayCopy)
        {
            return KnowledgeBaseSkipReason.NoAccess;
        }

        return uploadable ? knowledgeRefusal : KnowledgeBaseSkipReason.UnsupportedFormat;
    }

    /// <summary>
    /// The items of pages read in the order of their ids: <paramref name="loadPageAfter"/> gets the id of the last item
    /// of the page before (0 for the first) and returns at most <paramref name="pageSize"/> items. A page shorter than
    /// that is the last one. At most <paramref name="maxItems"/> items are returned; when there is one more,
    /// <paramref name="limitReached"/> is called, so a limit of n reads at most <c>n / pageSize + 1</c> pages. The
    /// token is checked before each page and each item.
    /// </summary>
    public static async IAsyncEnumerable<T> ReadPagesAsync<T>(
        Func<int, Task<List<T>>> loadPageAfter,
        Func<T, int> idOf,
        int pageSize,
        int maxItems,
        System.Action limitReached,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var afterId = 0;
        var read = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var page = await loadPageAfter(afterId);

            foreach (var item in page)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (read == maxItems)
                {
                    limitReached();

                    yield break;
                }

                read++;

                yield return item;
            }

            if (page.Count < pageSize)
            {
                yield break;
            }

            afterId = idOf(page[^1]);
        }
    }
}
