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

using ASC.Files.Core.Mapping;

using User = ASC.Core.Common.EF.User;

namespace ASC.Files.Core.Data;

[Scope]
internal abstract class SecurityBaseDao<T>(
    IDaoFactory daoFactory,
    UserManager userManager,
    IDbContextFactory<FilesDbContext> dbContextFactory,
    TenantManager tenantManager,
    TenantUtil tenantUtil,
    SetupInfo setupInfo,
    MaxTotalSizeStatistic maxTotalSizeStatistic,
    SettingsManager settingsManager,
    AuthContext authContext,
    IServiceProvider serviceProvider,
    SecurityTreeRecordMapper mapper,
    IDistributedLockProvider distributedLockProvider)
    : AbstractDao(dbContextFactory,
        userManager,
        tenantManager,
        tenantUtil,
        setupInfo,
        maxTotalSizeStatistic,
        settingsManager,
        authContext,
        serviceProvider,
        distributedLockProvider)
{
    public async Task RemoveSecuritiesAsync(Guid subject, Guid ownerId, SubjectType subjectType)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        await filesDbContext.RemoveSecuritiesAsync(tenantId, subject, ownerId, subjectType);
    }

    public async Task RemoveAiProjectMemberAsync(Guid userId, int projectId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var deletedOn = ThreadsStorage.TruncateToMilliseconds(DateTime.UtcNow);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tr = await context.Database.BeginTransactionAsync();

            await context.DeleteForSetShareAsync(tenantId, userId, [projectId], [], FileEntryType.Folder);
            await context.MarkProjectMemberThreadsDeletedAsync(tenantId, projectId, userId, deletedOn);

            await tr.CommitAsync();
        });
    }

    public async Task RemoveFromAiProjectsAsync(Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var deletedOn = ThreadsStorage.TruncateToMilliseconds(DateTime.UtcNow);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync();
            await using var tr = await context.Database.BeginTransactionAsync();

            await context.DeleteAiProjectSharesAsync(tenantId, userId);
            await context.MarkAiProjectThreadsDeletedAsync(tenantId, userId, deletedOn);

            await tr.CommitAsync();
        });
    }

    public async Task MarkAiProjectThreadsDeletedAsync(Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var deletedOn = ThreadsStorage.TruncateToMilliseconds(DateTime.UtcNow);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        await filesDbContext.MarkAiProjectThreadsDeletedAsync(tenantId, userId, deletedOn);
    }

    public async Task MarkOwnedAiProjectThreadsDeletedAsync(Guid userId)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var deletedOn = ThreadsStorage.TruncateToMilliseconds(DateTime.UtcNow);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        await filesDbContext.MarkOwnedAiProjectThreadsDeletedAsync(tenantId, userId, deletedOn);
    }

    public async Task DeleteShareRecordsAsync(IEnumerable<FileShareRecord<T>> records)
    {
        var mapping = daoFactory.GetMapping<T>();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        foreach (var record in records)
        {
            var (mappedId, _) = await mapping.MappingIdAsync(record.EntryId);
            var query = await filesDbContext
                .ForDeleteShareRecordsAsync(record.TenantId, record.EntryType, record.Subject, mappedId)
                .ToListAsync();

            filesDbContext.RemoveRange(query);
        }
        await filesDbContext.SaveChangesAsync();
    }

    public async Task SetShareAsync(FileShareRecord<T> r)
    {
        var mapping = daoFactory.GetMapping<T>();
        if (r.Share == FileShare.None)
        {
            var (entryId, internalEntryId) = await mapping.MappingIdAsync(r.EntryId);
            if (string.IsNullOrEmpty(entryId) && internalEntryId == 0)
            {
                return;
            }

            var tenantId = _tenantManager.GetCurrentTenantId();

            await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
            var strategy = filesDbContext.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async () =>
            {
                await using var context = await _dbContextFactory.CreateDbContextAsync();
                await using var tr = await context.Database.BeginTransactionAsync();

                List<int> internalFiles = [];
                List<string> thirdPartyFiles = [];

                if (r.EntryType == FileEntryType.Folder)
                {
                    List<string> thirdPartyFolders = [];
                    List<int> internalFolders = [];

                    if (internalEntryId != 0)
                    {
                        var foldersInt = await context.FolderIdsAsync(internalEntryId).ToListAsync();

                        internalFolders.AddRange(foldersInt);
                        internalFiles.AddRange(await context.FilesIdsAsync(tenantId, foldersInt).ToListAsync());
                    }
                    else
                    {
                        thirdPartyFolders.Add(entryId);
                    }

                    await context.DeleteForSetShareAsync(r.TenantId, r.Subject, internalFolders, thirdPartyFolders, FileEntryType.Folder);
                }
                else
                {
                    if (internalEntryId != 0)
                    {
                        internalFiles.Add(internalEntryId);
                    }
                    else
                    {
                        thirdPartyFiles.Add(entryId);
                    }
                }

                if (internalFiles.Count > 0 || thirdPartyFiles.Count > 0)
                {
                    await context.DeleteForSetShareAsync(r.TenantId, r.Subject, internalFiles, thirdPartyFiles, FileEntryType.File);
                }

                if (r.SubjectType is SubjectType.PrimaryExternalLink or SubjectType.ExternalLink)
                {
                    await context.DeleteTagLinksByTypeAsync(tenantId, entryId, r.EntryType, TagType.RecentByLink, r.Subject != Guid.Empty ? r.Subject.ToString() : null);
                    await context.DeleteTagsAsync(tenantId);
                }

                await context.SaveChangesAsync();
                await tr.CommitAsync();
            });
        }
        else
        {
            var (thirdPartyId, internalId) = await mapping.MappingIdAsync(r.EntryId, true);

            var toInsert = mapper.MapFileShareRecordToDbFilesSecurity(r);
            toInsert.EntryId = thirdPartyId;
            toInsert.InternalEntryId = internalId;

            try
            {
                await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
                await filesDbContext.AddOrUpdateAsync(context => context.Security, toInsert);
                await filesDbContext.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                // The record was deleted between the lookup and the UPDATE (a concurrent revoke of the
                // same link). Upsert once more on a fresh context: the row is gone, so it is inserted -
                // the same result as updating an unknown link id sequentially.
                await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
                await filesDbContext.AddOrUpdateAsync(context => context.Security, toInsert);
                await filesDbContext.SaveChangesAsync();
            }
        }
    }

    public async IAsyncEnumerable<FileShareRecord<T>> GetSharesAsync(IEnumerable<Guid> subjects, Guid? ownerId = null)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = filesDbContext.SharesAsync(tenantId, subjects, ownerId ?? Guid.Empty);

        await foreach (var e in q)
        {
            yield return await ToFileShareRecordAsync(e);
        }
    }

    public async IAsyncEnumerable<FileShareRecord<T>> GetShareKeyLinksAsync(IEnumerable<Guid> linkIds)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var e in filesDbContext.LinkSharesAsync(tenantId, linkIds, ShareKeyLink.Types))
        {
            yield return await ToFileShareRecordAsync(e);
        }
    }

    public async IAsyncEnumerable<Guid> GetShareKeyLinkIdsAsync(IEnumerable<Guid> ids)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var id in filesDbContext.LinkIdsAsync(tenantId, ids, ShareKeyLink.Types))
        {
            yield return id;
        }
    }

    public IAsyncEnumerable<FileShareRecord<T>> GetPureShareRecordsAsync(IEnumerable<FileEntry<T>> entries)
    {
        if (entries == null)
        {
            return AsyncEnumerable.Empty<FileShareRecord<T>>();
        }

        return InternalGetPureShareRecordsAsync(entries);
    }

    private async IAsyncEnumerable<FileShareRecord<T>> InternalGetPureShareRecordsAsync(IEnumerable<FileEntry<T>> entries)
    {
        var files = new List<string>();
        var folders = new List<string>();

        foreach (var entry in entries)
        {
            await SelectFilesAndFoldersForShareAsync(entry, files, folders, null);
        }

        await foreach (var e in GetPureShareRecordsDbAsync(files, folders))
        {
            yield return e;
        }
    }

    public IAsyncEnumerable<FileShareRecord<T>> GetPureShareRecordsAsync(FileEntry<T> entry)
    {
        if (entry == null)
        {
            return AsyncEnumerable.Empty<FileShareRecord<T>>();
        }

        return InternalGetPureShareRecordsAsync(entry);
    }

    public async IAsyncEnumerable<GroupMemberSecurityRecord> GetGroupMembersWithSecurityAsync(FileEntry<T> entry, Guid groupId, string text, int offset, int count)
    {
        if (entry == null)
        {
            yield break;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var (mappedId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var groupShare = await GetGroupShareAsync(filesDbContext, tenantId, mappedId, entry.FileEntryType, groupId);

        if (groupShare == FileShare.None)
        {
            yield break;
        }

        var users = filesDbContext.Users
            .Join(filesDbContext.UserGroup, user => user.Id, ug => ug.Userid, (user, ug) => new { user, ug })
            .Where(r => r.ug.TenantId == tenantId && r.ug.UserGroupId == groupId && !r.ug.Removed && r.ug.RefType == UserGroupRefType.Contains)
            .Select(r => r.user);

        if (!string.IsNullOrEmpty(text))
        {
            // Normalised as in the count: where the database compares with regard to case, a value with an uppercase
            // letter would otherwise give an empty page under a total.
            text = GetSearchText(text);
            users = users.Where(u => u.FirstName.ToLower().Contains(text) || u.LastName.ToLower().Contains(text) || u.Email.ToLower().Contains(text));
        }

        var q = users
            .GroupJoin(filesDbContext.Security, user => user.Id, dbFilesSecurity => dbFilesSecurity.Subject,
                (user, securities) => new { user, securities })
            .OrderBy(r => r.user.FirstName)
            .SelectMany(r => r.securities
                .Where(s => s.TenantId == tenantId && s.EntryId == mappedId && s.EntryType == entry.FileEntryType)
                .DefaultIfEmpty(), (u, s) => new GroupMemberSecurityRecord
                {
                    UserId = u.user.Id,
                    UserShare = s.Share,
                    GroupShare = groupShare
                });

        if (offset > 0)
        {
            q = q.Skip(offset);
        }

        if (count > 0)
        {
            q = q.Take(count);
        }

        await foreach (var record in q.AsAsyncEnumerable())
        {
            yield return record;
        }
    }

    /// <summary>
    /// The access the group has on the entry by a record of its own, or <see cref="FileShare.None"/> without one.
    /// </summary>
    private static async Task<FileShare> GetGroupShareAsync(FilesDbContext filesDbContext, int tenantId, string entryId, FileEntryType entryType, Guid groupId)
    {
        var record = await filesDbContext.EntrySharesBySubjectsAsync(tenantId, entryId, entryType, [groupId]).FirstOrDefaultAsync();

        return record?.Share ?? FileShare.None;
    }

    public async Task<int> GetGroupMembersWithSecurityCountAsync(FileEntry<T> entry, Guid groupId, string text)
    {
        if (entry == null)
        {
            return 0;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var (mappedId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        // The same condition as the list: a group without access to the entry has no members to show here, and a count
        // of any group would tell its size, and with a text whether a name or an email is among its members.
        if (await GetGroupShareAsync(filesDbContext, tenantId, mappedId, entry.FileEntryType, groupId) == FileShare.None)
        {
            return 0;
        }

        var q = filesDbContext.UserGroup.Where(g =>
            g.TenantId == tenantId && g.UserGroupId == groupId && !g.Removed && g.RefType == UserGroupRefType.Contains);

        if (string.IsNullOrEmpty(text))
        {
            return await q.CountAsync();
        }

        text = GetSearchText(text);

        return await q.Join(filesDbContext.Users, ug => ug.Userid, u => u.Id, (ug, u) => u)
            .Where(u => u.FirstName.ToLower().Contains(text) || u.LastName.ToLower().Contains(text) || u.Email.ToLower().Contains(text)).CountAsync();
    }

    public async Task<bool> IsPublicAsync(FileEntry<T> entry)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = await GetPureSharesQuery(tenantId, entry, ShareFilterType.Group, filesDbContext);

        return q.Any(q => q.Subject == Constants.GroupEveryone.ID);
    }

    public async Task<int> GetPureSharesCountAsync(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status, string text)
    {
        if (entry == null)
        {
            return 0;
        }

        text = GetSearchText(text);
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = await GetPureSharesQuery(tenantId, entry, filterType, filesDbContext);
        var textSearch = !string.IsNullOrEmpty(text);

        if (filterType is not (ShareFilterType.User or ShareFilterType.Group or ShareFilterType.UserOrGroup))
        {
            return await q.CountAsync();
        }

        switch (filterType)
        {
            case ShareFilterType.UserOrGroup:
                {
                    var userQuery = q.Join(filesDbContext.Users, s => s.Subject, u => u.Id, (security, user) => new { security, user });
                    var groupQuery = GetGroupShareRecords(q, filesDbContext, 1);

                    if (textSearch)
                    {
                        userQuery = userQuery.Where(r => !r.user.Removed && (r.user.FirstName.ToLower().Contains(text) || r.user.LastName.ToLower().Contains(text) || r.user.Email.ToLower().Contains(text)));
                        groupQuery = groupQuery.Where(r => r.Name.ToLower().Contains(text));
                    }

                    var userQuery1 = userQuery.GroupJoin(filesDbContext.UserGroup,
                            x => new
                            {
                                TenantId = tenantId,
                                Userid = x.user.Id,
                                UserGroupId = Constants.GroupGuest.ID,
                                RefType = UserGroupRefType.Contains,
                                Removed = false
                            },
                            ug => new
                            {
                                ug.TenantId,
                                ug.Userid,
                                ug.UserGroupId,
                                ug.RefType,
                                ug.Removed
                            },
                            (x, ug) => new { x.security, x.user, ug })
                        .SelectMany(
                            x => x.ug.DefaultIfEmpty(),
                            (x, ug) => new { x.security, x.user, ug });

                    var userQuery2 = userQuery1.Select(r => new SecurityOrderRecord
                    {
                        Security = r.security,
                        Order = r.user.ActivationStatus == EmployeeActivationStatus.Pending
                            ? 4
                            : r.ug != null
                                ? 3
                                : r.security.Share == FileShare.RoomManager
                                    ? 0
                                    : 2,
                        Name = r.user.ActivationStatus == EmployeeActivationStatus.Pending ? r.user.Email : r.user.FirstName
                    });

                    q = userQuery2.Concat(groupQuery)
                        .Select(r => r.Security);

                    break;
                }
            case ShareFilterType.User:
                {
                    var q1 = q.Join(filesDbContext.Users, s => s.Subject, u => u.Id,
                        (s, u) => new SecurityUserRecord { Security = s, User = u }).Where(r => !r.User.Removed);

                    if (textSearch)
                    {
                        q1 = q1.Where(r => r.User.FirstName.ToLower().Contains(text) || r.User.LastName.ToLower().Contains(text) || r.User.Email.ToLower().Contains(text));
                    }

                    if (status.HasValue)
                    {
                        q1 = q1.Where(s => s.User.ActivationStatus == status.Value);
                    }

                    q = q1.Select(r => r.Security);
                    break;
                }
            case ShareFilterType.Group:
                {
                    var q1 = GetGroupShareRecords(q, filesDbContext, 0);

                    if (textSearch)
                    {
                        q1 = q1.Where(r => r.Name.ToLower().Contains(text));
                    }

                    q = q1.Select(r => r.Security);
                    break;
                }
        }

        return await q.CountAsync();
    }

    public async IAsyncEnumerable<FileShareRecord<T>> GetPureSharesAsync(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status, string text, int offset = 0, int count = -1)
    {
        if (entry == null || count == 0)
        {
            yield break;
        }

        text = GetSearchText(text);

        var searchByText = !string.IsNullOrEmpty(text);
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = await GetPureSharesQuery(tenantId, entry, filterType, filesDbContext);

        switch (filterType)
        {
            case ShareFilterType.User when entry is IFolder { IsRoom: true }:
                {
                    var predicate = ShareCompareHelper.GetCompareExpression<SecurityUserRecord>(s => s.Security.Share, entry.RootFolderType);

                    var q1 = q.Join(filesDbContext.Users, s => s.Subject, u => u.Id,
                        (security, user) => new SecurityUserRecord { Security = security, User = user })
                        .Where(r => !r.User.Removed);

                    if (searchByText)
                    {
                        q1 = q1.Where(r => r.User.FirstName.ToLower().Contains(text) || r.User.LastName.ToLower().Contains(text) || r.User.Email.ToLower().Contains(text));
                    }

                    if (status.HasValue)
                    {
                        q1 = q1.Where(r => r.User.ActivationStatus == status.Value);
                    }

                    q = q1.OrderBy(r => (r.User.ActivationStatus & EmployeeActivationStatus.Activated) == EmployeeActivationStatus.Activated
                            ? 0
                            : r.User.ActivationStatus == EmployeeActivationStatus.Pending
                                ? 2
                                : 1)
                        .ThenBy(predicate)
                        .ThenBy(r => r.User.ActivationStatus == EmployeeActivationStatus.Pending ? r.User.Email : r.User.FirstName)
                        .Select(r => r.Security);
                    break;
                }
            case ShareFilterType.Group:
                {
                    var q1 = GetGroupShareRecords(q, filesDbContext, 0);

                    if (searchByText)
                    {
                        q1 = q1.Where(r => r.Name.ToLower().Contains(text));
                    }

                    var predicate = ShareCompareHelper.GetCompareExpression<SecurityOrderRecord>(s => s.Security.Share, entry.RootFolderType);

                    q = q1.OrderBy(predicate)
                        .ThenBy(r => r.Name)
                        .Select(r => r.Security);
                    break;
                }
            case ShareFilterType.UserOrGroup:
                {
                    var predicate = ShareCompareHelper.GetCompareExpression<SecurityOrderRecord>(r => r.Security.Share, entry.RootFolderType);

                    var userQuery = q.Join(filesDbContext.Users, s => s.Subject, u => u.Id,
                        (security, user) => new { security, user });

                    var groupQuery = GetGroupShareRecords(q, filesDbContext, 1);

                    if (searchByText)
                    {
                        userQuery = userQuery.Where(r =>
                            !r.user.Removed && (r.user.FirstName.ToLower().Contains(text) || r.user.LastName.ToLower().Contains(text) || r.user.Email.ToLower().Contains(text)));
                        groupQuery = groupQuery.Where(r => r.Name.ToLower().Contains(text));
                    }

                    var userQuery1 = userQuery.GroupJoin(filesDbContext.UserGroup,
                            x => new
                            {
                                TenantId = tenantId,
                                Userid = x.user.Id,
                                UserGroupId = Constants.GroupGuest.ID,
                                RefType = UserGroupRefType.Contains,
                                Removed = false
                            },
                            ug => new
                            {
                                ug.TenantId,
                                ug.Userid,
                                ug.UserGroupId,
                                ug.RefType,
                                ug.Removed
                            },
                            (x, ug) => new { x.security, x.user, ug })
                        .SelectMany(
                            x => x.ug.DefaultIfEmpty(),
                            (x, ug) => new { x.security, x.user, ug });

                    var userQuery2 = userQuery1.Select(r => new SecurityOrderRecord
                    {
                        Security = r.security,
                        Order = r.user.ActivationStatus == EmployeeActivationStatus.Pending
                            ? 4
                            : r.ug != null
                                ? 3
                                : r.security.Share == FileShare.RoomManager
                                    ? 0
                                    : 2,
                        Name = r.user.ActivationStatus == EmployeeActivationStatus.Pending ? r.user.Email : r.user.FirstName
                    });

                    q = userQuery2.Concat(groupQuery)
                        .OrderBy(r => r.Order)
                        .ThenBy(predicate)
                        .ThenBy(r => r.Name)
                        .Select(r => r.Security);

                    break;
                }
            case ShareFilterType.ExternalLink:
                {
                    var predicate = ShareCompareHelper.GetCompareExpression<DbFilesSecurity>(s => s.Share, entry.RootFolderType);
                    q = q.OrderByDescending(x => x.SubjectType).ThenBy(predicate);
                    break;
                }
            default:
                {
                    var predicate = ShareCompareHelper.GetCompareExpression<DbFilesSecurity>(s => s.Share, entry.RootFolderType);
                    q = q.OrderBy(predicate);
                    break;
                }
        }

        if (offset > 0)
        {
            q = q.Skip(offset);
        }

        if (count > 0)
        {
            q = q.Take(count);
        }

        // read everything first: mapping a record queries the id mapping through another context
        var records = await q.ToListAsync();

        foreach (var r in records)
        {
            yield return await ToFileShareRecordAsync(r);
        }
    }

    public async IAsyncEnumerable<GroupInfoWithShared> GetGroupsWithSharedAsync(FileEntry<T> entry, string text, bool excludeShared, bool everyoneOnly, int offset, int count, IEnumerable<Guid> parentUserIds)
    {
        if (entry == null || count == 0)
        {
            yield break;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var (mappedId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetGroupsWithSharedQuery(tenantId, mappedId, text, entry, excludeShared, everyoneOnly, filesDbContext, parentUserIds);

        if (offset > 0)
        {
            q = q.Skip(offset);
        }

        if (count > 0)
        {
            q = q.Take(count);
        }

        foreach (var r in await q.ToListAsync())
        {
            yield return new GroupInfoWithShared { GroupInfo = r.Group.MapToGroupInfo(), Shared = r.Shared };
        }
    }

    public async Task<int> GetGroupsWithSharedCountAsync(FileEntry<T> entry, string text, bool excludeShared, bool everyoneOnly, IEnumerable<Guid> parentUserIds)
    {
        if (entry == null)
        {
            return 0;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var (mappedId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var q = GetGroupsWithSharedQuery(tenantId, mappedId, text, entry, excludeShared, everyoneOnly, filesDbContext, parentUserIds);

        return await q.CountAsync();
    }

    /// <summary>
    /// The share records of groups with the group name. The system group Everyone has no row in
    /// <c>core_group</c>, so its records are matched by subject and named from the constant.
    /// </summary>
    // Not precompiled on purpose: composed per filterType on top of GetPureSharesQuery, whose source can be FromSqlRaw
    private static IQueryable<SecurityOrderRecord> GetGroupShareRecords(IQueryable<DbFilesSecurity> q, FilesDbContext filesDbContext, int order)
    {
        var everyoneId = Constants.GroupEveryone.ID;
        var everyoneName = Constants.GroupEveryone.Name;

        return q.GroupJoin(filesDbContext.Groups, s => s.Subject, g => g.Id, (security, groups) => new { security, groups })
            .SelectMany(x => x.groups.DefaultIfEmpty(), (x, group) => new { x.security, group })
            .Where(r => r.group != null || r.security.Subject == everyoneId)
            .Select(r => new SecurityOrderRecord
            {
                Security = r.security,
                Order = order,
                Name = r.group != null ? r.group.Name : everyoneName
            });
    }

    /// <summary>
    /// The portal's groups plus the system group Everyone. Everyone has no row in <c>core_group</c>,
    /// so it is added as one constant row per tenant, taken from <c>tenants_tenants</c>.
    /// </summary>
    // Not precompiled on purpose: the base of GetGroupsWithSharedQuery, which adds an optional name filter and one of two share joins
    private static IQueryable<DbGroup> GetGroupsWithEveryone(int tenantId, FilesDbContext filesDbContext)
    {
        var everyoneId = Constants.GroupEveryone.ID;
        var everyoneName = Constants.GroupEveryone.Name;
        var everyoneCategoryId = Constants.GroupEveryone.CategoryID;

        var groups = filesDbContext.Groups
            .Where(g => g.TenantId == tenantId && !g.Removed)
            .Select(g => new DbGroup
            {
                TenantId = g.TenantId,
                Id = g.Id,
                Name = g.Name,
                CategoryId = g.CategoryId,
                ParentId = g.ParentId,
                Sid = g.Sid,
                Removed = g.Removed,
                LastModified = g.LastModified
            });

        var everyone = filesDbContext.Tenants
            .Where(t => t.Id == tenantId)
            .Select(t => new DbGroup
            {
                TenantId = t.Id,
                Id = everyoneId,
                Name = everyoneName,
                CategoryId = everyoneCategoryId,
                ParentId = null,
                Sid = null,
                Removed = false,
                LastModified = t.CreationDateTime
            });

        return groups.Concat(everyone);
    }

    private IQueryable<GroupWithShared> GetGroupsWithSharedQuery(int tenantId, string entryId, string text, FileEntry entry, bool excludeShared, bool everyoneOnly, FilesDbContext filesDbContext, IEnumerable<Guid> parentUserIds)
    {
        var q = GetGroupsWithEveryone(tenantId, filesDbContext);

        // Not precompiled on purpose: an optional predicate could be compiled, but the query it narrows is built per
        // call from the request filters (text, excludeShared) and has no compiled form to add it to.
        if (everyoneOnly)
        {
            var everyoneId = Constants.GroupEveryone.ID;
            q = q.Where(g => g.Id == everyoneId);
        }

        if (!string.IsNullOrEmpty(text))
        {
            text = GetSearchText(text);

            q = q.Where(g => g.Name.ToLower().Contains(text));
        }

        var q1 = excludeShared ?
            q.Where(g => !filesDbContext.Security.Any(s => s.TenantId == tenantId && s.EntryType == entry.FileEntryType && s.EntryId == entryId && s.Subject == g.Id) && !parentUserIds.Contains(g.Id))
                .OrderBy(g => g.Name)
                .Select(g => new GroupWithShared { Group = g, Shared = false }) :
            from @group in q
              join security in filesDbContext.Security.Where(s => s.TenantId == tenantId && s.EntryId == entryId && s.EntryType == entry.FileEntryType)
                  on @group.Id equals security.Subject into joinedSet
              from s in joinedSet.DefaultIfEmpty()
              orderby @group.Name
              select new GroupWithShared { Group = @group, Shared = s != null || parentUserIds.Contains(@group.Id) };

        return q1;
    }

    public async IAsyncEnumerable<UserInfoWithShared> GetUsersWithSharedAsync(FileEntry<T> entry, string text, EmployeeStatus? employeeStatus, EmployeeActivationStatus? activationStatus,
        bool excludeShared, bool includeShared, bool sharedVisible, string separator, bool includeStrangers, IReadOnlyCollection<Guid> knownToSubjects, IEnumerable<Guid> knownFromShares, Area area, bool? invitedByMe, Guid? inviterId, IEnumerable<EmployeeType> employeeTypes, IEnumerable<Guid> parentUserIds, int offset = 0, int count = -1)
    {
        if (entry == null || count == 0 || (includeShared && !sharedVisible))
        {
            yield break;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var (mappedId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q1 = GetUsersWithSharedQuery(tenantId, mappedId, entry, text, employeeStatus, activationStatus, excludeShared, includeShared, sharedVisible, filesDbContext, separator,
            includeStrangers, knownToSubjects, knownFromShares, area, invitedByMe, inviterId, employeeTypes, parentUserIds);

        if (offset > 0)
        {
            q1 = q1.Skip(offset);
        }

        if (count > 0)
        {
            q1 = q1.Take(count);
        }

        await foreach (var r in q1.AsAsyncEnumerable())
        {
            yield return new UserInfoWithShared { UserInfo = r.User.Map(), Shared = r.Shared };
        }
    }

    public async Task<int> GetUsersWithSharedCountAsync(FileEntry<T> entry, string text, EmployeeStatus? employeeStatus, EmployeeActivationStatus? activationStatus,
        bool excludeShared, bool includeShared, bool sharedVisible, string separator, bool includeStrangers, IReadOnlyCollection<Guid> knownToSubjects, IEnumerable<Guid> knownFromShares, Area area, bool? invitedByMe, Guid? inviterId, IEnumerable<EmployeeType> employeeTypes, IEnumerable<Guid> parentUserIds)
    {
        if (entry == null || (includeShared && !sharedVisible))
        {
            return 0;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var (mappedId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);

        var q1 = GetUsersWithSharedQuery(tenantId, mappedId, entry, text, employeeStatus, activationStatus, excludeShared, includeShared, sharedVisible, filesDbContext, separator, includeStrangers, knownToSubjects, knownFromShares, area, invitedByMe, inviterId, employeeTypes, parentUserIds);

        return await q1.CountAsync();
    }

    private IQueryable<UserWithShared> GetUsersWithSharedQuery(
        int tenantId,
        string entryId,
        FileEntry entry,
        string text,
        EmployeeStatus? employeeStatus,
        EmployeeActivationStatus? activationStatus,
        bool excludeShared,
        bool includeShared,
        bool sharedVisible,
        FilesDbContext filesDbContext,
        string separator,
        bool includeStrangers,
        IReadOnlyCollection<Guid> knownToSubjects,
        IEnumerable<Guid> knownFromShares,
        Area area,
        bool? invitedByMe,
        Guid? inviterId,
        IEnumerable<EmployeeType> employeeTypes,
        IEnumerable<Guid> parentUserIds)
    {
        var q = filesDbContext.Users
            .Where(u => u.TenantId == tenantId && !u.Removed);

        // The guests stay filtered by the caller's relations below, as for a room admin: a share to a guest is
        // accepted only for a related one (CanUserShareAnotherUserAsync), so a guest met in a room only is not offered.
        if (knownToSubjects != null)
        {
            q = FilterByKnownTo(q, tenantId, _authContext.CurrentAccount.ID, knownToSubjects, knownFromShares, filesDbContext);
        }

        if (employeeStatus.HasValue)
        {
            q = q.Where(u => u.Status == employeeStatus.Value);
        }

        if (activationStatus.HasValue)
        {
            q = q.Where(u => u.ActivationStatus == activationStatus.Value);
        }

        // Who invited an account is shown to DocSpace admins only (includeStrangers is set for them alone), so anybody
        // else - a room admin as well as a caller limited to the accounts it knows - may filter by itself as the
        // inviter but not by another account: the filter would tell it whom that account invited.
        if (!includeStrangers && inviterId.HasValue && inviterId.Value != _authContext.CurrentAccount.ID)
        {
            inviterId = null;
        }

        q = UserQueryHelper.FilterByInviter(q, invitedByMe, inviterId, _authContext.CurrentAccount.ID);
        if (employeeTypes.Any())
        {
            var groups = new List<Guid>();
            var exGroups = new List<Guid>();
            foreach (var emplType in employeeTypes)
            {
                switch (emplType)
                {
                    case EmployeeType.RoomAdmin:
                        exGroups.Add(Constants.GroupGuest.ID);
                        exGroups.Add(Constants.GroupAdmin.ID);
                        exGroups.Add(Constants.GroupUser.ID);
                        break;
                    case EmployeeType.Guest:
                        groups.Add(Constants.GroupGuest.ID);
                        break;
                    case EmployeeType.DocSpaceAdmin:
                        groups.Add(Constants.GroupAdmin.ID);
                        break;
                    case EmployeeType.User:
                        groups.Add(Constants.GroupUser.ID);
                        break;

                }
            }
            q = q.Where(u =>
                    filesDbContext.UserGroup.Any(ug =>
                        ug.TenantId == tenantId &&
                        ug.Userid == u.Id &&
                        groups.Contains(ug.UserGroupId) &&
                        !ug.Removed) ||

                        !filesDbContext.UserGroup.Any(ug =>
                        ug.TenantId == tenantId &&
                        ug.Userid == u.Id &&
                        exGroups.Contains(ug.UserGroupId) &&
                        !ug.Removed));
        }

        switch (area)
        {
            case Area.People:
                q = q.Where(u =>
                    !filesDbContext.UserGroup.Any(ug =>
                        ug.TenantId == tenantId &&
                        ug.Userid == u.Id &&
                        ug.UserGroupId == Constants.GroupGuest.ID &&
                        ug.RefType == UserGroupRefType.Contains &&
                        !ug.Removed));
                break;
            case Area.Guests:
                {
                    q = q.Join(filesDbContext.UserGroup,
                        u => new
                        {
                            TenantId = tenantId,
                            Userid = u.Id,
                            UserGroupId = Constants.GroupGuest.ID,
                            RefType = UserGroupRefType.Contains,
                            Removed = false
                        },
                        ug => new
                        {
                            ug.TenantId,
                            ug.Userid,
                            ug.UserGroupId,
                            ug.RefType,
                            ug.Removed
                        },
                        (u, ug) => u);

                    if (!includeStrangers)
                    {
                        q = q.Join(filesDbContext.UserRelations,
                            u => new
                            {
                                TenantId = tenantId,
                                SourceUserId = _authContext.CurrentAccount.ID,
                                TargetUserId = u.Id
                            },
                            ur => new
                            {
                                ur.TenantId,
                                ur.SourceUserId,
                                ur.TargetUserId
                            },
                            (u, ur) => u);
                    }
                    break;
                }
        }

        q = UserQueryHelper.FilterByText(q, text, separator);

        // Who has access to the entry is told only to a caller that may see its access list (FileSharing.CanSeeSharesAsync):
        // otherwise a reader of somebody's document would learn which of its contacts the document is shared with.
        // includeShared without it is answered with nothing before the query is built.
        var q1 = !sharedVisible
            ? q.Select(u => new UserWithShared { User = u, Shared = false })
            : excludeShared
            ? q.Where(u =>
                    !filesDbContext.Security.Any(s =>
                        s.TenantId == tenantId &&
                        s.EntryId == entryId &&
                        s.EntryType == entry.FileEntryType &&
                        s.Subject == u.Id) &&
                    !parentUserIds.Contains(u.Id))
                .Select(u => new UserWithShared { User = u, Shared = false })
            : includeShared
            ? q.Where(u =>
                    filesDbContext.Security.Any(s =>
                        s.TenantId == tenantId &&
                        s.EntryId == entryId &&
                        s.EntryType == entry.FileEntryType &&
                        s.Subject == u.Id) ||
                    parentUserIds.Contains(u.Id))
                .Select(u => new UserWithShared { User = u, Shared = true })
            : q.GroupJoin(
                    filesDbContext.Security,
                    user => new
                    {
                        TenantId = tenantId,
                        Subject = user.Id,
                        EntryId = entryId,
                        EntryType = entry.FileEntryType
                    },
                    security => new
                    {
                        security.TenantId,
                        security.Subject,
                        security.EntryId,
                        security.EntryType
                    },
                    (user, grouping) => new { user, grouping }
                )
                .SelectMany(
                    x => x.grouping.DefaultIfEmpty(),
                    (x, s) => new { x.user, s }
                )
                .Select(x => new UserWithShared
                {
                    User = x.user,
                    Shared = x.s != null || parentUserIds.Contains(x.user.Id)
                });

        if (area == Area.All && !includeStrangers)
        {
            q1 = q1.GroupJoin(filesDbContext.UserRelations,
                    us => new
                    {
                        TenantId = tenantId,
                        SourceUserId = _authContext.CurrentAccount.ID,
                        TargetUserId = us.User.Id
                    },
                    ur => new
                    {
                        ur.TenantId,
                        ur.SourceUserId,
                        ur.TargetUserId
                    },
                    (us, ur) => new { us, ur })
                .SelectMany(
                    x => x.ur.DefaultIfEmpty(),
                    (x, ur) => new { x.us, ur })
                .GroupJoin(filesDbContext.UserGroup,
                    x => new
                    {
                        TenantId = tenantId,
                        Userid = x.us.User.Id,
                        UserGroupId = Constants.GroupGuest.ID,
                        RefType = UserGroupRefType.Contains,
                        Removed = false
                    },
                    ug => new
                    {
                        ug.TenantId,
                        ug.Userid,
                        ug.UserGroupId,
                        ug.RefType,
                        ug.Removed
                    },
                    (x, ug) => new { x.us, x.ur, ug })
                .SelectMany(
                    x => x.ug.DefaultIfEmpty(),
                    (x, ug) => new { x.us, x.ur, ug })
                .Where(x =>
                    x.ug == null ||
                    x.us.Shared ||
                    (x.ur != null && x.ug != null))
                .Select(x => x.us);
        }

        q1 = q1
            .OrderBy(u => (u.User.ActivationStatus & EmployeeActivationStatus.Activated) == EmployeeActivationStatus.Activated
                ? 0
                : u.User.ActivationStatus == EmployeeActivationStatus.Pending
                    ? 2
                    : 1)
            .ThenBy(u => u.User.ActivationStatus == EmployeeActivationStatus.Pending ? u.User.Email : u.User.FirstName);

        return q1;
    }

    /// <summary>
    /// Keeps the users the caller already works with: the owners and the members of the rooms it is in, directly or
    /// through a group, the members of the groups added to those rooms, the accounts it is related to, and the accounts
    /// in the access list of the entry as the caller sees it (<paramref name="knownFromShares"/>: the records on the
    /// entry and its parent folders without the Restrict ones, empty unless the caller may see that list). The records
    /// on the entry are never read here on their own: a caller that may only read the entry would learn whom else it is
    /// shared with. The owner of a room has no record of its own - it is the author of the room folder - so it is read
    /// from there. Restricted access is no membership - neither a Restrict record of its own, nor one that takes a
    /// member of a group out of a room the group is in, nor one in the access list of the entry, which any member of a
    /// room sees - and room templates are not rooms. A room in the archive stays a room of its members: they still
    /// open it there and see each other in its access list, so its owner and members remain known to them.
    /// Rooms on third-party storage are not taken into account: their records carry no internal folder id
    /// to check the room type by.
    /// </summary>
    /// <remarks>
    /// The known users are collected first, as one deduplicated set, and the users are joined to it, so the cost
    /// follows the number of known users rather than the size of the portal - the count has no page limit to stop
    /// at. Every branch selects <c>core_user.id</c> itself: the user ids of the other tables have different column
    /// types, which a set operation does not accept. The caller's subjects come in as a list of values, so its rooms
    /// are found through the subject index: with the caller's groups looked up in a subquery, or with the sets
    /// written as correlated <c>Any</c> calls, every room of the portal was scanned.
    /// <para>
    /// Not precompiled on purpose: the set of known users has a fixed shape, but it is joined into the query of
    /// <c>GetUsersWithSharedQuery</c>, which is built per call from the request filters (area, types, inviter, text,
    /// shared) and has no compiled form to join it to. Read on its own it would come back as a list of ids for an
    /// <c>IN</c>, as long as the caller's rooms are populous.
    /// </para>
    /// <para>
    /// The set is evaluated once for the count and once for the page, and the caller's rooms are read by three of
    /// its branches, so the cost follows the members of the caller's rooms: for a caller in 200 rooms of 500 members
    /// that is about 100 000 access records to deduplicate per statement.
    /// </para>
    /// </remarks>
    private static IQueryable<User> FilterByKnownTo(
        IQueryable<User> q,
        int tenantId,
        Guid currentUserId,
        IReadOnlyCollection<Guid> knownToSubjects,
        IEnumerable<Guid> knownFromShares,
        FilesDbContext filesDbContext)
    {
        var roomTypes = DocSpaceHelper.RoomTypes;
        var users = filesDbContext.Users.Where(u => u.TenantId == tenantId);

        // A Restrict record is no membership, and a room the caller is restricted from personally is hidden from it
        // even when one of its groups has access (the same rule as the room listing in FolderDao). Room templates
        // keep a room type but live under the RoomTemplates root: access to one only allows to create rooms from it.
        var callerRooms =
            from mine in filesDbContext.Security
            join folder in filesDbContext.Folders on mine.InternalEntryId equals folder.Id
            join parent in filesDbContext.Folders on folder.ParentId equals parent.Id
            where mine.TenantId == tenantId &&
                  mine.EntryType == FileEntryType.Folder &&
                  mine.Share != Security.FileShare.Restrict &&
                  knownToSubjects.Contains(mine.Subject) &&
                  folder.TenantId == tenantId &&
                  roomTypes.Contains(folder.FolderType) &&
                  parent.FolderType != FolderType.RoomTemplates &&
                  !filesDbContext.Security.Any(r =>
                      r.TenantId == tenantId &&
                      r.EntryId == mine.EntryId &&
                      r.EntryType == FileEntryType.Folder &&
                      r.Subject == currentUserId &&
                      r.Share == Security.FileShare.Restrict)
            select new { mine.TenantId, mine.EntryId, mine.EntryType, folder.CreateBy };

        var roomSubjects =
            from room in callerRooms
            join other in filesDbContext.Security
                on new { room.TenantId, room.EntryId, room.EntryType } equals new { other.TenantId, other.EntryId, other.EntryType }
            where other.Share != Security.FileShare.Restrict
            select other;

        var roomOwners =
            from room in callerRooms
            join u in users on room.CreateBy equals u.Id
            select u.Id;

        var roomUsers =
            from other in roomSubjects
            join u in users on other.Subject equals u.Id
            where other.SubjectType == SubjectType.User
            select u.Id;

        var roomGroups = roomSubjects
            .Where(s => s.SubjectType == SubjectType.Group)
            .Select(s => new { s.EntryId, GroupId = s.Subject })
            .Distinct();

        // Only Contains rows are membership: the manager of a group has a row of its own, which is no membership.
        // A member restricted from the room personally is no member of that room, although its group has access -
        // the same rule as for the caller above - so the members are taken per room, and the Restrict check is a
        // primary-key lookup per member.
        var roomGroupMembers =
            from roomGroup in roomGroups
            join ug in filesDbContext.UserGroup on roomGroup.GroupId equals ug.UserGroupId
            join u in users on ug.Userid equals u.Id
            where ug.TenantId == tenantId && !ug.Removed && ug.RefType == UserGroupRefType.Contains &&
                  !filesDbContext.Security.Any(r =>
                      r.TenantId == tenantId &&
                      r.EntryId == roomGroup.EntryId &&
                      r.EntryType == FileEntryType.Folder &&
                      r.Subject == ug.Userid &&
                      r.Share == Security.FileShare.Restrict)
            select u.Id;

        var relatedUsers = users
            .Where(u => filesDbContext.UserRelations
                .Where(r => r.TenantId == tenantId && r.SourceUserId == currentUserId)
                .Select(r => r.TargetUserId)
                .Contains(u.Id))
            .Select(u => u.Id);

        var parentUsers = users
            .Where(u => knownFromShares.Contains(u.Id))
            .Select(u => u.Id);

        var knownUsers = roomUsers
            .Union(roomOwners)
            .Union(roomGroupMembers)
            .Union(relatedUsers)
            .Union(parentUsers);

        return q.Join(knownUsers, u => u.Id, id => id, (u, _) => u);
    }

    internal async IAsyncEnumerable<FileShareRecord<T>> InternalGetPureShareRecordsAsync(FileEntry<T> entry)
    {
        var files = new List<string>();
        var folders = new List<string>();

        await SelectFilesAndFoldersForShareAsync(entry, files, folders, null);

        await foreach (var r in GetPureShareRecordsDbAsync(files, folders))
        {
            yield return r;
        }
    }

    private async IAsyncEnumerable<FileShareRecord<T>> GetPureShareRecordsDbAsync(IEnumerable<string> files, IEnumerable<string> folders)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();
        var q = filesDbContext.PureShareRecordsDbAsync(tenantId, files, folders);

        await foreach (var e in q)
        {
            yield return await ToFileShareRecordAsync(e);
        }
    }

    public async Task RemoveBySubjectAsync(Guid subject, bool withoutOwner)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        if (withoutOwner)
        {
            await filesDbContext.RemoveBySubjectWithoutOwnerAsync(tenantId, subject);
        }
        else
        {
            await filesDbContext.RemoveBySubjectAsync(tenantId, subject);
        }

        await filesDbContext.SaveChangesAsync();
    }

    public async Task<int> UpdateShareByFolderTypesAsync(Guid subject, IEnumerable<FolderType> folderTypes, FileShare share)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        return await filesDbContext.UpdateShareByFolderTypesAsync(tenantId, subject, folderTypes, share);
    }

    public async IAsyncEnumerable<FileShareRecord<T>> GetPureSharesAsync(FileEntry<T> entry, IEnumerable<Guid> subjects)
    {
        if (subjects == null || !subjects.Any())
        {
            yield break;
        }

        var (entryId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);
        var tenantId = _tenantManager.GetCurrentTenantId();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        await foreach (var security in filesDbContext.EntrySharesBySubjectsAsync(tenantId, entryId, entry.FileEntryType, subjects))
        {
            yield return await ToFileShareRecordAsync(security);
        }
    }

    internal async Task SelectFilesAndFoldersForShareAsync(FileEntry<T> entry, ICollection<string> files, ICollection<string> folders, ICollection<int> foldersInt)
    {
        T folderId;
        if (entry.FileEntryType == FileEntryType.File)
        {
            var (fileId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);
            folderId = ((File<T>)entry).ParentId;
            if (!files.Contains(fileId))
            {
                files.Add(fileId);
            }
        }
        else
        {
            folderId = entry.Id;
        }

        if (foldersInt != null && int.TryParse(folderId.ToString(), out var folderIdInt) && !foldersInt.Contains(folderIdInt))
        {
            foldersInt.Add(folderIdInt);
        }

        var (mappedId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(folderId);
        folders?.Add(mappedId);
    }

    internal IQueryable<DbFilesSecurity> GetQuery(FilesDbContext filesDbContext, Expression<Func<DbFilesSecurity, bool>> where = null)
    {
        var q = Query(filesDbContext.Security);
        q = q?.Where(where);
        return q;
    }

    private async Task<FileShareRecord<T>> ToFileShareRecordAsync(DbFilesSecurity r)
    {
        var result = mapper.MapDbFilesSecurityToDbFilesSecurity<T>(r);
        var (entryId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(result.EntryId);
        result.EntryId = (T)Convert.ChangeType(entryId, typeof(T));
        return result;
    }

    protected FileShareRecord<T> ToFileShareRecord(SecurityTreeRecord r)
    {
        var result = mapper.MapSecurityTreeRecordToFileShareRecord<T>(r);

        if (r.FolderId != 0)
        {
            result.ParentId = (T)Convert.ChangeType(r.FolderId, typeof(T));
        }

        return result;
    }

    private async Task<IQueryable<DbFilesSecurity>> GetPureSharesQuery(int tenantId, FileEntry<T> entry, ShareFilterType filterType, FilesDbContext filesDbContext)
    {
        var (entryId, _) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.Id);
        var (_, entryParentId) = await daoFactory.GetMapping<T>().MappingIdAsync(entry.ParentId);

        var q = filesDbContext.Security
            .Where(s => s.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) && s.EntryId == entryId && s.EntryType == Microsoft.EntityFrameworkCore.EF.Constant(entry.FileEntryType));

        if (filterType is ShareFilterType.User or ShareFilterType.Group or ShareFilterType.UserOrGroup)
        {
            var candidates = filesDbContext.Security
                .Where(s => s.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) && s.EntryId == entryId && s.EntryType == Microsoft.EntityFrameworkCore.EF.Constant(entry.FileEntryType) ||
                            !filesDbContext.Security.Any(f => f.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) && f.EntryId == entryId && f.EntryType == Microsoft.EntityFrameworkCore.EF.Constant(entry.FileEntryType) && f.Subject == s.Subject) &&
                            s.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) &&
                            s.EntryType == FileEntryType.Folder &&
                            filesDbContext.Tree.Where(r =>
                                    r.FolderId == Microsoft.EntityFrameworkCore.EF.Constant(entryParentId) &&
                                    filesDbContext.Folders.Any(f =>
                                        f.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) &&
                                        f.Id == r.ParentId &&
                                        f.FolderType != FolderType.AiAgents && f.FolderType != FolderType.AiHub && f.FolderType != FolderType.VirtualRooms && f.FolderType != FolderType.USER) &&
                                    filesDbContext.Security.Any(b => b.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) && b.InternalEntryId == r.ParentId && b.EntryType == FileEntryType.Folder))
                                .OrderBy(r => r.Level)
                                .Select(r => r.ParentId)
                                .Contains(s.InternalEntryId));

            // Not precompiled on purpose: the shape depends on filterType, and on MySQL the query goes through
            // FromSqlRaw. One record per subject: the entry's own one, or that of the ancestor with the highest
            // InternalEntryId (a subject with a record of its own on the entry has no other candidate).
            if (filesDbContext.Database.IsNpgsql())
            {
                // The FromSqlRaw round trip does not work on PostgreSQL: ToQueryString leaves the parameters as
                // comments, and @entryId reached the server unbound ("column entryid does not exist"). Nor can the
                // GroupBy below be composed further there ("EmptyProjectionMember"), so the same record is picked by
                // NOT EXISTS. The candidates appear twice in that SQL, once inside the NOT EXISTS; how PostgreSQL plans
                // it for an entry with many shares has not been measured.
                q = candidates.Where(s => !candidates.Any(o => o.Subject == s.Subject && o.InternalEntryId > s.InternalEntryId));
            }
            else
            {
                var q1 = candidates
                    .GroupBy(s => s.Subject)
                    .Select(s => s.OrderBy(r=> r.InternalEntryId).LastOrDefault());

                q = filesDbContext.Security.FromSqlRaw(q1.ToQueryString());
            }
        }

        q = filterType switch
        {
            ShareFilterType.UserOrGroup => q.Where(s => s.SubjectType == SubjectType.User || s.SubjectType == SubjectType.Group),
            ShareFilterType.InvitationLink => q.Where(s => s.SubjectType == SubjectType.InvitationLink),
            ShareFilterType.ExternalLink => q.Where(s => s.SubjectType == SubjectType.ExternalLink || s.SubjectType == SubjectType.PrimaryExternalLink),
            ShareFilterType.AdditionalExternalLink => q.Where(s => s.SubjectType == SubjectType.ExternalLink),
            ShareFilterType.PrimaryExternalLink => q.Where(s => s.SubjectType == SubjectType.PrimaryExternalLink),
            ShareFilterType.Link => q.Where(s => s.SubjectType == SubjectType.InvitationLink || s.SubjectType == SubjectType.ExternalLink || s.SubjectType == SubjectType.PrimaryExternalLink),
            ShareFilterType.Group => q.Where(s => s.SubjectType == SubjectType.Group),
            ShareFilterType.User => q.Where(s => s.SubjectType == SubjectType.User),
            _ => q
        };

        return q;
    }
}

[Scope(typeof(ISecurityDao<int>))]
internal class SecurityDao(
    IDaoFactory daoFactory,
    UserManager userManager,
        IDbContextFactory<FilesDbContext> dbContextFactory,
        TenantManager tenantManager,
        TenantUtil tenantUtil,
        SetupInfo setupInfo,
        MaxTotalSizeStatistic maxTotalSizeStatistic,
        SettingsManager settingsManager,
        AuthContext authContext,
        IServiceProvider serviceProvider,
        SecurityTreeRecordMapper mapper,
        IDistributedLockProvider distributedLockProvider)
    : SecurityBaseDao<int>(daoFactory, userManager, dbContextFactory, tenantManager, tenantUtil, setupInfo, maxTotalSizeStatistic, settingsManager, authContext, serviceProvider, mapper, distributedLockProvider), ISecurityDao<int>
{
    public async Task SetFolderShareFlagsAsync(IReadOnlyCollection<Folder<int>> folders)
    {
        if (folders.Count == 0)
        {
            return;
        }

        var tenantId = _tenantManager.GetCurrentTenantId();
        var folderIds = folders.Select(f => f.Id).Distinct().ToList();

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        var shares = new Dictionary<int, List<UserShareInfo>>();

        await foreach (var share in filesDbContext.FolderShareInfosAsync(tenantId, folderIds))
        {
            if (!shares.TryGetValue(share.FolderId, out var ofFolder))
            {
                ofFolder = [];
                shares[share.FolderId] = ofFolder;
            }

            ofFolder.Add(share);
        }

        foreach (var folder in folders)
        {
            folder.SetShareFlags(shares.TryGetValue(folder.Id, out var ofFolder) ? ofFolder : []);
        }
    }

    public async Task<IEnumerable<FileShareRecord<int>>> GetSharesAsync(FileEntry<int> entry, HashSet<Guid> subjects = null, bool includeAiProjectAccess = false)
    {
        if (entry == null)
        {
            return [];
        }

        var files = new List<string>();
        var foldersInt = new List<int>();

        await SelectFilesAndFoldersForShareAsync(entry, files, null, foldersInt);

        await using var filesDbContext = await _dbContextFactory.CreateDbContextAsync();

        if (!includeAiProjectAccess && foldersInt.Count == 1 && files.Count <= 1)
        {
            // one folder and at most one file, which is what one entry gives: the compiled queries take them as
            // values, so the statement keeps one text for every entry
            var tenantId = _tenantManager.GetCurrentTenantId();
            var folderId = foldersInt[0];
            var bySubjects = subjects is { Count: > 0 };

            var rows = files.Count == 0
                ? bySubjects
                    ? filesDbContext.FolderShareTreeBySubjectsAsync(tenantId, folderId, subjects)
                    : filesDbContext.FolderShareTreeAsync(tenantId, folderId)
                : bySubjects
                    ? filesDbContext.FileShareTreeBySubjectsAsync(tenantId, folderId, files[0], subjects)
                    : filesDbContext.FileShareTreeAsync(tenantId, folderId, files[0]);

            return await rows
                .Select(ToFileShareRecord)
                .OrderBy(r => r.Level)
                .ThenByDescending(r => r.Share, new FileShareRecord<int>.ShareComparer(entry.RootFolderType))
                .ToListAsync();
        }

        // Not precompiled on purpose: the access through an AI project is a third source next to the two above,
        // read only for entries of the AI rooms section; with it the variants would double.
        var q = Query(filesDbContext.Security)
            .Join(filesDbContext.Tree, r => r.InternalEntryId, a => a.ParentId,
                (s, t) => new SecurityTreeRecord
                {
                    TenantId = s.TenantId,
                    EntryId = s.EntryId,
                    EntryType = s.EntryType,
                    SubjectType = s.SubjectType,
                    Subject = s.Subject,
                    Owner = s.Owner,
                    Share = s.Share,
                    TimeStamp = s.TimeStamp,
                    Options = s.Options,
                    FolderId = t.FolderId,
                    ParentId = t.ParentId,
                    Level = t.Level
                })
            .Where(r => foldersInt.Contains(r.FolderId) && r.EntryType == FileEntryType.Folder);

        if (files.Count > 0)
        {
            var q1 = GetQuery(filesDbContext, r => files.Contains(r.EntryId) && r.EntryType == FileEntryType.File)
                .Select(s => new SecurityTreeRecord
                {
                    TenantId = s.TenantId,
                    EntryId = s.EntryId,
                    EntryType = s.EntryType,
                    SubjectType = s.SubjectType,
                    Subject = s.Subject,
                    Owner = s.Owner,
                    Share = s.Share,
                    TimeStamp = s.TimeStamp,
                    Options = s.Options,
                    FolderId = 0,
                    ParentId = 0,
                    Level = -1
                });

            q = q.Concat(q1);
        }

        if (includeAiProjectAccess)
        {
            q = q.Concat(GetAiProjectAccessQuery(filesDbContext, foldersInt, subjects));
        }

        if (subjects is { Count: > 0 })
        {
            q = q.Where(r => subjects.Contains(r.Subject));
        }

        var records = q.AsAsyncEnumerable()
            .Select(ToFileShareRecord)
            .OrderBy(r => r.Level)
            .ThenByDescending(r => r.Share, new FileShareRecord<int>.ShareComparer(entry.RootFolderType));

        return await records.ToListAsync();
    }

    private IQueryable<SecurityTreeRecord> GetAiProjectAccessQuery(FilesDbContext filesDbContext, List<int> foldersInt, HashSet<Guid> subjects)
    {
        var tenantId = _tenantManager.GetCurrentTenantId();
        var anySubject = subjects is not { Count: > 0 };

        return filesDbContext.AiProjectRooms
            .Where(apr => apr.TenantId == tenantId && foldersInt.Contains(apr.RoomId))
            .Join(filesDbContext.Security,
                apr => new { apr.TenantId, EntryId = apr.ProjectId },
                s => new { s.TenantId, EntryId = s.InternalEntryId },
                (apr, s) => new { apr, s })
            .Where(x => x.s.EntryType == FileEntryType.Folder &&
                        (x.s.SubjectType == SubjectType.User || x.s.SubjectType == SubjectType.Group) &&
                        (anySubject || subjects.Contains(x.s.Subject)))
            .Select(x => new SecurityTreeRecord
            {
                TenantId = x.s.TenantId,
                EntryId = x.apr.RoomId.ToString(),
                EntryType = FileEntryType.Folder,
                SubjectType = SubjectType.AiProject,
                Subject = x.s.Subject,
                Owner = x.s.Owner,
                Share = FileShare.Read,
                TimeStamp = x.s.TimeStamp,
                Options = x.s.Options,
                FolderId = x.apr.RoomId,
                ParentId = x.apr.RoomId,
                Level = 0
            });
    }
}

[Scope(typeof(ISecurityDao<string>))]
internal class ThirdPartySecurityDao(
    IDaoFactory daoFactory,
    UserManager userManager,
        IDbContextFactory<FilesDbContext> dbContextFactory,
        TenantManager tenantManager,
        TenantUtil tenantUtil,
        SetupInfo setupInfo,
        MaxTotalSizeStatistic maxTotalSizeStatistic,
        SettingsManager settingsManager,
        AuthContext authContext,
        IServiceProvider serviceProvider,
        SecurityTreeRecordMapper mapper,
        SelectorFactory selectorFactory,
        IDistributedLockProvider distributedLockProvider)
    : SecurityBaseDao<string>(daoFactory, userManager, dbContextFactory, tenantManager, tenantUtil, setupInfo, maxTotalSizeStatistic, settingsManager, authContext, serviceProvider, mapper, distributedLockProvider), ISecurityDao<string>
{
    public Task SetFolderShareFlagsAsync(IReadOnlyCollection<Folder<string>> folders)
    {
        return Task.CompletedTask;
    }

    public async Task<IEnumerable<FileShareRecord<string>>> GetSharesAsync(FileEntry<string> entry, HashSet<Guid> subjects = null, bool includeAiProjectAccess = false)
    {
        var result = new List<FileShareRecord<string>>();

        var folders = new List<FileEntry<string>>();
        if (entry is Folder<string> entryFolder)
        {
            folders.Add(entryFolder);
        }

        if (entry is File<string> file)
        {
            await GetFoldersForShareAsync(file.ParentId, folders);

            var pureShareRecords = GetPureShareRecordsAsync(entry);
            await foreach (var pureShareRecord in pureShareRecords)
            {
                if (pureShareRecord == null)
                {
                    continue;
                }

                pureShareRecord.Level = -1;
                result.Add(pureShareRecord);
            }
        }

        result.AddRange(await GetShareForFoldersAsync(folders).ToListAsync());

        if (subjects != null && subjects.Any())
        {
            result = result.Where(r => subjects.Contains(r.Subject)).ToList();
        }

        return result;
    }

    private async ValueTask GetFoldersForShareAsync(string folderId, List<FileEntry<string>> folders)
    {
        var selector = selectorFactory.GetSelector(folderId);
        var folderDao = selector.GetFolderDao(folderId);
        if (folderDao == null)
        {
            return;
        }

        var folder = await folderDao.GetFolderAsync(selector.ConvertId(folderId));

        if (folder != null)
        {
            folders.Add(folder);
        }
    }

    private async IAsyncEnumerable<FileShareRecord<string>> GetShareForFoldersAsync(IEnumerable<FileEntry<string>> folders)
    {
        foreach (var folder in folders)
        {
            var selector = selectorFactory.GetSelector(folder.Id);
            var folderDao = selector.GetFolderDao(folder.Id);
            if (folderDao == null)
            {
                continue;
            }

            var parentFolders = await folderDao.GetParentFoldersAsync(selector.ConvertId(folder.Id)).ToListAsync();
            if (parentFolders.Count == 0)
            {
                continue;
            }

            parentFolders.Reverse();
            var pureShareRecords = await GetPureShareRecordsAsync(parentFolders).ToListAsync();

            foreach (var pureShareRecord in pureShareRecords)
            {
                if (pureShareRecord == null)
                {
                    continue;
                }

                var f = _serviceProvider.GetService<Folder<string>>();
                f.Id = pureShareRecord.EntryId;

                pureShareRecord.Level = parentFolders.IndexOf(f);
                pureShareRecord.EntryId = folder.Id;
                yield return pureShareRecord;
            }
        }
    }
}
public class SecurityTreeRecord
{
    public int TenantId { get; set; }
    public string EntryId { get; set; }
    public FileEntryType EntryType { get; init; }
    public SubjectType SubjectType { get; set; }
    public Guid Subject { get; init; }
    public Guid Owner { get; set; }
    public FileShare Share { get; set; }
    public DateTime TimeStamp { get; set; }
    public FileShareOptions Options { get; init; }
    public int FolderId { get; init; }
    public int ParentId { get; set; }
    public int Level { get; set; }
}

[Scope]
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.None, PropertyNameMappingStrategy = PropertyNameMappingStrategy.CaseInsensitive)]
public partial class SecurityTreeRecordMapper(FilesMappingAction filesMappingAction)
{
    private partial FileShareRecord<string> MapToThirdParty(SecurityTreeRecord source);
    private partial FileShareRecord<int> MapToInternal(SecurityTreeRecord source);

    public FileShareRecord<T> MapSecurityTreeRecordToFileShareRecord<T>(SecurityTreeRecord securityTreeRecord)
    {
        if (typeof(T) == typeof(int))
        {
            return (FileShareRecord<T>)Convert.ChangeType(MapToInternal(securityTreeRecord), typeof(FileShareRecord<T>));
        }

        if (typeof(T) == typeof(string))
        {
            return (FileShareRecord<T>)Convert.ChangeType(MapToThirdParty(securityTreeRecord), typeof(FileShareRecord<T>));
        }

        return null;
    }

    private partial FileShareRecord<string> MapToThirdParty(DbFilesSecurity source);
    public partial FileShareRecord<int> MapToInternal(DbFilesSecurity source);

    public FileShareRecord<T> MapDbFilesSecurityToDbFilesSecurity<T>(DbFilesSecurity filesSecurity)
    {
        if (typeof(T) == typeof(int))
        {
            return (FileShareRecord<T>)Convert.ChangeType(MapToInternal(filesSecurity), typeof(FileShareRecord<T>));
        }

        if (typeof(T) == typeof(string))
        {
            return (FileShareRecord<T>)Convert.ChangeType(MapToThirdParty(filesSecurity), typeof(FileShareRecord<T>));
        }
        return null;
    }

    [MapValue(nameof(DbFilesSecurity.TimeStamp), Use = nameof(GetForSecurity))]
    private partial DbFilesSecurity MapFromThirdParty(FileShareRecord<string> source);

    [MapValue(nameof(DbFilesSecurity.TimeStamp), Use = nameof(GetForSecurity))]
    private partial DbFilesSecurity MapFromInternal(FileShareRecord<int> source);


    public DbFilesSecurity MapFileShareRecordToDbFilesSecurity<T>(FileShareRecord<T> fileShareRecord)
    {
        if (fileShareRecord is FileShareRecord<int> internalFileShareRecord)
        {
            return MapFileShareRecordInternalToDbFilesSecurity(internalFileShareRecord);
        }

        if (fileShareRecord is FileShareRecord<string> thirdPartyFileShareRecord)
        {
            return MapFileShareRecordThirdPartyToDbFilesSecurity(thirdPartyFileShareRecord);
        }

        return null;
    }

    [UserMapping(Default = true)]
    private DbFilesSecurity MapFileShareRecordInternalToDbFilesSecurity(FileShareRecord<int> fileShareRecord)
    {
        var result = MapFromInternal(fileShareRecord);
        filesMappingAction.Process(fileShareRecord, result);
        return result;
    }

    [UserMapping(Default = true)]
    private DbFilesSecurity MapFileShareRecordThirdPartyToDbFilesSecurity(FileShareRecord<string> fileShareRecord)
    {
        var result = MapFromThirdParty(fileShareRecord);
        filesMappingAction.Process(fileShareRecord, result);
        return result;
    }

    private static DateTime GetForSecurity()
    {
        return DateTime.UtcNow;
    }
}

public class SecurityUserRecord
{
    public DbFilesSecurity Security { get; init; }
    public User User { get; init; }
}

public class SecurityOrderRecord
{
    public DbFilesSecurity Security { get; init; }
    public int Order { get; init; }
    public string Name { get; init; }
}

public class UserInfoWithShared
{
    public UserInfo UserInfo { get; init; }
    public bool Shared { get; init; }
}

public class GroupInfoWithShared
{
    public GroupInfo GroupInfo { get; init; }
    public bool Shared { get; init; }
}

public class UserWithShared
{
    public User User { get; init; }
    public bool Shared { get; init; }
}

public class GroupWithShared
{
    public DbGroup Group { get; init; }
    public bool Shared { get; init; }
}
