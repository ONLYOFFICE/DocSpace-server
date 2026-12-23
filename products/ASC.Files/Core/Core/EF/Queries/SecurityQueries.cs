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

namespace ASC.Files.Core.EF;

public partial class FilesDbContext
{
    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesSecurity> ForDeleteShareRecordsAsync(int tenantId, FileEntryType entryType, Guid subject, string entryId)
    {
        return SecurityQueries.ForDeleteShareRecordsAsync(this, tenantId, entryType, subject, entryId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> FolderIdsAsync(int entryId)
    {
        return SecurityQueries.FolderIdsAsync(this, entryId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<FolderShareInfo> FolderShareInfosAsync(int tenantId, IEnumerable<int> folderIds)
    {
        return SecurityQueries.FolderShareInfosAsync(this, tenantId, folderIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<int> FilesIdsAsync(int tenantId, IEnumerable<int> folders)
    {
        return SecurityQueries.FilesIdsAsync(this, tenantId, folders);
    }

    [PreCompileQuery]
    public Task<int> DeleteForSetShareAsync(int tenantId, Guid subject, IEnumerable<int> internalEntryIds, IEnumerable<string> thirdPartyEntryIds, FileEntryType type)
    {
        return SecurityQueries.DeleteForSetShareAsync(this, tenantId, subject, internalEntryIds, thirdPartyEntryIds, type);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesSecurity> SharesAsync(int tenantId, IEnumerable<Guid> subjects, Guid ownerId)
    {
        return SecurityQueries.SharesAsync(this, tenantId, subjects, ownerId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesSecurity> LinkSharesAsync(int tenantId, IEnumerable<Guid> linkIds, IEnumerable<SubjectType> linkTypes)
    {
        return SecurityQueries.LinkSharesAsync(this, tenantId, linkIds, linkTypes);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<Guid> LinkIdsAsync(int tenantId, IEnumerable<Guid> ids, IEnumerable<SubjectType> linkTypes)
    {
        return SecurityQueries.LinkIdsAsync(this, tenantId, ids, linkTypes);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesSecurity> PureShareRecordsDbAsync(int tenantId, IEnumerable<string> files, IEnumerable<string> folders)
    {
        return SecurityQueries.PureShareRecordsDbAsync(this, tenantId, files, folders);
    }

    [PreCompileQuery]
    public Task<int> RemoveBySubjectAsync(int tenantId, Guid subject)
    {
        return SecurityQueries.RemoveBySubjectAsync(this, tenantId, subject);
    }

    [PreCompileQuery]
    public Task<int> RemoveBySubjectWithoutOwnerAsync(int tenantId, Guid subject)
    {
        return SecurityQueries.RemoveBySubjectWithoutOwnerAsync(this, tenantId, subject);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbFilesSecurity> EntrySharesBySubjectsAsync(int tenantId, string entryId, FileEntryType entryType, IEnumerable<Guid> subjects)
    {
        return SecurityQueries.EntrySharesBySubjectsAsync(this, tenantId, entryId, entryType, subjects);
    }

    [PreCompileQuery]
    public Task<int> RemoveSecuritiesAsync(int tenantId, Guid subject, Guid owner, SubjectType subjectType)
    {
        return SecurityQueries.RemoveSecuritiesAsync(this, tenantId, subject, owner, subjectType);
    }

    [PreCompileQuery]
    public Task<int> UpdateShareByFolderTypesAsync(int tenantId, Guid subject, IEnumerable<FolderType> folderTypes, FileShare share)
    {
        return SecurityQueries.UpdateShareByFolderTypesAsync(this, tenantId, subject, folderTypes, share);
    }

    /// <summary>
    /// The access records that reach a folder: its own and those of every folder above it, each with the tree level
    /// between the folder and the one the record is set on (<see cref="SecurityTreeRecord.Level"/>).
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<SecurityTreeRecord> FolderShareTreeAsync(int tenantId, int folderId)
    {
        return SecurityQueries.FolderShareTreeAsync(this, tenantId, folderId);
    }

    /// <summary>
    /// <see cref="FolderShareTreeAsync"/> for the given subjects only.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<SecurityTreeRecord> FolderShareTreeBySubjectsAsync(int tenantId, int folderId, IEnumerable<Guid> subjects)
    {
        return SecurityQueries.FolderShareTreeBySubjectsAsync(this, tenantId, folderId, subjects);
    }

    /// <summary>
    /// The access records that reach a file: those of its folder and of every folder above it
    /// (<see cref="FolderShareTreeAsync"/>), then the file's own, with the level -1.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<SecurityTreeRecord> FileShareTreeAsync(int tenantId, int folderId, string fileId)
    {
        return SecurityQueries.FileShareTreeAsync(this, tenantId, folderId, fileId);
    }

    /// <summary>
    /// <see cref="FileShareTreeAsync"/> for the given subjects only.
    /// </summary>
    [PreCompileQuery]
    public IAsyncEnumerable<SecurityTreeRecord> FileShareTreeBySubjectsAsync(int tenantId, int folderId, string fileId, IEnumerable<Guid> subjects)
    {
        return SecurityQueries.FileShareTreeBySubjectsAsync(this, tenantId, folderId, fileId, subjects);
    }

    /// <summary>The share records of the entry itself.</summary>
    // Not precompiled on purpose: the caller composes its filter, order and page on top of it.
    public IQueryable<DbFilesSecurity> SharesOfEntry(int tenantId, string entryId, FileEntryType entryType)
    {
        return Security.Where(s =>
            s.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) &&
            s.EntryId == entryId &&
            s.EntryType == Microsoft.EntityFrameworkCore.EF.Constant(entryType));
    }

    /// <summary>
    /// The share records of the entry and, for a subject without one, the record of the folder above it with the
    /// greatest id. The folders are those of the parent's chain, the sections themselves left out.
    /// </summary>
    // Not precompiled on purpose: the caller composes its filter, order and page on top of it.
    // The two kinds of records are two statements of a union, not one condition with OR: no index answers the OR, and
    // the database read every share record of the portal for it.
    public IQueryable<DbFilesSecurity> SharesWithInherited(int tenantId, string entryId, FileEntryType entryType, int parentId)
    {
        var folders = Tree
            .Where(r => r.FolderId == Microsoft.EntityFrameworkCore.EF.Constant(parentId) &&
                        Folders.Any(f =>
                            f.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) &&
                            f.Id == r.ParentId &&
                            f.FolderType != FolderType.AiAgents && f.FolderType != FolderType.AiHub && f.FolderType != FolderType.VirtualRooms && f.FolderType != FolderType.USER))
            .Select(r => r.ParentId);

        var candidates = Security
            .Where(s => s.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) &&
                        s.EntryType == FileEntryType.Folder &&
                        folders.Contains(s.InternalEntryId))
            .Where(s => !Security.Any(d =>
                d.TenantId == Microsoft.EntityFrameworkCore.EF.Constant(tenantId) &&
                d.EntryId == entryId &&
                d.EntryType == Microsoft.EntityFrameworkCore.EF.Constant(entryType) &&
                d.Subject == s.Subject));

        var greatest = candidates
            .GroupBy(s => s.Subject)
            .Select(g => new { Subject = g.Key, InternalEntryId = g.Max(s => s.InternalEntryId) });

        var inherited = candidates.Join(greatest, s => new { s.Subject, s.InternalEntryId }, g => new { g.Subject, g.InternalEntryId }, (s, _) => s);

        return SharesOfEntry(tenantId, entryId, entryType).Concat(inherited);
    }
}

static file class SecurityQueries
{
    public static readonly Func<FilesDbContext, int, FileEntryType, Guid, string, IAsyncEnumerable<DbFilesSecurity>> ForDeleteShareRecordsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, FileEntryType entryType, Guid subject, string entryId) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId)
                    .Where(r => r.EntryType == entryType)
                    .Where(r => r.Subject == subject));//TODO: check entryId

    public static readonly Func<FilesDbContext, int, IAsyncEnumerable<int>> FolderIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int entryId) =>
                ctx.Tree.Where(r => r.ParentId == entryId)
                    .Select(r => r.FolderId));

    // The share records of the folders, by the condition the rows of a folder list read them with
    // (DbFolderQuery.UserShared in FolderDao): the portal, the folder as an internal entry, the entry type. Only the
    // distinct kinds are returned: the flags need no more, and a room has a record per member.
    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<FolderShareInfo>> FolderShareInfosAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> folderIds) =>
                ctx.Security.Where(x =>
                        x.TenantId == tenantId &&
                        folderIds.Contains(x.InternalEntryId) && x.EntryType == FileEntryType.Folder)
                    .Select(s => new FolderShareInfo { FolderId = s.InternalEntryId, SubjectType = s.SubjectType, Internal = s.Options.Internal })
                    .Distinct());

    public static readonly Func<FilesDbContext, int, IEnumerable<int>, IAsyncEnumerable<int>> FilesIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<int> folders) =>
                ctx.Files.Where(r => r.TenantId == tenantId && folders.Contains(r.ParentId)).Select(r => r.Id));

    public static readonly
        Func<FilesDbContext, int, Guid, IEnumerable<int>, IEnumerable<string>, FileEntryType, Task<int>> DeleteForSetShareAsync =
            Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject, IEnumerable<int> internalEntryIds, IEnumerable<string> thirdPartyEntryIds, FileEntryType type) =>
                ctx.Security
                    .Where(a => a.TenantId == tenantId &&
                                (internalEntryIds.Contains(a.InternalEntryId) || thirdPartyEntryIds.Contains(a.EntryId)) &&
                                a.EntryType == type &&
                                a.Subject == subject)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, IEnumerable<Guid>, Guid, IAsyncEnumerable<DbFilesSecurity>> SharesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<Guid> subjects, Guid ownerId) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId && subjects.Contains(r.Subject) && (ownerId == Guid.Empty || ownerId == r.Owner)));

    public static readonly Func<FilesDbContext, int, IEnumerable<Guid>, IEnumerable<SubjectType>, IAsyncEnumerable<DbFilesSecurity>> LinkSharesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<Guid> linkIds, IEnumerable<SubjectType> linkTypes) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId && linkIds.Contains(r.Subject) && linkTypes.Contains(r.SubjectType)));

    public static readonly Func<FilesDbContext, int, IEnumerable<Guid>, IEnumerable<SubjectType>, IAsyncEnumerable<Guid>> LinkIdsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<Guid> ids, IEnumerable<SubjectType> linkTypes) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId && ids.Contains(r.Subject) && linkTypes.Contains(r.SubjectType))
                    .Select(r => r.Subject)
                    .Distinct());

    public static readonly
        Func<FilesDbContext, int, IEnumerable<string>, IEnumerable<string>, IAsyncEnumerable<DbFilesSecurity>> PureShareRecordsDbAsync =
            Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, IEnumerable<string> files, IEnumerable<string> folders) =>
                ctx.Security.Where(r =>
                    (r.TenantId == tenantId && files.Contains(r.EntryId) && r.EntryType == FileEntryType.File)
                    || (r.TenantId == tenantId && folders.Contains(r.EntryId) && r.EntryType == FileEntryType.Folder)));

    public static readonly Func<FilesDbContext, int, Guid, Task<int>> RemoveBySubjectAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId
                                && (r.Subject == subject || r.Owner == subject))
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, Guid, Task<int>> RemoveBySubjectWithoutOwnerAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId && r.Subject == subject)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, string, FileEntryType, IEnumerable<Guid>, IAsyncEnumerable<DbFilesSecurity>> EntrySharesBySubjectsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, string entryId, FileEntryType entryType, IEnumerable<Guid> subjects) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId && r.EntryId == entryId && r.EntryType == entryType && subjects.Contains(r.Subject)));

    public static readonly Func<FilesDbContext, int, Guid, Guid, SubjectType, Task<int>> RemoveSecuritiesAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, Guid subject, Guid owner, SubjectType subjectType) =>
                ctx.Security
                    .Where(r =>
                        r.TenantId == tenantId &&
                        r.Subject == subject &&
                        r.Owner == owner &&
                        r.SubjectType == subjectType)
                    .ExecuteDelete());

    public static readonly Func<FilesDbContext, int, Guid, IEnumerable<FolderType>, FileShare, Task<int>>
        UpdateShareByFolderTypesAsync =
            (FilesDbContext ctx, int tenantId, Guid subject, IEnumerable<FolderType> folderTypes, FileShare share) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId && r.Subject == subject && r.EntryType == FileEntryType.Folder)
                    .Where(r => ctx.Folders.Any(f =>
                        f.Id == r.InternalEntryId && f.TenantId == tenantId && folderTypes.Contains(f.FolderType)))
                    .ExecuteUpdateAsync(f => f.SetProperty(p => p.Share, share));

    public static readonly Func<FilesDbContext, int, int, IAsyncEnumerable<SecurityTreeRecord>> FolderShareTreeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId)
                    .Join(ctx.Tree, r => r.InternalEntryId, a => a.ParentId,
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
                    .Where(r => r.FolderId == folderId && r.EntryType == FileEntryType.Folder));

    public static readonly Func<FilesDbContext, int, int, IEnumerable<Guid>, IAsyncEnumerable<SecurityTreeRecord>> FolderShareTreeBySubjectsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId, IEnumerable<Guid> subjects) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId)
                    .Join(ctx.Tree, r => r.InternalEntryId, a => a.ParentId,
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
                    .Where(r => r.FolderId == folderId && r.EntryType == FileEntryType.Folder)
                    .Where(r => subjects.Contains(r.Subject)));

    public static readonly Func<FilesDbContext, int, int, string, IAsyncEnumerable<SecurityTreeRecord>> FileShareTreeAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId, string fileId) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId)
                    .Join(ctx.Tree, r => r.InternalEntryId, a => a.ParentId,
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
                    .Where(r => r.FolderId == folderId && r.EntryType == FileEntryType.Folder)
                    .Concat(ctx.Security
                        .Where(r => r.TenantId == tenantId)
                        .Where(r => r.EntryId == fileId && r.EntryType == FileEntryType.File)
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
                        })));

    public static readonly Func<FilesDbContext, int, int, string, IEnumerable<Guid>, IAsyncEnumerable<SecurityTreeRecord>> FileShareTreeBySubjectsAsync =
        Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery(
            (FilesDbContext ctx, int tenantId, int folderId, string fileId, IEnumerable<Guid> subjects) =>
                ctx.Security
                    .Where(r => r.TenantId == tenantId)
                    .Join(ctx.Tree, r => r.InternalEntryId, a => a.ParentId,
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
                    .Where(r => r.FolderId == folderId && r.EntryType == FileEntryType.Folder)
                    .Concat(ctx.Security
                        .Where(r => r.TenantId == tenantId)
                        .Where(r => r.EntryId == fileId && r.EntryType == FileEntryType.File)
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
                        }))
                    .Where(r => subjects.Contains(r.Subject)));
}
