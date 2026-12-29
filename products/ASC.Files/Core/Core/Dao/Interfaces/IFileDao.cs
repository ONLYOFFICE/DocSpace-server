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

namespace ASC.Files.Core;

public interface IFileDao<T>
{
    /// <summary>
    ///     Clear the application cache for the specific file
    /// </summary>
    Task InvalidateCacheAsync(T fileId);
    /// <summary>
    ///     Receive file
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <returns></returns>
    Task<File<T>> GetFileAsync(T fileId);

    /// <summary>
    ///     Receive file
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <param name="fileVersion">file version</param>
    /// <returns></returns>
    Task<File<T>> GetFileAsync(T fileId, int fileVersion);

    /// <summary>
    ///     Receive file
    /// </summary>
    /// <param name="parentId">folder id</param>
    /// <param name="title">file name</param>
    /// <returns>
    ///   file
    /// </returns>
    Task<File<T>> GetFileAsync(T parentId, string title);
    /// <summary>
    ///     Receive last file without forcesave
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <param name="fileVersion"></param>
    /// <returns></returns>
    Task<File<T>> GetFileStableAsync(T fileId, int fileVersion = -1);
    /// <summary>
    ///  Returns all versions of the file
    /// </summary>
    /// <param name="fileId"></param>
    /// <returns></returns>
    IAsyncEnumerable<File<T>> GetFileHistoryAsync(T fileId);

    /// <summary>
    ///     Gets the file (s) by ID (s)
    /// </summary>
    /// <param name="fileIds">id file</param>
    /// <returns></returns>
    IAsyncEnumerable<File<T>> GetFilesAsync(IEnumerable<T> fileIds);

    /// <summary>
    ///     Gets the file (s) by ID (s) for share
    /// </summary>
    /// <param name="fileIds">id file</param>
    /// <param name="excludeParentsIds"></param>
    /// <param name="filterType"></param>
    /// <param name="subjectGroup"></param>
    /// <param name="subjectID"></param>
    /// <param name="searchText"></param>
    /// <param name="extension"></param>
    /// <param name="searchInContent"></param>
    /// <param name="metadataFilter">the structured metadata filter; the third-party files never carry metadata and are left out when it is set</param>
    /// <returns></returns>
    IAsyncEnumerable<File<T>> GetFilesFilteredAsync(IEnumerable<T> fileIds, IEnumerable<T> excludeParentsIds, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText, string[] extension, bool searchInContent,
        MetadataFilter metadataFilter = null);

    /// <summary>
    ///
    /// </summary>
    /// <param name="parentId"></param>
    /// <returns></returns>
    IAsyncEnumerable<T> GetFilesAsync(T parentId);

    /// <summary>
    /// One page of the files at any depth under the folder, the current version of each, ordered by id: at most
    /// <paramref name="count"/> files with an id above <paramref name="afterId"/>. Left out are the files under a folder
    /// of <paramref name="excludedFolderTypes"/> and those the current user is restricted from, on the file or on a
    /// folder above it. The page is read whole before it is returned, so no reader stays open while the caller works
    /// on it. Only the portal's own storage has it.
    /// </summary>
    Task<List<File<T>>> GetTreeFilesPageAsync(T folderId, T afterId, int count, IReadOnlyCollection<FolderType> excludedFolderTypes);

    /// <summary>
    ///     Get files in folder
    /// </summary>
    /// <param name="parentId">folder id</param>
    /// <param name="orderBy"></param>
    /// <param name="filterType">filterType type</param>
    /// <param name="subjectGroup"></param>
    /// <param name="subjectID"></param>
    /// <param name="searchText"> </param>
    /// <param name="extension"></param>
    /// <param name="searchInContent"></param>
    /// <param name="withSubfolders"> </param>
    /// <param name="excludeSubject"> </param>
    /// <param name="offset"></param>
    /// <param name="count"></param>
    /// <param name="roomId"></param>
    /// <param name="withShared"></param>
    /// <param name="containingMyFiles"></param>
    /// <param name="parentType"></param>
    /// <param name="formsItemDto"></param>
    /// <param name="applyFormStepFilter"></param>
    /// <param name="applyFfrStartedFormsFilter"></param>
    /// <param name="folderType"></param>
    /// <param name="metadataFilter">the structured metadata filter</param>
    /// <returns>list of files</returns>
    /// <remarks>
    ///    Return only the latest versions of files of a folder
    /// </remarks>
    IAsyncEnumerable<File<T>> GetFilesAsync(T parentId, OrderBy orderBy, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText, string[] extension,
        bool searchInContent, bool withSubfolders = false, bool excludeSubject = false, int offset = 0, int count = -1, T roomId = default, bool withShared = false, bool containingMyFiles = false, FolderType parentType = FolderType.DEFAULT, FormsItemDto formsItemDto = null, bool applyFormStepFilter = false, bool applyFfrStartedFormsFilter = false, List<FolderType> folderType = null, MetadataFilter metadataFilter = null);

    /// <summary>
    /// Get stream of file
    /// </summary>
    /// <param name="file"></param>
    /// <returns>Stream</returns>
    Task<Stream> GetFileStreamAsync(File<T> file);

    /// <summary>
    /// Get stream of file
    /// </summary>
    /// <param name="file"></param>
    /// <param name="offset"></param>
    /// <returns>Stream</returns>
    Task<Stream> GetFileStreamAsync(File<T> file, long offset);

    Task<Stream> GetFileStreamAsync(File<T> file, long offset, long length);

    Task<long> GetFileSizeAsync(File<T> file);

    /// <summary>
    /// Get presigned uri
    /// </summary>
    /// <param name="file"></param>
    /// <param name="expires"></param>
    /// <param name="shareKey"></param>
    /// <returns>Stream uri</returns>
    Task<string> GetPreSignedUriAsync(File<T> file, TimeSpan expires, string shareKey = null);

    /// <summary>
    ///  Check is supported PreSignedUri
    /// </summary>
    /// <param name="file"></param>
    /// <returns>Stream uri</returns>
    Task<bool> IsSupportedPreSignedUriAsync(File<T> file);

    /// <summary>
    ///  Saves / updates the version of the file
    ///  and save stream of file
    /// </summary>
    /// <param name="file"></param>
    /// <param name="fileStream"> </param>
    /// <param name="allowQuotaGrace">Allow a single overshoot of the portal (tariff) storage quota within a grace (editor saves only)</param>
    /// <returns></returns>
    /// <remarks>
    /// Updates the file if:
    /// - The file comes with the given id
    /// - The file with that name in the folder / container exists
    ///
    /// Save in all other cases
    /// </remarks>
    Task<File<T>> SaveFileAsync(File<T> file, Stream fileStream, bool allowQuotaGrace = false);

    /// <summary>
    /// Saves the file into the folder the caller has just read. The database DAO takes that folder instead of reading it
    /// again; the others save as <see cref="SaveFileAsync(File{T}, Stream, bool)"/> does and read it themselves.
    /// </summary>
    /// <param name="file"></param>
    /// <param name="fileStream"> </param>
    /// <param name="parentFolder">The folder of the file as it is stored now; a folder with another id is not used</param>
    /// <returns></returns>
    Task<File<T>> SaveFileAsync(File<T> file, Stream fileStream, Folder<T> parentFolder)
    {
        return SaveFileAsync(file, fileStream);
    }

    Task<File<T>> SaveThreadFileAsync(File<T> file, Stream fileStream, Guid threadId);

    /// <summary>
    ///  Saves / updates the version of the file
    ///  and save stream of file, for use in form-filling flows where the
    ///  destination folder existence check can be skipped
    /// </summary>
    /// <param name="file"></param>
    /// <param name="fileStream"> </param>
    /// <param name="checkFolder"> </param>
    /// <returns></returns>
    /// <remarks>
    /// Updates the file if:
    /// - The file comes with the given id
    /// - The file with that name in the folder / container exists
    ///
    /// Save in all other cases
    /// </remarks>
    Task<File<T>> SaveFormFileAsync(File<T> file, Stream fileStream, bool checkFolder);

    /// <summary>
    ///
    /// </summary>
    /// <param name="file"></param>
    /// <param name="fileStream"></param>
    /// <param name="allowQuotaGrace">Allow a single overshoot of the portal (tariff) storage quota within a grace (editor saves only)</param>
    /// <returns></returns>
    Task<File<T>> ReplaceFileVersionAsync(File<T> file, Stream fileStream, bool allowQuotaGrace = false);
    /// <summary>
    ///   Deletes a file including all previous versions
    /// </summary>
    /// <param name="fileId">file id</param>
    Task DeleteFileAsync(T fileId);
    Task DeleteFileVersionAsync(File<T> file, int version);

    /// <summary>
    ///   Deletes a file including all previous versions
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <param name="ownerId">file owner id</param>
    Task DeleteFileAsync(T fileId, Guid ownerId);

    /// <summary>
    ///   Deletes a batch of files including all previous versions and returns the ids
    ///   that were actually deleted (ids already removed by a concurrent flow are excluded)
    /// </summary>
    /// <param name="owners">file id to quota owner id pairs</param>
    async Task<IEnumerable<T>> DeleteFilesAsync(IEnumerable<KeyValuePair<T, Guid>> owners)
    {
        var deleted = new List<T>();

        foreach (var (fileId, ownerId) in owners)
        {
            await DeleteFileAsync(fileId, ownerId);
            deleted.Add(fileId);
        }

        return deleted;
    }

    IAsyncEnumerable<(T FileId, T ProjectId, long Size)> GetChatDraftFilesAsync(IReadOnlyCollection<Guid> attachmentIds, Guid? createdBy);

    /// <summary>
    ///     Checks whether or not file
    /// </summary>
    /// <param name="title">file name</param>
    /// <param name="folderId">folder id</param>
    /// <returns>Returns true if the file exists, otherwise false</returns>
    Task<bool> IsExistAsync(string title, T folderId);

    /// <summary>
    ///     Checks whether or not file
    /// </summary>
    /// <param name="title">file name</param>
    /// <param name="category">file category</param>
    /// <param name="folderId">folder id</param>
    /// <returns>Returns true if the file exists, otherwise false</returns>
    Task<bool> IsExistAsync(string title, int category, T folderId);


    /// <summary>
    /// Retrieves an available title for a file or folder by checking for duplicates and generating a unique name if necessary
    /// </summary>
    /// <param name="requestTitle">The requested title to check for availability</param>
    /// <param name="parentFolderId">The identifier of the parent folder where the file or folder will be located</param>
    /// <return>A unique title that is available in the specified parent folder</return>
    Task<string> GetAvailableTitleAsync(string requestTitle, T parentFolderId);

    /// <summary>
    ///   Moves a file or set of files in a folder
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <param name="toFolderId">The ID of the destination folder</param>
    /// <param name="deleteLinks">Flag for removing links when moving</param>
    Task<T> MoveFileAsync(T fileId, T toFolderId, bool deleteLinks = false);
    /// <summary>
    /// Moves the file. A non-null <paramref name="newTitle"/> is the title it arrives under, set by the move
    /// itself; third-party storages pick a free title on their own and ignore it.
    /// </summary>
    Task<TTo> MoveFileAsync<TTo>(T fileId, TTo toFolderId, bool deleteLinks, string newTitle);
    Task<string> MoveFileAsync(T fileId, string toFolderId, bool deleteLinks = false);
    Task<int> MoveFileAsync(T fileId, int toFolderId, bool deleteLinks = false);
    Task<T> MoveThreadFileAsync(T fileId, T toFolderId, Guid threadId, string title);

    /// <summary>
    ///   Moves a batch of files into the given folder and returns the ids that were
    ///   actually moved. Covers only the plain case: no link deletion, no conflict
    ///   resolution, no quota owner change. Files whose parent no longer matches
    ///   the given snapshot are left untouched.
    /// </summary>
    async Task<IEnumerable<T>> MoveFilesAsync(IEnumerable<T> fileIds, T toFolderId, IEnumerable<T> fromParentIds = null)
    {
        var moved = new List<T>();

        foreach (var fileId in fileIds)
        {
            await MoveFileAsync(fileId, toFolderId);
            moved.Add(fileId);
        }

        return moved;
    }

    /// <summary>
    ///   Moves a batch of files into the caller's trash and returns the ids that were actually moved: all of the
    ///   caller's own My documents, or, with <paramref name="fromRooms"/>, all of rooms. Removes their links and
    ///   properties, and the access rights of the files of My documents, and remembers the folder each came from.
    ///   Files whose parent no longer matches the given snapshot, and files inside a form filling room, are left
    ///   untouched. So is the whole batch when somebody moves one of its files meanwhile. The caller leaves out what
    ///   needs more work than that: a form, a file of an AI room, a file of My documents somebody opened by a link.
    ///   A failure does not say that nothing was moved: the answer of the commit can be lost, so the caller reads the
    ///   files again before it sends one a second time.
    /// </summary>
    Task<IEnumerable<T>> MoveFilesToTrashAsync(IEnumerable<T> fileIds, T trashId, IEnumerable<T> fromParentIds, bool fromRooms)
    {
        throw new NotSupportedException();
    }

    /// <summary>
    ///   Tells the search index that files are in the trash now. <see cref="MoveFilesToTrashAsync"/> does it for the
    ///   files it answers for; this is for files a caller found in the trash without such an answer (a move that
    ///   failed after it took effect). A storage that keeps no index entry of a file does nothing.
    /// </summary>
    Task PublishMovedToTrashAsync(IEnumerable<T> fileIds)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    ///   Returns the titles from the given set that already exist in the folder
    /// </summary>
    async Task<IEnumerable<string>> GetExistingTitlesAsync(T parentId, IEnumerable<string> titles)
    {
        var result = new List<string>();

        foreach (var title in titles.Distinct())
        {
            if (await IsExistAsync(title, parentId))
            {
                result.Add(title);
            }
        }

        return result;
    }

    /// <summary>
    ///  Copy the files in a folder
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <param name="toFolderId">The ID of the destination folder</param>
    Task<File<T>> CopyFileAsync(T fileId, T toFolderId);
    Task<File<TTo>> CopyFileAsync<TTo>(T fileId, TTo toFolderId);

    /// <summary>
    /// Copies a file the caller has just read from this DAO, so that the copy does not read it a second time.
    /// A DAO that cannot use the loaded file copies by its id.
    /// </summary>
    /// <param name="file">The file as this DAO returned it</param>
    /// <param name="toFolderId">The ID of the destination folder</param>
    Task<File<TTo>> CopyFileAsync<TTo>(File<T> file, TTo toFolderId)
    {
        ArgumentNullException.ThrowIfNull(file);

        return CopyFileAsync(file.Id, toFolderId);
    }

    /// <summary>
    /// Copies a file into a folder that the caller copies several files into: the DAO that saves into it keeps what it
    /// read about the folder in <paramref name="destination"/> and does not read it again for the next file. A DAO that
    /// cannot use it copies as <see cref="CopyFileAsync{TTo}(File{T}, TTo)"/> does.
    /// </summary>
    /// <param name="file">The file as this DAO returned it</param>
    /// <param name="destination">The destination, made with the folder as the caller has just read it</param>
    Task<File<TTo>> CopyFileAsync<TTo>(File<T> file, FileSaveDestination<TTo> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        return CopyFileAsync(file, destination.Folder.Id);
    }
    Task<File<string>> CopyFileAsync(T fileId, string toFolderId);

    /// <summary>
    ///   Rename file
    /// </summary>
    /// <param name="file"></param>
    /// <param name="newTitle">new name</param>
    Task<T> FileRenameAsync(File<T> file, string newTitle);

    /// <summary>
    ///   Update comment file
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <param name="fileVersion">file version</param>
    /// <param name="comment">new comment</param>
    Task<string> UpdateCommentAsync(T fileId, int fileVersion, string comment);
    /// <summary>
    ///   Continue file version
    /// </summary>
    /// <param name="fileId">file id</param>
    /// <param name="fileVersion">file version</param>
    Task ContinueVersionAsync(T fileId, int fileVersion);
    /// <summary>
    /// Check the need to use the trash before removing
    /// </summary>
    /// <param name="file"></param>
    /// <returns></returns>
    bool UseTrashForRemove(File<T> file);
    /// <summary>
    /// Save form role mappings
    /// </summary>
    /// <param name="formId"></param>
    /// <param name="formRoles"></param>
    /// <returns></returns>
    Task SaveFormRoleMapping(T formId, IEnumerable<FormRole> formRoles);

    /// <summary>
    /// Get form role mappings
    /// </summary>
    /// <param name="formId"></param>
    /// <returns></returns>
    IAsyncEnumerable<FormRole> GetFormRoles(T formId);

    /// <summary>
    /// Get form role mappings
    /// </summary>
    /// <param name="formId"></param>
    /// <param name="userId"></param>
    /// <returns></returns>
    Task<(int, List<FormRole>)> GetUserFormRoles(T formId, Guid userId);

    /// <summary>
    /// Get user form roles in room
    /// </summary>
    /// <param name="roomId"></param>
    /// <param name="userId"></param>
    /// <returns></returns>
    IAsyncEnumerable<FormRole> GetUserFormRolesInRoom(T roomId, Guid userId);
    /// <summary>Records the first opening of this role by its user.</summary>
    Task MarkFormRoleOpenedAsync(T formId, FormRole role);

    /// <summary>Records the submission of this role by its user.</summary>
    Task SubmitFormRoleAsync(T formId, FormRole role);

    /// <summary>
    /// Deletes roles for form
    /// </summary>
    /// <param name="formId"></param>
    /// <returns></returns>
    Task DeleteFormRolesAsync(T formId);

    /// <summary>
    /// Updates category and forcesave
    /// </summary>
    /// <param name="fileId"></param>
    /// <param name="fileVersion"></param>
    /// <param name="category"></param>
    /// <param name="forcesave"></param>
    /// <returns></returns>
    Task<int> UpdateCategoryAsync(T fileId, int fileVersion, int category, ForcesaveType forcesave = ForcesaveType.None);

    string GetUniqFilePath(File<T> file, string fileTitle);

    #region chunking

    Task<ChunkedUploadSession<T>> CreateUploadSessionAsync(File<T> file, long contentLength);
    Task<File<T>> UploadChunkAsync(ChunkedUploadSession<T> uploadSession, Stream chunkStream, long chunkLength, int? chunkNumber = null);
    Task<File<T>> FinalizeUploadSessionAsync(ChunkedUploadSession<T> uploadSession);
    Task AbortUploadSessionAsync(ChunkedUploadSession<T> uploadSession);
    Task<long> GetTransferredBytesCountAsync(ChunkedUploadSession<T> uploadSession);

    #endregion

    #region Only in TMFileDao

    /// <summary>
    /// Set created by
    /// </summary>
    /// <param name="oldOwnerId"></param>
    /// <param name="newOwnerId"></param>
    /// <param name="exceptFolderIds"></param>
    Task ReassignFilesAsync(Guid oldOwnerId, Guid newOwnerId, IEnumerable<T> exceptFolderIds);

    /// <summary>
    /// Set created by
    /// </summary>
    /// <param name="newOwnerId"></param>
    /// <param name="fileIds"></param>
    Task ReassignFilesAsync(Guid newOwnerId, IEnumerable<T> fileIds);

    /// <summary>
    /// Search files in SharedWithMe &amp; Projects
    /// </summary>
    /// <param name="parentIds"></param>
    /// <param name="filterType"></param>
    /// <param name="subjectGroup"></param>
    /// <param name="subjectID"></param>
    /// <param name="searchText"></param>
    /// <param name="extension"></param>
    /// <param name="searchInContent"></param>
    /// <returns></returns>
    IAsyncEnumerable<File<T>> GetFilesAsync(IEnumerable<T> parentIds, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText, string[] extension,
        bool searchInContent);
    /// <summary>
    ///   Checks whether file exists on storage
    /// </summary>
    /// <param name="file">file</param>
    /// <returns></returns>

    Task<bool> IsExistOnStorageAsync(File<T> file);

    Task SaveEditHistoryAsync(File<T> file, string changes, Stream differenceStream);

    IAsyncEnumerable<EditHistory> GetEditHistoryAsync(DocumentServiceHelper documentServiceHelper, T fileId, int fileVersion = 0);

    Task<Stream> GetDifferenceStreamAsync(File<T> file);

    Task<bool> ContainChangesAsync(T fileId, int fileVersion);

    Task SetThumbnailStatusAsync(File<T> file, Thumbnail status);

    string GetUniqThumbnailPath(File<T> file, uint width, uint height);

    Task<Stream> GetThumbnailAsync(File<T> file, uint width, uint height);

    Task<Stream> GetThumbnailAsync(T fileId, uint width, uint height);

    Task<EntryProperties<T>> GetProperties(T fileId);

    Task<Dictionary<T, EntryProperties<T>>> GetPropertiesAsync(IEnumerable<T> filesIds);

    Task SaveProperties(T fileId, EntryProperties<T> entryProperties);

    Task<int> GetFilesCountAsync(T parentId, FilterType filterType, bool subjectGroup, Guid subjectId, string searchText, string[] extension, bool searchInContent,
        bool withSubfolders = false, bool excludeSubject = false, T roomId = default,
        FormsItemDto formsItemDto = null, FolderType parentType = FolderType.DEFAULT, AdditionalFilterOption additionalFilterOption = AdditionalFilterOption.All, bool applyFormStepFilter = false, List<FolderType> folderType = null, MetadataFilter metadataFilter = null);

    Task<int> SetCustomOrder(T fileId, T parentFolderId, int order);

    Task InitCustomOrder(Dictionary<T, int> fileIds, T parentFolderId);

    IAsyncEnumerable<File<T>> GetFilesByTagAsync(Guid tagOwner, IEnumerable<TagType> tagType, FilterType filterType, bool subjectGroup, Guid subjectId,
        string searchText, string[] extension, bool searchInContent, bool excludeSubject, Location? location, int trashId, List<FolderType> folderType, OrderBy orderBy, int offset, int count,
        MetadataFilter metadataFilter = null);

    Task<int> GetSharedFilesCountAsync(T parentId);

    IAsyncEnumerable<File<T>> GetSharedFilesAsync(T parentId, int offset = 0, int count = -1);

    Task SetVectorizationStatusAsync(T fileId, VectorizationStatus status, Func<Task> action = null);

    Task<bool> IsVectorizationDeletedAsync(T fileId);

    Task DeleteVectorizationIfDeletedAsync(T fileId);

    Task SetFileKey(T fileId, IEnumerable<FileKeyData> keys);
    Task<List<FileKeys>> GetFileKeys(T fileId, Guid userId);

    /// <summary>The ones of <paramref name="fileIds"/> that hold a key for <paramref name="userId"/>.</summary>
    IAsyncEnumerable<T> GetFileIdsWithKeyAsync(IEnumerable<T> fileIds, Guid userId);

    /// <summary>Removes the keys of <paramref name="fileIds"/> held for <paramref name="userIds"/> and returns the users who held one.</summary>
    Task<List<Guid>> DeleteFileKeysAsync(IEnumerable<T> fileIds, IEnumerable<Guid> userIds);

    /// <summary>Removes every file key held for <paramref name="userId"/> on the portal.</summary>
    Task DeleteFileKeysAsync(Guid userId);

    #endregion
}
public interface ICacheFileDao<T> : IFileDao<T>;
