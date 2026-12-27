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

namespace ASC.Files.Core.Security;

public interface ISecurityDao<T>
{
    Task SetShareAsync(FileShareRecord<T> r);

    /// <summary>Stores the record unless the subject has one on the entry; false when it does, and that one is kept.</summary>
    Task<bool> AddShareAsync(FileShareRecord<T> r);

    IAsyncEnumerable<FileShareRecord<T>> GetSharesAsync(IEnumerable<Guid> subjects, Guid? ownerId = null);

    /// <summary>
    /// The records of the links with these ids that a share key may name (<see cref="ShareKeyLink"/>); an id of any
    /// other record gives nothing. Read the id of a share key through this method, never through <see cref="GetSharesAsync(IEnumerable{Guid}, Guid?)"/>.
    /// </summary>
    IAsyncEnumerable<FileShareRecord<T>> GetShareKeyLinksAsync(IEnumerable<Guid> linkIds);

    /// <summary>
    /// The ids among these that name a link a share key may name, each once, without reading the records.
    /// </summary>
    IAsyncEnumerable<Guid> GetShareKeyLinkIdsAsync(IEnumerable<Guid> ids);
    Task<IEnumerable<FileShareRecord<T>>> GetSharesAsync(FileEntry<T> entry, HashSet<Guid> subjects = null, bool includeAiProjectAccess = false);
    Task RemoveBySubjectAsync(Guid subject, bool withoutOwner);
    Task RemoveSecuritiesAsync(Guid subject, Guid ownerId, SubjectType subjectType);
    Task RemoveAiProjectMemberAsync(Guid userId, int projectId);
    Task RemoveFromAiProjectsAsync(Guid userId);
    Task MarkAiProjectThreadsDeletedAsync(Guid userId);
    Task MarkOwnedAiProjectThreadsDeletedAsync(Guid userId);
    IAsyncEnumerable<FileShareRecord<T>> GetPureShareRecordsAsync(IEnumerable<FileEntry<T>> entries);
    IAsyncEnumerable<FileShareRecord<T>> GetPureShareRecordsAsync(FileEntry<T> entry);
    Task DeleteShareRecordsAsync(IEnumerable<FileShareRecord<T>> records);
    Task<int> GetPureSharesCountAsync(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status, string text);
    IAsyncEnumerable<FileShareRecord<T>> GetPureSharesAsync(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status, string text, int offset = 0, int count = -1);
    IAsyncEnumerable<FileShareRecord<T>> GetPureSharesAsync(FileEntry<T> entry, IEnumerable<Guid> subjects);
    Task<bool> IsPublicAsync(FileEntry<T> entry);
    // knownToSubjects: the caller's own id and the ids of its groups when the caller may only see the users it
    // already works with, or null when it may see every user of the portal.
    // knownFromShares: the accounts of the entry's access list, as the caller sees it, that count as known to it - the
    // list without its Restrict records, which deny access and make nobody known. Read only with knownToSubjects.
    // sharedVisible: the caller may see the access list of the entry; without it nobody is reported as having access,
    // includeShared returns nothing and excludeShared excludes nobody.
    IAsyncEnumerable<UserInfoWithShared> GetUsersWithSharedAsync(FileEntry<T> entry, string text, EmployeeStatus? employeeStatus, EmployeeActivationStatus? activationStatus, bool excludeShared, bool includeShared, bool sharedVisible, string separator, bool includeStrangers, IReadOnlyCollection<Guid> knownToSubjects, IEnumerable<Guid> knownFromShares, Area area, bool? invitedByMe, Guid? inviterId, IEnumerable<EmployeeType> employeeTypes, IEnumerable<Guid> parentUserIds, int offset = 0, int count = -1);
    Task<int> GetUsersWithSharedCountAsync(FileEntry<T> entry, string text, EmployeeStatus? employeeStatus, EmployeeActivationStatus? activationStatus, bool excludeShared, bool includeShared, bool sharedVisible, string separator, bool includeStrangers, IReadOnlyCollection<Guid> knownToSubjects, IEnumerable<Guid> knownFromShares, Area area, bool? invitedByMe, Guid? inviterId, IEnumerable<EmployeeType> employeeTypes, IEnumerable<Guid> parentUserIds);
    // everyoneOnly: the caller may not read the groups of the portal, so only the Everyone group is offered.
    IAsyncEnumerable<GroupInfoWithShared> GetGroupsWithSharedAsync(FileEntry<T> entry, string text, bool excludeShared, bool everyoneOnly, int offset, int count, IEnumerable<Guid> parentUserIds);
    Task<int> GetGroupsWithSharedCountAsync(FileEntry<T> entry, string text, bool excludeShared, bool everyoneOnly, IEnumerable<Guid> parentUserIds);
    IAsyncEnumerable<GroupMemberSecurityRecord> GetGroupMembersWithSecurityAsync(FileEntry<T> entry, Guid groupId, string text, int offset, int count);
    Task<int> GetGroupMembersWithSecurityCountAsync(FileEntry<T> entry, Guid groupId, string text);
    Task<int> UpdateShareByFolderTypesAsync(Guid subject, IEnumerable<FolderType> folderTypes, FileShare share);

    /// <summary>
    /// Sets the share flags (<see cref="FileEntry.Shared"/>, <see cref="FileEntry.SharedForUser"/>,
    /// <see cref="FileEntry.SharedExternal"/>) of folders a list read without the share records of each folder
    /// (<c>shareFlagsLater</c> of <see cref="IFolderDao{T}"/>), with one read for all of them and by the rule a list
    /// read with the records sets them. A provider folder gets its flag when it is read and is left as it is.
    /// </summary>
    Task SetFolderShareFlagsAsync(IReadOnlyCollection<Folder<T>> folders);
}
