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

[Scope]
public class FileSecurityCommon(UserManager userManager, WebItemSecurity webItemSecurity)
{
    public async Task<bool> IsDocSpaceAdministratorAsync(Guid userId)
    {
        return await userManager.IsUserInGroupAsync(userId, Constants.GroupAdmin.ID) ||
               await webItemSecurity.IsProductAdministratorAsync(ProductEntryPoint.ID, userId);
    }
}

[Scope(typeof(IFileSecurity))]
public class FileSecurity(
    IHttpContextAccessor httpContextAccessor,
    IDaoFactory daoFactory,
    UserManager userManager,
    TenantManager tenantManager,
    AuthContext authContext,
    GlobalFolder globalFolder,
    FileSecurityCommon fileSecurityCommon,
    FileUtility fileUtility,
    StudioNotifyHelper studioNotifyHelper,
    BadgesSettingsHelper badgesSettingsHelper,
    ExternalShare externalShare,
    AuthManager authManager,
    VectorizationGlobalSettings vectorizationGlobalSettings,
    VectorizationHelper vectorizationHelper,
    AiAccessibility aiAccessibility,
    IServiceProvider serviceProvider,
    AiConfiguration aiConfiguration,
    PrivateRoomsGate privateRoomsGate,
    SubjectRecordsMemo listedRecords,
    GetRequestReads getRequestReads)
    : IFileSecurity
{
    public readonly FileShare DefaultMyShare = FileShare.Restrict;
    public readonly FileShare DefaultCommonShare = FileShare.Read;
    public readonly FileShare DefaultPrivacyShare = FileShare.Restrict;
    public readonly FileShare DefaultArchiveShare = FileShare.Restrict;
    public readonly FileShare DefaultVirtualRoomsShare = FileShare.Restrict;
    public readonly FileShare DefaultRoomTemplatesShare = FileShare.Restrict;
    public readonly FileShare DefaultAiAgentsShare = FileShare.Restrict;
    public readonly FileShare DefaultAiHubShare = FileShare.Restrict;
    public readonly FileShare DefaultFormsShare = FileShare.Restrict;
    public readonly FileShare DefaultPrivateRoomsShare = FileShare.Restrict;

    public static readonly HashSet<FileShare> PaidShares = [FileShare.RoomManager];
    private static HashSet<FileShare> DefaultFileAccess => [FileShare.Editing, FileShare.FillForms, FileShare.Review, FileShare.Comment, FileShare.Read, FileShare.None];
    private static readonly FrozenDictionary<SubjectType, HashSet<FileShare>> _defaultFileShareDictionary = new Dictionary<SubjectType, HashSet<FileShare>>
    {
        { SubjectType.ExternalLink, DefaultFileAccess },
        { SubjectType.PrimaryExternalLink, DefaultFileAccess }
    }.ToFrozenDictionary();


    private static readonly FrozenDictionary<FolderType, FrozenDictionary<SubjectType, HashSet<FileShare>>> _availableRoomFileAccesses =
        new Dictionary<FolderType, FrozenDictionary<SubjectType, HashSet<FileShare>>>
    {
        { FolderType.USER,
            new Dictionary<SubjectType, HashSet<FileShare>>
            {
                { SubjectType.User, [FileShare.ReadWrite, FileShare.Editing, FileShare.FillForms, FileShare.Review, FileShare.Comment, FileShare.Read, FileShare.Restrict, FileShare.None] },
                { SubjectType.Group, [FileShare.ReadWrite, FileShare.Editing, FileShare.FillForms, FileShare.Review, FileShare.Comment, FileShare.Read, FileShare.Restrict, FileShare.None] },
                { SubjectType.ExternalLink, DefaultFileAccess },
                { SubjectType.PrimaryExternalLink, DefaultFileAccess }
            }.ToFrozenDictionary()
        },
        { FolderType.CustomRoom, _defaultFileShareDictionary },
        { FolderType.PublicRoom, _defaultFileShareDictionary },
        { FolderType.EditingRoom, _defaultFileShareDictionary },
        { FolderType.VirtualDataRoom, _defaultFileShareDictionary },
        { FolderType.FillingFormsRoom,
            new Dictionary<SubjectType, HashSet<FileShare>>
            {
                { SubjectType.ExternalLink, [FileShare.FillForms, FileShare.None] },
                { SubjectType.PrimaryExternalLink, [FileShare.FillForms, FileShare.None] }
            }.ToFrozenDictionary()
        },
        { FolderType.AiRoom, _defaultFileShareDictionary }
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<FolderType, FrozenDictionary<SubjectType, int>> _linkCountRoomSettingsAccesses =
        new Dictionary<FolderType, FrozenDictionary<SubjectType, int>>
    {
        {
            FolderType.CustomRoom,
            new Dictionary<SubjectType, int>
            {
                { SubjectType.PrimaryExternalLink, 1 },
                { SubjectType.ExternalLink, 5 }
            }.ToFrozenDictionary()
        },
        {
            FolderType.PublicRoom,
            new Dictionary<SubjectType, int>
            {
                { SubjectType.PrimaryExternalLink, 1 },
                { SubjectType.ExternalLink, 5 }
            }.ToFrozenDictionary()
        },
        {
            FolderType.FillingFormsRoom,
            new Dictionary<SubjectType, int>
            {
                { SubjectType.PrimaryExternalLink, 1 }
            }.ToFrozenDictionary()
        }
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<FolderType, FrozenDictionary<SubjectType, int>> _linkCountRoomFileSettingsAccesses =
        new Dictionary<FolderType, FrozenDictionary<SubjectType, int>>
    {
        { FolderType.USER, new Dictionary<SubjectType, int> { { SubjectType.ExternalLink, 6 } }.ToFrozenDictionary() },
        { FolderType.CustomRoom, new Dictionary<SubjectType, int> { { SubjectType.ExternalLink, 6 } }.ToFrozenDictionary() },
        { FolderType.VirtualDataRoom, new Dictionary<SubjectType, int> { { SubjectType.ExternalLink, 6 } }.ToFrozenDictionary() },
        { FolderType.EditingRoom, new Dictionary<SubjectType, int> { { SubjectType.ExternalLink, 6 } }.ToFrozenDictionary() },
        {
            FolderType.PublicRoom,
            new Dictionary<SubjectType, int>
            {
                { SubjectType.PrimaryExternalLink, 1 },
                { SubjectType.ExternalLink, 5 }
            }.ToFrozenDictionary()
        },
        { FolderType.FillingFormsRoom, new Dictionary<SubjectType, int> { { SubjectType.PrimaryExternalLink, 1 } }.ToFrozenDictionary() },
        { FolderType.AiRoom, new Dictionary<SubjectType, int> { { SubjectType.ExternalLink, 6 } }.ToFrozenDictionary() }
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<FolderType, FrozenDictionary<SubjectType, HashSet<FileShare>>> AvailableRoomAccesses =
        new Dictionary<FolderType, FrozenDictionary<SubjectType, HashSet<FileShare>>>
        {
            { FolderType.USER, _defaultFileShareDictionary },
            {
                FolderType.CustomRoom, new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    {
                        SubjectType.User, [
                            FileShare.RoomManager, FileShare.ContentCreator, FileShare.Editing, FileShare.Review,
                            FileShare.Comment, FileShare.Read, FileShare.None
                        ]
                    },
                    {
                        SubjectType.Group, [
                            FileShare.ContentCreator, FileShare.Editing, FileShare.Review, FileShare.Comment, FileShare.Read, FileShare.None
                        ]
                    },
                    {
                        SubjectType.InvitationLink, [
                            FileShare.ContentCreator, FileShare.Editing, FileShare.Review,
                            FileShare.Comment, FileShare.Read, FileShare.None
                        ]
                    },
                    { SubjectType.ExternalLink, DefaultFileAccess },
                    { SubjectType.PrimaryExternalLink, DefaultFileAccess }
                }.ToFrozenDictionary()
            },
            {
                FolderType.PublicRoom,
                new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    { SubjectType.User, [FileShare.RoomManager, FileShare.ContentCreator, FileShare.None] },
                    { SubjectType.Group, [FileShare.ContentCreator, FileShare.None] },
                    { SubjectType.InvitationLink, [FileShare.ContentCreator, FileShare.Read, FileShare.None] },
                    { SubjectType.ExternalLink, DefaultFileAccess },
                    { SubjectType.PrimaryExternalLink, DefaultFileAccess }
                }.ToFrozenDictionary()
            },
            {
                FolderType.FillingFormsRoom,
                new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    { SubjectType.User, [FileShare.RoomManager, FileShare.ContentCreator, FileShare.FillForms, FileShare.None] },
                    { SubjectType.Group, [FileShare.ContentCreator, FileShare.FillForms, FileShare.None] },
                    { SubjectType.InvitationLink, [FileShare.ContentCreator, FileShare.FillForms, FileShare.None] },
                    { SubjectType.ExternalLink, [FileShare.FillForms, FileShare.Read, FileShare.None] },
                    { SubjectType.PrimaryExternalLink, [FileShare.FillForms, FileShare.Read, FileShare.None] }
                }.ToFrozenDictionary()
            },
            {
                FolderType.EditingRoom,
                new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    { SubjectType.User, [FileShare.RoomManager, FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.None] },
                    { SubjectType.Group, [FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.None] },
                    { SubjectType.InvitationLink, [FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.None] }
                }.ToFrozenDictionary()
            },
            {
                FolderType.VirtualDataRoom,
                new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    { SubjectType.User, [FileShare.RoomManager, FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.FillForms, FileShare.None] },
                    { SubjectType.Group, [FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.FillForms, FileShare.None] },
                    { SubjectType.InvitationLink, [FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.FillForms, FileShare.None] }
                }.ToFrozenDictionary()
            },
            {
                FolderType.AiRoom,
                new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    { SubjectType.User, [FileShare.RoomManager, FileShare.ContentCreator, FileShare.Read, FileShare.None] },
                    { SubjectType.Group, [FileShare.ContentCreator, FileShare.Read, FileShare.None] },
                    { SubjectType.InvitationLink, [FileShare.ContentCreator, FileShare.Read, FileShare.None] }
                }.ToFrozenDictionary()
            },
            {
                FolderType.InstructionsRoom,
                new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    { SubjectType.User, [FileShare.RoomManager, FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.None] },
                    { SubjectType.Group, [FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.None] },
                    { SubjectType.InvitationLink, [FileShare.ContentCreator, FileShare.Editing, FileShare.Read, FileShare.None] }
                }.ToFrozenDictionary()
            },
            {
                FolderType.KnowledgeRoom,
                new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    { SubjectType.User, [FileShare.RoomManager, FileShare.ContentCreator, FileShare.Read, FileShare.None] },
                    { SubjectType.Group, [FileShare.ContentCreator, FileShare.Read, FileShare.None] },
                    { SubjectType.InvitationLink, [FileShare.ContentCreator, FileShare.Read, FileShare.None] }
                }.ToFrozenDictionary()
            },
            {
                FolderType.AiProjectRoom,
                new Dictionary<SubjectType, HashSet<FileShare>>
                {
                    { SubjectType.User, [FileShare.ContentCreator, FileShare.None] }
                }.ToFrozenDictionary()
            }
        }.ToFrozenDictionary();

    public static readonly FrozenDictionary<EmployeeType, HashSet<FileShare>> AvailableUserAccesses = new Dictionary<EmployeeType, HashSet<FileShare>>
    {
        {
            EmployeeType.DocSpaceAdmin, [
                FileShare.RoomManager, FileShare.ContentCreator, FileShare.Editing, FileShare.FillForms, FileShare.Review,
                FileShare.Comment, FileShare.Read, FileShare.None
            ]
        },
        {
            EmployeeType.RoomAdmin, [
                FileShare.RoomManager, FileShare.ContentCreator, FileShare.Editing, FileShare.Review, FileShare.Comment,
                FileShare.FillForms, FileShare.Read, FileShare.None
            ]
        },
        {
            EmployeeType.User, [
                FileShare.ContentCreator, FileShare.Editing, FileShare.Review, FileShare.Comment, FileShare.FillForms,
                FileShare.Read, FileShare.None
            ]
        },
        {
            EmployeeType.Guest, [
                FileShare.ContentCreator, FileShare.Editing, FileShare.Review, FileShare.Comment, FileShare.FillForms,
                FileShare.Read, FileShare.None
            ]
        }
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<FileEntryType, IEnumerable<FilesSecurityActions>> _securityEntries =
    new Dictionary<FileEntryType, IEnumerable<FilesSecurityActions>>
    {
            {
                FileEntryType.File, new List<FilesSecurityActions>
                {
                    FilesSecurityActions.Read,
                    FilesSecurityActions.Comment,
                    FilesSecurityActions.FillForms,
                    FilesSecurityActions.Review,
                    FilesSecurityActions.Edit,
                    FilesSecurityActions.Delete,
                    FilesSecurityActions.CustomFilter,
                    FilesSecurityActions.Rename,
                    FilesSecurityActions.ReadHistory,
                    FilesSecurityActions.Lock,
                    FilesSecurityActions.EditHistory,
                    FilesSecurityActions.Copy,
                    FilesSecurityActions.Move,
                    FilesSecurityActions.Duplicate,
                    FilesSecurityActions.SubmitToFormGallery,
                    FilesSecurityActions.Download,
                    FilesSecurityActions.Convert,
                    FilesSecurityActions.CreateRoomFrom,
                    FilesSecurityActions.CopyLink,
                    FilesSecurityActions.Embed,
                    FilesSecurityActions.StartFilling,
                    FilesSecurityActions.FillingStatus,
                    FilesSecurityActions.ResetFilling,
                    FilesSecurityActions.StopFilling,
                    FilesSecurityActions.OpenForm,
                    FilesSecurityActions.Vectorization,
                    FilesSecurityActions.AskAi
                }
            },
            {
                FileEntryType.Folder, new List<FilesSecurityActions>
                {
                    FilesSecurityActions.Read,
                    FilesSecurityActions.Create,
                    FilesSecurityActions.Delete,
                    FilesSecurityActions.EditRoom,
                    FilesSecurityActions.Rename,
                    FilesSecurityActions.CopyTo,
                    FilesSecurityActions.MoveTo,
                    FilesSecurityActions.Copy,
                    FilesSecurityActions.Move,
                    FilesSecurityActions.Pin,
                    FilesSecurityActions.Mute,
                    FilesSecurityActions.EditAccess,
                    FilesSecurityActions.Duplicate,
                    FilesSecurityActions.Download,
                    FilesSecurityActions.CopySharedLink,
                    FilesSecurityActions.Reconnect,
                    FilesSecurityActions.CreateRoomFrom,
                    FilesSecurityActions.CopyLink,
                    FilesSecurityActions.Embed,
                    FilesSecurityActions.ChangeOwner,
                    FilesSecurityActions.IndexExport,
                    FilesSecurityActions.HistoryExport,
                    FilesSecurityActions.UseChat,
                    FilesSecurityActions.CanUseAi,
                    FilesSecurityActions.CreateKnowledgeBase,
                    FilesSecurityActions.CreateWebsite
                }
            }
    }.ToFrozenDictionary();

    private ConcurrentDictionary<string, FileShareRecord<int>> _cachedRecordsInternal;
    private ConcurrentDictionary<string, FileShareRecord<string>> _cachedRecordsThirdParty;
    private readonly ConcurrentDictionary<string, Guid> _cachedRoomOwner = new();

    // the first read of the right an account has on the entries of a folder, for the entries checked at the same time
    private readonly FirstReads<(Type IdType, string ParentAndAccount)> _firstReadsOfParents = new();

    private static bool KeepsRecordForNeighbours(FolderType rootFolderType)
    {
        return rootFolderType is FolderType.VirtualRooms or FolderType.AiHub or FolderType.RoomTemplates or FolderType.Archive;
    }

    private static readonly TagType[] _roomTagTypes = [TagType.Custom];
    private static readonly TagType[] _roomMarksOfTheAccount = [TagType.Pin, TagType.Favorite];
    private static readonly TagType[] _roomMarksHeldByTheAccount = [TagType.NewRoom];
    private static readonly TagType[] _listedFolderMarksOfTheAccount = [TagType.Favorite];

    private ConcurrentDictionary<string, FileShareRecord<T>> GetCachedRecords<T>()
    {
        if (typeof(T) == typeof(int))
        {
            return (ConcurrentDictionary<string, FileShareRecord<T>>)Convert.ChangeType(_cachedRecordsInternal ??= new ConcurrentDictionary<string, FileShareRecord<int>>(), typeof(ConcurrentDictionary<string, FileShareRecord<T>>));
        }

        if (typeof(T) == typeof(string))
        {
            _cachedRecordsThirdParty ??= new ConcurrentDictionary<string, FileShareRecord<string>>();
            return (ConcurrentDictionary<string, FileShareRecord<T>>)Convert.ChangeType(_cachedRecordsThirdParty, typeof(ConcurrentDictionary<string, FileShareRecord<T>>));
        }

        return null;
    }

    public IAsyncEnumerable<Tuple<FileEntry<T>, bool>> CanReadAsync<T>(IAsyncEnumerable<FileEntry<T>> entries, Guid userId)
    {
        return CanAsync(entries, userId, FilesSecurityActions.Read);
    }

    public IAsyncEnumerable<Tuple<FileEntry<T>, bool>> CanReadAsync<T>(IAsyncEnumerable<FileEntry<T>> entries)
    {
        return CanReadAsync(entries, authContext.CurrentAccount.ID);
    }

    public IAsyncEnumerable<Tuple<FileEntry<T>, bool>> CanDeleteAsync<T>(IAsyncEnumerable<FileEntry<T>> entries)
    {
        return CanAsync(entries, authContext.CurrentAccount.ID, FilesSecurityActions.Delete);
    }

    public async Task<bool> CanReadAsync<T>(FileEntry<T> entry)
    {
        return await CanReadAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanReadAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Read);
    }

    public async Task<bool> CanReadHistoryAsync<T>(FileEntry<T> entry)
    {
        return await CanReadHistoryAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanReadHistoryAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.ReadHistory);
    }

    public async Task<bool> CanExportHistoryAsync<T>(FileEntry<T> entry)
    {
        return await CanExportHistoryAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanExportHistoryAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.HistoryExport);
    }

    public async Task<bool> CanCreateKnowledgeBaseAsync<T>(Folder<T> room)
    {
        return await CanAsync(room, authContext.CurrentAccount.ID, FilesSecurityActions.CreateKnowledgeBase);
    }

    /// <summary>
    /// Whether the calling account may add a website to the Knowledge room: the Create right on the room, and web search
    /// on for the portal, since the page of a website is read through it.
    /// </summary>
    public async Task<bool> CanCreateWebsiteAsync<T>(Folder<T> room)
    {
        return await CanAsync(room, authContext.CurrentAccount.ID, FilesSecurityActions.CreateWebsite);
    }

    /// <summary>
    /// Whether the portal can make a Knowledge room at all: the AI features are on and vectorization is set up.
    /// </summary>
    private async ValueTask<bool> IsKnowledgeBaseAvailableAsync()
    {
        return await aiAccessibility.IsAccessEnabledAsync() && await aiAccessibility.IsVectorizationEnabledAsync();
    }

    /// <summary>
    /// Whether the user may create a Knowledge room: the portal can make one (<see cref="IsKnowledgeBaseAvailableAsync"/>,
    /// the check <c>createRoom</c> makes for this type) and the user has the Create right on the root of the AI rooms,
    /// the right <c>createRoom</c> checks on the parent of a new room.
    /// </summary>
    private async ValueTask<bool> CanCreateKnowledgeRoomAsync(Guid userId)
    {
        if (!await IsKnowledgeBaseAvailableAsync())
        {
            return false;
        }

        var aiHub = await daoFactory.GetCacheFolderDao<int>().GetFolderAsync(await globalFolder.GetFolderAiHubAsync(daoFactory));

        return aiHub != null && await CanCreateAsync(aiHub, userId);
    }

    public async Task<bool> CanCommentAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Comment);
    }

    public async Task<bool> CanCommentAsync<T>(FileEntry<T> entry)
    {
        return await CanCommentAsync(entry, authContext.CurrentAccount.ID);
    }
    public async Task<bool> CanFillFormAsync<T>(FileEntry<T> entry, Guid userId)
    {
        await foreach (var (_, canFill) in CanAsync(WrapSingle(entry), userId, FilesSecurityActions.FillForms))
        {
            return canFill;
        }

        return false;
    }
    private async IAsyncEnumerable<FileEntry<T>> WrapSingle<T>(FileEntry<T> entry)
    {
        yield return entry;
    }
    public async Task<bool> CanFillFormsAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.FillForms);
    }
    public async Task<bool> CanStartFillingAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.StartFilling);
    }
    public async Task<bool> CanStopFillingAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.StopFilling);
    }
    public async Task<bool> CanResetFillingAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.ResetFilling);
    }
    public async Task<bool> CanUpdateXlsxAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.UpdateXlsx);
    }

    public async Task<bool> CanFillFormsAsync<T>(FileEntry<T> entry)
    {
        return await CanFillFormsAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanReviewAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Review);
    }

    public async Task<bool> CanReviewAsync<T>(FileEntry<T> entry)
    {
        return await CanReviewAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanCustomFilterEditAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.CustomFilter);
    }

    public async Task<bool> CanCustomFilterEditAsync<T>(FileEntry<T> entry)
    {
        return await CanCustomFilterEditAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanCreateAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Create);
    }

    public async Task<bool> CanCreateAsync<T>(FileEntry<T> entry)
    {
        return await CanCreateAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanCreateFromAsync<T>(FileEntry<T> entry)
    {
        return await CanCreateFromAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanCreateFromAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.CreateFrom);
    }

    public async Task<bool> CanEditAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Edit);
    }

    public async Task<bool> CanEditAsync<T>(FileEntry<T> entry)
    {
        return await CanEditAsync(entry, authContext.CurrentAccount.ID);
    }

    /// <summary>
    /// Whether the user may write the metadata of the entry: the templates, their values and the custom fields. The
    /// metadata of a folder is a property of the folder, like its name, not the content of a document: it follows the
    /// right to create in the folder (a room manager or a content creator), which a member who may only edit the
    /// documents does not have. A room is written by its manager and a file by whoever may edit it, as before.
    /// The roots of the sections and the knowledge folder of an agent answer the right to create with true for whole
    /// classes of users while nobody may edit them; they carry no metadata, and a cascade from the rooms root would
    /// walk every room of the portal.
    /// </summary>
    public async Task<bool> CanEditMetadataAsync<T>(FileEntry<T> entry)
    {
        if (entry is not Folder<T> { IsRoom: false } folder)
        {
            return await CanEditAsync(entry);
        }

        if (folder.IsRoot || folder.FolderType == FolderType.Knowledge)
        {
            return false;
        }

        return await CanCreateAsync(folder);
    }

    public async Task<bool> CanDeleteAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Delete);
    }

    public async Task<bool> CanDeleteAsync<T>(FileEntry<T> entry)
    {
        return await CanDeleteAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanEditRoomAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.EditRoom);
    }

    public async Task<bool> CanEditRoomAsync<T>(FileEntry<T> entry)
    {
        return await CanEditRoomAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanRenameAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Rename);
    }

    public async Task<bool> CanRenameAsync<T>(FileEntry<T> entry)
    {
        return await CanRenameAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanDownloadAsync<T>(FileEntry<T> entry)
    {
        return await CanDownloadAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanDownloadAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Download);
    }

    public async Task<bool> CanShareAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanEditAsync(entry, userId);
    }

    public async Task<bool> CanShareAsync<T>(FileEntry<T> entry)
    {
        return await CanShareAsync(entry, authContext.CurrentAccount.ID);
    }

    public Task<bool> CanConvertAsync<T>(FileEntry<T> entry)
    {
        return CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.Convert);
    }

    public async Task<bool> CanLockAsync<T>(FileEntry<T> entry)
    {
        return await CanLockAsync(entry, authContext.CurrentAccount.ID);
    }

    public async Task<bool> CanLockAsync<T>(FileEntry<T> entry, Guid userId)
    {
        return await CanAsync(entry, userId, FilesSecurityActions.Lock);
    }

    public async Task<bool> CanCopyToAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.CopyTo);
    }

    public async Task<bool> CanCopyAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.Copy);
    }

    public async Task<bool> CanMoveToAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.MoveTo);
    }

    public async Task<bool> CanMoveAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.Move);
    }

    public async Task<bool> CanPinAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.Pin);
    }

    public async Task<bool> CanEditAccessAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.EditAccess);
    }

    public async Task<bool> CanEditInternalAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.EditInternal);
    }

    public async Task<bool> CanEditExpirationAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.EditExpiration);
    }

    public async Task<bool> CanEditHistoryAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.EditHistory);
    }

    public async Task<bool> CanReadLinksAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.ReadLinks);
    }

    public async Task<bool> CanChangeOwnerAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.ChangeOwner);
    }

    public async Task<bool> CanIndexExportAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.IndexExport);
    }

    public async Task<bool> CanVectorizationAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.Vectorization);
    }

    public async Task<VectorizationAvailability> GetVectorizationAvailabilityAsync<T>(File<T> file)
    {
        if (file.VectorizationStatus != null && !await IsVectorizationPendingAsync(file))
        {
            return VectorizationAvailability.AlreadyProcessed;
        }

        return await CanVectorizationAsync(file)
            ? VectorizationAvailability.Available
            : VectorizationAvailability.AccessDenied;
    }

    public async Task<bool> CanUseAiAsync<T>(FileEntry<T> entry)
    {
        return await CanAsync(entry, authContext.CurrentAccount.ID, FilesSecurityActions.CanUseAi);
    }

    public async Task<int> UpdateShareByFolderTypesAsync(Guid subject, IEnumerable<FolderType> folderTypes, FileShare share)
    {
        var securityDao = daoFactory.GetSecurityDao<int>();

        return await securityDao.UpdateShareByFolderTypesAsync(subject, folderTypes, share);
    }

    public async Task<IEnumerable<Guid>> WhoCanReadAsync<T>(FileEntry<T> entry, bool includeLinks = false)
    {
        var (directAccess, sharedAccess) = await WhoCanAsync(entry, FilesSecurityActions.Read, includeLinks);

        return directAccess.Concat(sharedAccess).Distinct();
    }

    public async Task<(IEnumerable<Guid> directAccess, IEnumerable<Guid> sharedAccess)> WhoCanReadSeparatelyAsync<T>(FileEntry<T> entry)
    {
        return await WhoCanAsync(entry, FilesSecurityActions.Read, true);
    }

    private async Task<bool> IsVectorizationPendingAsync<T>(File<T> file)
    {
        return file.VectorizationStatus switch
        {
            null => false,
            VectorizationStatus.Completed => false,
            VectorizationStatus.InProgress => !await vectorizationHelper.InProcessAsync(file.Id),
            _ => true
        };
    }

    private async Task<(IEnumerable<Guid> directAccess, IEnumerable<Guid> sharedAccess)> WhoCanAsync<T>(FileEntry<T> entry, FilesSecurityActions action, bool includeLinks = false)
    {
        List<Guid> directAccess = [];
        List<Guid> sharedAccess = [];

        var sharedAsDirect = true;

        var sharesFromDb = await GetSharesAsync(entry);

        if (!includeLinks)
        {
            sharesFromDb = sharesFromDb.Where(r => !r.IsLink);
        }

        var shares = sharesFromDb.ToList();

        var linksUsersTask = includeLinks ?
            GetLinksUsersAsync(shares.Where(r => r.SubjectType is SubjectType.PrimaryExternalLink or SubjectType.ExternalLink))
            : Task.FromResult(new List<Guid>(0));

        var tenantId = tenantManager.GetCurrentTenantId();
        var copyShares = shares.GroupBy(k => k.Subject).ToDictionary(k => k.Key);

        FileShareRecord<T>[] defaultRecords;

        switch (entry.RootFolderType)
        {
            case FolderType.COMMON:
                defaultRecords =
                [
                    new FileShareRecord<T>
                    {
                        Level = int.MaxValue,
                        EntryId = entry.Id,
                        EntryType = entry.FileEntryType,
                        Share = DefaultCommonShare,
                        Subject = Constants.GroupEveryone.ID,
                        TenantId = tenantId,
                        Owner = authContext.CurrentAccount.ID
                    }
                ];

                if (shares.Count == 0)
                {
                    var defaultShareRecord = defaultRecords.FirstOrDefault();

                    if (defaultShareRecord != null && ((defaultShareRecord.Share == FileShare.Read && action == FilesSecurityActions.Read) ||
                        defaultShareRecord.Share == FileShare.ReadWrite))
                    {
                        return ((await userManager.GetUsersByGroupAsync(defaultShareRecord.Subject))
                                    .Where(x => x.Status == EmployeeStatus.Active).Select(y => y.Id).Distinct(), sharedAccess);
                    }

                    return (directAccess, sharedAccess);
                }

                break;

            case FolderType.USER:
                sharedAsDirect = false;

                defaultRecords =
                [
                    new FileShareRecord<T>
                    {
                        Level = int.MaxValue,
                        EntryId = entry.Id,
                        EntryType = entry.FileEntryType,
                        Share = DefaultMyShare,
                        Subject = entry.RootCreateBy,
                        TenantId = tenantId,
                        Owner = entry.RootCreateBy
                    }
                ];

                if (shares.Count == 0)
                {
                    return ([entry.RootCreateBy], sharedAccess);
                }
                break;

            case FolderType.Privacy:
                defaultRecords =
                [
                    new FileShareRecord<T>
                    {
                        Level = int.MaxValue,
                        EntryId = entry.Id,
                        EntryType = entry.FileEntryType,
                        Share = DefaultPrivacyShare,
                        Subject = entry.RootCreateBy,
                        TenantId = tenantId,
                        Owner = entry.RootCreateBy
                    }
                ];

                if (shares.Count == 0)
                {
                    return ([entry.RootCreateBy], sharedAccess);
                }
                break;

            case FolderType.VirtualRooms:
                defaultRecords = null;

                if (entry is not Folder<T> || entry is Folder<T> f1 && f1.FolderType != FolderType.VirtualRooms)
                {
                    break;
                }

                defaultRecords =
                [
                    new FileShareRecord<T>
                    {
                        Level = int.MaxValue,
                        EntryId = entry.Id,
                        EntryType = entry.FileEntryType,
                        Share = FileShare.Read,
                        Subject = Constants.GroupEveryone.ID,
                        TenantId = tenantId,
                        Owner = entry.RootCreateBy
                    }
                ];

                if (shares.Count == 0)
                {
                    foreach (var defaultRecord in defaultRecords)
                    {
                        directAccess.AddRange((await userManager.GetUsersByGroupAsync(defaultRecord.Subject)).Where(x => x.Status == EmployeeStatus.Active).Select(y => y.Id).Distinct());
                    }

                    return (directAccess, sharedAccess);
                }

                break;
            case FolderType.AiAgents:
                defaultRecords = null;

                if (entry is not Folder<T> || entry is Folder<T> f2 && f2.FolderType != FolderType.AiAgents)
                {
                    break;
                }

                defaultRecords =
                [
                    new FileShareRecord<T>
                    {
                        Level = int.MaxValue,
                        EntryId = entry.Id,
                        EntryType = entry.FileEntryType,
                        Share = FileShare.Read,
                        Subject = Constants.GroupEveryone.ID,
                        TenantId = tenantId,
                        Owner = entry.RootCreateBy
                    }
                ];

                if (shares.Count == 0)
                {
                    foreach (var defaultRecord in defaultRecords)
                    {
                        directAccess.AddRange((await userManager.GetUsersByGroupAsync(defaultRecord.Subject)).Where(x => x.Status == EmployeeStatus.Active).Select(y => y.Id).Distinct());
                    }

                    return (directAccess, sharedAccess);
                }

                break;
            case FolderType.AiHub:
                defaultRecords = null;

                if (entry is not Folder<T> || entry is Folder<T> f5 && f5.FolderType != FolderType.AiHub)
                {
                    break;
                }

                defaultRecords =
                [
                    new FileShareRecord<T>
                    {
                        Level = int.MaxValue,
                        EntryId = entry.Id,
                        EntryType = entry.FileEntryType,
                        Share = FileShare.Read,
                        Subject = Constants.GroupEveryone.ID,
                        TenantId = tenantId,
                        Owner = entry.RootCreateBy
                    }
                ];

                if (shares.Count == 0)
                {
                    foreach (var defaultRecord in defaultRecords)
                    {
                        directAccess.AddRange((await userManager.GetUsersByGroupAsync(defaultRecord.Subject)).Where(x => x.Status == EmployeeStatus.Active).Select(y => y.Id).Distinct());
                    }

                    return (directAccess, sharedAccess);
                }

                break;
            case FolderType.Forms:
            case FolderType.PrivateRooms:
                defaultRecords = null;

                if (entry is not Folder<T> || entry is Folder<T> { FolderType: not (FolderType.Forms or FolderType.PrivateRooms) })
                {
                    break;
                }

                defaultRecords =
                [
                    new FileShareRecord<T>
                    {
                        Level = int.MaxValue,
                        EntryId = entry.Id,
                        EntryType = entry.FileEntryType,
                        Share = FileShare.Read,
                        Subject = Constants.GroupEveryone.ID,
                        TenantId = tenantId,
                        Owner = entry.RootCreateBy
                    }
                ];

                if (shares.Count == 0)
                {
                    foreach (var defaultRecord in defaultRecords)
                    {
                        directAccess.AddRange((await userManager.GetUsersByGroupAsync(defaultRecord.Subject)).Where(x => x.Status == EmployeeStatus.Active).Select(y => y.Id).Distinct());
                    }

                    return (directAccess, sharedAccess);
                }

                break;
            default:
                defaultRecords = null;
                break;
        }

        foreach (var r in defaultRecords ?? [])
        {
            var users = await ToGuidAsync(r);
            await foreach (var userId in users)
            {
                if (await CheckAccessAsync(userId, action))
                {
                    directAccess.Add(userId);
                }
            }
        }

        foreach (var r in shares)
        {
            var users = await ToGuidAsync(r);
            await foreach (var userId in users)
            {
                if (await CheckAccessAsync(userId, action))
                {
                    if (sharedAsDirect)
                    {
                        directAccess.Add(userId);
                    }
                    else
                    {
                        sharedAccess.Add(userId);
                    }
                }
            }
        }

        var linkUsers = await linksUsersTask;
        if (linkUsers.Count != 0)
        {
            sharedAccess.AddRange(linkUsers);
        }

        return (directAccess, sharedAccess);

        async Task<List<Guid>> GetLinksUsersAsync(IEnumerable<FileShareRecord<T>> linksRecords)
        {
            var tagDao = daoFactory.GetTagDao<T>();
            var users = new List<Guid>();

            foreach (var record in linksRecords)
            {
                var entryId = record.EntryId;
                var entryType = record.EntryType;

                if (entry.FileEntryType == FileEntryType.Folder)
                {
                    entryId = record.ParentId;
                }

                users.AddRange(await tagDao.GetTagsAsync(entryId, entryType, TagType.RecentByLink, null, record.Subject.ToString())
                    .Select(x => x.Owner)
                    .ToListAsync());
            }

            return users;
        }

        async Task<bool> CheckAccessAsync(Guid userId, FilesSecurityActions filesSecurityAction)
        {
            var userSubjects = await GetUserOrderedSubjectsAsync(userId);
            var userShares = new List<FileShareRecord<T>>();
            entry.Security = null;

            foreach (var subject in userSubjects)
            {
                if (copyShares.TryGetValue(subject.Subject, out var value))
                {
                    userShares.AddRange(value);
                }
            }

            // the records are only those of these subjects, so the links the user opened before cannot match one of them:
            // without the subjects the check would ask the database for these links, for every user of the room
            return await CanAsync(entry, userId, filesSecurityAction, new EntryShares<T>(userShares, userSubjects), false);
        }
    }

    private async ValueTask<IAsyncEnumerable<Guid>> ToGuidAsync<T>(FileShareRecord<T> x)
    {
        if (x.SubjectType != SubjectType.Group)
        {
            return new[] { x.Subject }.ToAsyncEnumerable();
        }

        var groupInfo = await userManager.GetGroupInfoAsync(x.Subject);

        if (groupInfo.ID != Constants.LostGroupInfo.ID)
        {
            return (await userManager.GetUsersByGroupAsync(groupInfo.ID))
                .Where(p => p.Status == EmployeeStatus.Active)
                .Select(y => y.Id).ToAsyncEnumerable();
        }

        return new[] { x.Subject }.ToAsyncEnumerable();
    }

    public async IAsyncEnumerable<FileEntry<T>> FilterReadAsync<T>(IAsyncEnumerable<FileEntry<T>> entries)
    {
        await foreach (var e in CanReadAsync(entries.Where(f => f != null)))
        {
            if (e.Item2)
            {
                yield return e.Item1;
            }
        }
    }

    public IAsyncEnumerable<FileEntry<T>> SetSecurity<T>(IAsyncEnumerable<FileEntry<T>> entries)
    {
        return SetSecurity(entries, authContext.CurrentAccount.ID);
    }

    /// <summary>
    /// Fills the rights of the calling account on one entry. For a caller that maps the entries of a page one at a
    /// time: it does what <see cref="SetSecurity{T}(IAsyncEnumerable{FileEntry{T}})"/> does for a sequence of one.
    /// </summary>
    public async ValueTask SetSecurityAsync<T>(FileEntry<T> entry)
    {
        var userId = authContext.CurrentAccount.ID;

        if (entry.Security != null && entry.TryGetSecurity(userId, out _))
        {
            return;
        }

        await SetSecurityAsync(entry, userId, await GetCallerFactsAsync(userId), authContext.IsAuthenticated, daoFactory.GetCacheFileDao<T>());
    }

    private async IAsyncEnumerable<FileEntry<T>> SetSecurity<T>(IAsyncEnumerable<FileEntry<T>> entries, Guid userId)
    {
        var caller = await GetCallerFactsAsync(userId);
        var isAuthenticated = authContext.IsAuthenticated;
        var cachedFileDao = daoFactory.GetCacheFileDao<T>();

        await foreach (var entry in entries)
        {
            if (entry.Security != null && entry.TryGetSecurity(userId, out _))
            {
                yield return entry;
                continue;
            }

            await SetSecurityAsync(entry, userId, caller, isAuthenticated, cachedFileDao);

            yield return entry;
        }
    }

    private async Task SetSecurityAsync<T>(FileEntry<T> entry, Guid userId, CallerFacts caller, bool isAuthenticated, IFileDao<T> cachedFileDao)
    {
        var actions = _securityEntries[entry.FileEntryType];

        // every action of the entry kind gets a value below: sized for them at once, the table is not rebuilt on the way
        var security = new ConcurrentDictionary<FilesSecurityActions, bool>(1, actions.TryGetNonEnumeratedCount(out var count) ? count : 64);
        var parentFolders = await GetFileParentFolders(entry.ParentId);
        var shares = new EntryShares<T>(() => PreloadEntrySharesAsync(entry, userId, caller.IsDocSpaceAdmin));

        foreach (var action in actions)
        {
            security[action] = await FilterEntryAsync(entry, action, userId, shares, caller.IsOutsider, caller.IsGuest, isAuthenticated, caller.IsDocSpaceAdmin, caller.IsUser, parentFolders, cachedFileDao);
        }

        entry.Security = entry.SecurityByUsers.GetOrAdd(userId, security);
    }

    // What the checks ask about an account, kept while a request is served: a page fills and checks the rights of its
    // entries one call at a time, and each call would ask the user manager again. A scope without a request (a file
    // operation, a background task) can run on after the type of the account changed, so it asks every time.
    private readonly AccountMemo<CallerFacts> _callerFacts = new();

    /// <summary>
    /// Whether the scope serves a request. What a scoped service of the module keeps about the caller or the portal
    /// between its calls is kept only then (<see cref="AccountMemo{T}.Keep(int, Guid, T, bool)"/>).
    /// </summary>
    internal bool InRequest => httpContextAccessor?.HttpContext != null;

    internal bool RequestAborted => httpContextAccessor?.HttpContext?.RequestAborted.IsCancellationRequested == true;

    private async ValueTask<CallerFacts> GetCallerFactsAsync(Guid userId)
    {
        var inRequest = httpContextAccessor?.HttpContext != null;
        var tenantId = tenantManager.GetCurrentTenantId();

        if (inRequest && _callerFacts.TryGet(tenantId, userId, out var caller))
        {
            return caller;
        }

        caller = new CallerFacts(await userManager.IsOutsiderAsync(userId), await userManager.GetUserTypeAsync(userId));

        return inRequest ? _callerFacts.Keep(tenantId, userId, caller) : caller;
    }

    private sealed record CallerFacts(bool IsOutsider, EmployeeType UserType)
    {
        public bool IsGuest => UserType is EmployeeType.Guest;
        public bool IsDocSpaceAdmin => UserType is EmployeeType.DocSpaceAdmin;
        public bool IsUser => UserType is EmployeeType.User;
    }

    public async IAsyncEnumerable<FileEntry<T>> FilterDownloadAsync<T>(IAsyncEnumerable<FileEntry<T>> entries)
    {
        await foreach (var e in CanAsync(entries.Where(f => f != null), authContext.CurrentAccount.ID, FilesSecurityActions.Download))
        {
            if (e.Item2)
            {
                yield return e.Item1;
            }
        }
    }

    public static FileShare GetHighFreeRole(FolderType folderType)
    {
        return folderType switch
        {
            FolderType.CustomRoom => FileShare.ContentCreator,
            FolderType.FillingFormsRoom => FileShare.ContentCreator,
            FolderType.EditingRoom => FileShare.ContentCreator,
            FolderType.PublicRoom => FileShare.ContentCreator,
            FolderType.VirtualDataRoom => FileShare.ContentCreator,
            FolderType.AiRoom => FileShare.ContentCreator,
            FolderType.InstructionsRoom => FileShare.ContentCreator,
            FolderType.KnowledgeRoom => FileShare.ContentCreator,
            FolderType.AiProjectRoom => FileShare.ContentCreator,
            _ => FileShare.None
        };
    }

    public static EmployeeType GetTypeByShare(FileShare share)
    {
        return share switch
        {
            FileShare.RoomManager => EmployeeType.RoomAdmin,
            _ => EmployeeType.Guest
        };
    }

    private async Task<bool> CanAsync<T>(FileEntry<T> entry, Guid userId, FilesSecurityActions action, EntryShares<T> shares = null, bool setEntryAccess = true)
    {
        if (entry == null)
        {
            return false;
        }

        if (entry.TryGetSecurity(userId, out var sec) && sec.TryGetValue(action, out var result))
        {
            return result;
        }

        var caller = await GetCallerFactsAsync(userId);
        var isOutsider = caller.IsOutsider;

        if (isOutsider && action != FilesSecurityActions.Read)
        {
            return false;
        }

        var isGuest = caller.IsGuest;
        var isDocSpaceAdmin = caller.IsDocSpaceAdmin;
        var isUser = caller.IsUser;
        var isAuthenticated = authContext.IsAuthenticated || (await authManager.GetAccountByIDAsync(tenantManager.GetCurrentTenantId(), userId)).IsAuthenticated;

        var accessSnapshot = entry.Access;
        var parentFolders = await GetFileParentFolders(entry.ParentId);
        var cachedFileDao = daoFactory.GetCacheFileDao<T>();

        var haveAccess = await FilterEntryAsync(entry, action, userId, shares ?? new EntryShares<T>(shares: null), isOutsider, isGuest, isAuthenticated, isDocSpaceAdmin, isUser, parentFolders, cachedFileDao);

        if (!setEntryAccess)
        {
            entry.Access = accessSnapshot;
            entry.ShareRecord = null;
        }

        return haveAccess;
    }


    private async IAsyncEnumerable<Tuple<FileEntry<T>, bool>> CanAsync<T>(IAsyncEnumerable<FileEntry<T>> entries, Guid userId, FilesSecurityActions action)
    {
        var caller = await GetCallerFactsAsync(userId);
        var isOutsider = caller.IsOutsider;
        var isGuest = caller.IsGuest;
        var isAuthenticated = authContext.IsAuthenticated;
        var isDocSpaceAdmin = caller.IsDocSpaceAdmin;
        var isUser = caller.IsUser;
        var cachedFileDao = daoFactory.GetCacheFileDao<T>();

        // the entries of one list usually share a handful of parents: their chains are read once per parent
        var parentFoldersOf = new Dictionary<T, List<Folder<T>>>();

        await foreach (var entry in entries)
        {
            // an entry without a parent (a root) has no key to keep its chain under
            List<Folder<T>> parentFolders;

            if (entry.ParentId is null)
            {
                parentFolders = await GetFileParentFolders(entry.ParentId);
            }
            else if (!parentFoldersOf.TryGetValue(entry.ParentId, out parentFolders))
            {
                parentFolders = await GetFileParentFolders(entry.ParentId);
                parentFoldersOf.Add(entry.ParentId, parentFolders);
            }

            yield return new Tuple<FileEntry<T>, bool>(entry, await FilterEntryAsync(entry, action, userId, new EntryShares<T>(shares: null), isOutsider, isGuest, isAuthenticated, isDocSpaceAdmin, isUser, parentFolders, cachedFileDao));
        }
    }

    private async Task<bool> FilterEntryAsync<T>(
        FileEntry<T> e,
        FilesSecurityActions action,
        Guid userId,
        EntryShares<T> shares,
        bool isOutsider,
        bool isGuest,
        bool isAuthenticated,
        bool isDocSpaceAdmin,
        bool isUser,
        List<Folder<T>> parentFolders,
        IFileDao<T> cacheFileDao)
    {
        var file = e as File<T>;
        var folder = e as Folder<T>;
        var isRoom = folder is { IsRoom: true };

        if ((e.RootFolderType == FolderType.AiHub || folder is { FolderType: FolderType.AiHub }) && !await aiAccessibility.IsAccessEnabledAsync())
        {
            return false;
        }

        if (e.RootFolderType == FolderType.AiHub &&
            parentFolders.Exists(f => f.FolderType == FolderType.AiProjectRoom) &&
            (e.CreateBy != userId ||
             (action is not (FilesSecurityActions.Read or FilesSecurityActions.Download or FilesSecurityActions.Copy) &&
              (file == null || action != FilesSecurityActions.ReadHistory))))
        {
            return false;
        }

        if (action == FilesSecurityActions.HistoryExport && folder is { FolderType: FolderType.AiProjectRoom })
        {
            return false;
        }

        if (action == FilesSecurityActions.HistoryExport)
        {
            if (isGuest)
            {
                return false;
            }

            action = FilesSecurityActions.Read;
        }

        if (action == FilesSecurityActions.CreateKnowledgeBase)
        {
            // The right to create a Knowledge room, then the read right on the source.
            if (folder is not { IsRoom: true } ||
                !KnowledgeBaseSource.IsSourceRoom(folder.FolderType, folder.RootFolderType, folder.ProviderEntry, folder.SettingsPrivate) ||
                !await CanCreateKnowledgeRoomAsync(userId))
            {
                return false;
            }

            // a form filler of a virtual data room lists only the forms of its own step (EntryManager.GetEntriesAsync,
            // applyFormStepFilter), so the summary and the job, which read the whole room, are not offered to it
            if (folder.FolderType == FolderType.VirtualDataRoom &&
                await GetShareRecordAsync(folder, userId, isDocSpaceAdmin, shares) is { Share: FileShare.FillForms })
            {
                return false;
            }

            action = FilesSecurityActions.Read;
        }

        if (action == FilesSecurityActions.CreateWebsite)
        {
            if (folder is not { FolderType: FolderType.KnowledgeRoom } || !await aiAccessibility.IsWebSearchEnabledAsync())
            {
                return false;
            }

            action = FilesSecurityActions.Create;
        }

        if (file != null && action == FilesSecurityActions.FillForms && !file.IsPdf)
        {
            return false;
        }

        var room = parentFolders.FirstOrDefault(r => r.IsRoom);

        if (file is { IsCompletedForm: true } && action == FilesSecurityActions.Edit)
        {
            return false;
        }

        if (room is { FolderType: FolderType.VirtualDataRoom })
        {
            var hasFullAccess = await HasFullAccessAsync(e, userId, isGuest, isRoom, isUser);

            if (file != null && !hasFullAccess && !file.IsPdf)
            {
                var shareRecord = await GetShareRecordAsync(room, userId, isDocSpaceAdmin, shares);
                if (shareRecord is { Share: FileShare.FillForms })
                {
                    return false;
                }
            }

            if (folder != null && !hasFullAccess)
            {
                var shareRecord = await GetShareRecordAsync(room, userId, isDocSpaceAdmin, shares);
                if (shareRecord is { Share: FileShare.FillForms })
                {
                    var folderDao = daoFactory.GetCacheFolderDao<T>();
                    if (!await folderDao.ContainsFormsInFolder(folder))
                    {
                        return false;
                    }
                }
            }
        }

        // The room owner holds no share record of their own on the room, so the one found here can be a link's or a
        // group's - it must not hide the form from the owner.
        if (room is { FolderType: FolderType.FillingFormsRoom } && file is { IsPdf: true } &&
            !parentFolders.Exists(f => DocSpaceHelper.IsFormsFillingSystemFolder(f.FolderType)) &&
            !await HasFullAccessAsync(e, userId, isGuest, isRoom, isUser))
        {
            var shareRecord = await GetShareRecordAsync(room, userId, isDocSpaceAdmin, shares);
            if (shareRecord is { Share: FileShare.FillForms })
            {
                var properties = await cacheFileDao.GetProperties(file.Id);
                if (properties?.FormFilling?.StartFilling != true)
                {
                    return false;
                }
            }
        }

        if (folder is { FolderType: FolderType.AiRoom } &&
            action is FilesSecurityActions.Create or
                FilesSecurityActions.Copy or
                FilesSecurityActions.CopyTo or
                FilesSecurityActions.Move or
                FilesSecurityActions.MoveTo or
                FilesSecurityActions.Duplicate
            )
        {
            return false;
        }

        if (folder is { FolderType: FolderType.AiProjectRoom } &&
            action is FilesSecurityActions.Create or
                FilesSecurityActions.Copy or
                FilesSecurityActions.CopyTo or
                FilesSecurityActions.Move or
                FilesSecurityActions.MoveTo or
                FilesSecurityActions.Duplicate
            )
        {
            return false;
        }

        if (file != null && room is { FolderType: FolderType.InstructionsRoom } &&
            action is FilesSecurityActions.Lock or FilesSecurityActions.Duplicate)
        {
            return false;
        }

        if (folder is { FolderType: FolderType.DefaultTemplates } &&
            action is FilesSecurityActions.Create or
                FilesSecurityActions.Copy or
                FilesSecurityActions.CopyTo or
                FilesSecurityActions.Move or
                FilesSecurityActions.MoveTo or
                FilesSecurityActions.Duplicate or
                FilesSecurityActions.Delete
            )
        {
            return false;
        }

        if (action is FilesSecurityActions.UseChat && folder is not { FolderType: FolderType.AiRoom })
        {
            return false;
        }

        if (action is FilesSecurityActions.CanUseAi && isGuest)
        {
            return false;
        }

        if (action is FilesSecurityActions.CanUseAi &&
            !(folder is { FolderType: FolderType.USER } && folder.CreateBy == userId) &&
            !isRoom)
        {
            return false;
        }

        if (action is FilesSecurityActions.AskAi)
        {
            if (file == null)
            {
                return false;
            }

            if (file.FilterType == FilterType.ImagesOnly)
            {
                if (file.ContentLength > aiConfiguration.MaxImageSize)
                {
                    return false;
                }

                var extension = FileUtility.GetFileExtension(file.Title);
                if (!AiConfiguration.SupportedImageFormats.Contains(extension))
                {
                    return false;
                }
            }

            if (file.FilterType != FilterType.ImagesOnly &&
                vectorizationGlobalSettings.GetKnowledgeRefusal(file.Title, file.ContentLength) != KnowledgeBaseSkipReason.None)
            {
                return false;
            }
        }

        if (action == FilesSecurityActions.Vectorization && (file == null || !await IsVectorizationPendingAsync(file)))
        {
            return false;
        }

        if (file != null && room is { FolderType: FolderType.AiRoom } && parentFolders.Any(x => x.FolderType == FolderType.Knowledge))
        {
            if (action is not
                (FilesSecurityActions.Read or
                FilesSecurityActions.Download or
                FilesSecurityActions.Delete or
                FilesSecurityActions.Vectorization or
                FilesSecurityActions.Copy or
                FilesSecurityActions.AskAi))
            {
                return false;
            }

            if (action is FilesSecurityActions.Vectorization && !await aiAccessibility.IsVectorizationEnabledAsync())
            {
                return false;
            }
        }

        if (file != null && room is { FolderType: FolderType.KnowledgeRoom })
        {
            if (action is not
                (FilesSecurityActions.Read or
                FilesSecurityActions.Download or
                FilesSecurityActions.Delete or
                FilesSecurityActions.Vectorization or
                FilesSecurityActions.Copy or
                FilesSecurityActions.AskAi))
            {
                return false;
            }

            if (action is FilesSecurityActions.Vectorization && !await aiAccessibility.IsVectorizationEnabledAsync())
            {
                return false;
            }
        }

        if (folder != null &&
            (folder.FolderType == FolderType.KnowledgeRoom || room is { FolderType: FolderType.KnowledgeRoom }) &&
            (action is FilesSecurityActions.Create or FilesSecurityActions.CopyTo or FilesSecurityActions.MoveTo ||
             (folder.FolderType == FolderType.KnowledgeRoom && action is FilesSecurityActions.Copy or FilesSecurityActions.Duplicate)) &&
            !await aiAccessibility.IsVectorizationEnabledAsync())
        {
            return false;
        }

        if (action == FilesSecurityActions.IndexExport && (!isRoom || !folder.SettingsIndexing))
        {
            return false;
        }

        if (action is FilesSecurityActions.ReadHistory or FilesSecurityActions.EditHistory && e.ProviderEntry)
        {
            return false;
        }

        if (file != null && action == FilesSecurityActions.SubmitToFormGallery && ((FilterType)file.Category is not (FilterType.DocumentsOnly or FilterType.PresentationsOnly or FilterType.SpreadsheetsOnly or FilterType.PdfForm)))
        {
            return false;
        }

        if (e.ProviderEntry && folder is { ProviderMapped: false } && e.CreateBy == userId)
        {
            return true;
        }

        if (action == FilesSecurityActions.Reconnect)
        {
            return isRoom && e.ProviderEntry && e.CreateBy == userId;
        }

        if (action == FilesSecurityActions.CreateRoomFrom)
        {
            return e.RootFolderType == FolderType.USER && e.RootCreateBy == userId && !isUser && !isGuest && (folder is { FolderType: FolderType.DEFAULT } || file != null);
        }

        if (action == FilesSecurityActions.Embed)
        {
            if (e.RootFolderType != FolderType.VirtualRooms)
            {
                return false;
            }

            if (folder != null && !(isRoom && folder.FullShared))
            {
                return false;
            }

            if (file != null && !(file.FullShared && fileUtility.CanWebView(file.Title)))
            {
                return false;
            }
        }

        if (e.FileEntryType == FileEntryType.Folder)
        {
            if (folder == null)
            {
                return false;
            }

            if (folder.FolderType == FolderType.Knowledge)
            {
                if (action is not (FilesSecurityActions.Read or FilesSecurityActions.MoveTo
                    or FilesSecurityActions.CopyTo or FilesSecurityActions.Create or FilesSecurityActions.Download))
                {
                    return false;
                }

                if (action is FilesSecurityActions.CopyTo or FilesSecurityActions.MoveTo or FilesSecurityActions.Create &&
                    !await aiAccessibility.IsVectorizationEnabledAsync())
                {
                    return false;
                }
            }

            if (folder.FolderType == FolderType.ChatOutputs
                && action is FilesSecurityActions.Rename or FilesSecurityActions.Delete or FilesSecurityActions.Copy or FilesSecurityActions.Move or FilesSecurityActions.Duplicate)
            {
                return false;
            }

            if (folder.FolderType is FolderType.Recent or FolderType.Favorites or FolderType.SHARE)
            {
                return action == FilesSecurityActions.Read;
            }

            if (userId.Equals(ASC.Core.Configuration.Constants.Guest.ID) &&
               folder.FolderType is
                   FolderType.ReadyFormFolder or
                   FolderType.InProcessFormFolder or
                   FolderType.FormFillingFolderDone or
                   FolderType.FormFillingFolderInProgress)
            {
                return false;
            }

            if (action != FilesSecurityActions.Read)
            {
                if (action is FilesSecurityActions.Delete &&
                    folder.FolderType is FolderType.ReadyFormFolder or FolderType.InProcessFormFolder)
                {
                    return false;
                }

                if (action is FilesSecurityActions.Duplicate or
                              FilesSecurityActions.EditAccess or
                              FilesSecurityActions.Edit or
                              FilesSecurityActions.Move or
                              FilesSecurityActions.MoveTo or
                              FilesSecurityActions.Rename or
                              FilesSecurityActions.Create
                    && folder.FolderType is
                        FolderType.ReadyFormFolder or
                        FolderType.InProcessFormFolder or
                        FolderType.FormFillingFolderDone or
                        FolderType.FormFillingFolderInProgress)
                {
                    return false;
                }

                if (action is FilesSecurityActions.Pin or FilesSecurityActions.Mute or FilesSecurityActions.ChangeOwner && !isRoom)
                {
                    return false;
                }

                if (action == FilesSecurityActions.Mute && isRoom && await IsAllGeneralNotificationSettingsOffAsync())
                {
                    return false;
                }

                if (action == FilesSecurityActions.CopyLink && DocSpaceHelper.IsFormsFillingSystemFolder(folder.FolderType))
                {
                    return false;
                }

                if (action is FilesSecurityActions.Copy or FilesSecurityActions.Duplicate && isRoom && folder.ProviderEntry)
                {
                    return false;
                }

                if (folder.FolderType == FolderType.Recent)
                {
                    return false;
                }

                if (action == FilesSecurityActions.EditInternal && folder.FolderType is FolderType.VirtualRooms or FolderType.VirtualDataRoom or FolderType.PublicRoom)
                {
                    return false;
                }

                if (action == FilesSecurityActions.EditExpiration && folder.FolderType is FolderType.FillingFormsRoom)
                {
                    return false;
                }

                if (!isGuest)
                {
                    if (folder.FolderType == FolderType.USER)
                    {
                        return folder.CreateBy == userId &&
                               action is FilesSecurityActions.Create or
                                   FilesSecurityActions.CopyTo or
                                   FilesSecurityActions.MoveTo or
                                   FilesSecurityActions.FillForms or
                                   FilesSecurityActions.CanUseAi;
                    }

                    if (folder.FolderType == FolderType.Archive && action == FilesSecurityActions.MoveTo)
                    {
                        return true;
                    }

                    if (folder.FolderType == FolderType.VirtualRooms && !isUser)
                    {
                        return action is FilesSecurityActions.Create or FilesSecurityActions.MoveTo;
                    }

                    if (folder.FolderType == FolderType.AiAgents && !isUser)
                    {
                        return action is FilesSecurityActions.Create or FilesSecurityActions.MoveTo;
                    }

                    if (folder.FolderType == FolderType.AiHub && !isUser)
                    {
                        return action is FilesSecurityActions.Create;
                    }

                    if (folder.FolderType is FolderType.Forms or FolderType.PrivateRooms && !isUser)
                    {
                        return action is FilesSecurityActions.Create or FilesSecurityActions.MoveTo;
                    }

                    if (folder.FolderType == FolderType.RoomTemplates && !isUser)
                    {
                        return action is FilesSecurityActions.CreateFrom or FilesSecurityActions.MoveTo;
                    }

                    if (folder.FolderType == FolderType.TRASH)
                    {
                        return action == FilesSecurityActions.MoveTo;
                    }

                }
            }
            else if (isAuthenticated)
            {
                if (folder.FolderType == FolderType.VirtualRooms)
                {
                    return true;
                }

                if (folder.FolderType == FolderType.AiAgents)
                {
                    return true;
                }

                if (folder.FolderType == FolderType.AiHub)
                {
                    return true;
                }

                if (folder.FolderType is FolderType.Forms or FolderType.PrivateRooms)
                {
                    return true;
                }

                if (folder.FolderType == FolderType.Archive)
                {
                    return true;

                }
                if (folder.FolderType == FolderType.RoomTemplates)
                {
                    return true;
                }
            }
        }

        if (file is not { IsPdf: true } || e.RootFolderType != FolderType.VirtualRooms)
        {
            switch (action)
            {
                case FilesSecurityActions.ResetFilling:
                case FilesSecurityActions.StopFilling:
                case FilesSecurityActions.StartFilling:
                case FilesSecurityActions.FillingStatus:
                    return false;
            }
        }

        if (file != null && action == FilesSecurityActions.EditAccess && parentFolders.Any(r => r.FolderType is FolderType.InProcessFormFolder or FolderType.ReadyFormFolder))
        {
            return false;
        }

        var inPrivateRoom = isRoom ? folder is { SettingsPrivate: true } : room is { SettingsPrivate: true };
        var inAiHubRoom = isRoom ? folder.FolderType.IsAiHubRoom() : room != null && room.FolderType.IsAiHubRoom();

        // While the end-to-end encrypted rooms app is off, nothing of a private room is listed or served to anybody.
        if (inPrivateRoom && !await privateRoomsGate.IsEnabledAsync())
        {
            return false;
        }

        // The content of an end-to-end encrypted room never leaves it as a copy, whether the room is
        // active or archived, and the server has no clear text to build an index or a vector from.
        if (inPrivateRoom && action is
                FilesSecurityActions.Copy or
                FilesSecurityActions.Duplicate or
                FilesSecurityActions.IndexExport or
                FilesSecurityActions.UseChat or
                FilesSecurityActions.CanUseAi or
                FilesSecurityActions.Vectorization or
                FilesSecurityActions.StartFilling)
        {
            return false;
        }

        // An encrypted file is an opaque blob to the server: a new name, a version comment, a lock, a link, a filter or
        // the form gallery would each need its content or break the keys bound to it. Checked before full access, so
        // the room's owner is refused too.
        if (file is { Encrypted: true } && action is
                FilesSecurityActions.Rename or
                FilesSecurityActions.ReadHistory or
                FilesSecurityActions.EditHistory or
                FilesSecurityActions.Lock or
                FilesSecurityActions.CopyLink or
                FilesSecurityActions.CustomFilter or
                FilesSecurityActions.SubmitToFormGallery)
        {
            return false;
        }

        // Stands before the administrator bypass of the room sections: no one, the portal owner included,
        // changes or duplicates a draft or a submitted copy in a per-form result folder.
        if (file != null &&
            action is
                FilesSecurityActions.Rename or
                FilesSecurityActions.Lock or
                FilesSecurityActions.Move or
                FilesSecurityActions.Duplicate or
                FilesSecurityActions.EditHistory or
                FilesSecurityActions.SubmitToFormGallery or
                FilesSecurityActions.Embed or
                FilesSecurityActions.EditInternal or
                FilesSecurityActions.EditExpiration &&
            parentFolders?.LastOrDefault()?.FolderType is FolderType.FormFillingFolderInProgress or FolderType.FormFillingFolderDone)
        {
            return false;
        }

        switch (e.RootFolderType)
        {
            case FolderType.DEFAULT:
                if (isDocSpaceAdmin)
                {
                    // administrator can work with crashed entries (crash in files_folder_tree)
                    return true;
                }
                break;
            case FolderType.TRASH:
                if (action != FilesSecurityActions.Read && action != FilesSecurityActions.Delete && action != FilesSecurityActions.Move)
                {
                    return false;
                }

                var myTrashId = await globalFolder.GetFolderTrashAsync(daoFactory, userId);
                if (!Equals(myTrashId, 0))
                {
                    return Equals(e.RootId, myTrashId) && (folder == null || action != FilesSecurityActions.Delete || !Equals(e.Id, myTrashId));
                }
                break;
            case FolderType.USER:
                if (isOutsider)
                {
                    return false;
                }
                if (e.RootCreateBy == userId)
                {
                    if (isGuest && action != FilesSecurityActions.Read && action != FilesSecurityActions.Download)
                    {
                        return false;
                    }

                    // user has all right in his folder
                    return true;
                }
                break;
            case FolderType.RoomTemplates:
                if (action is
                    FilesSecurityActions.FillForms or
                    FilesSecurityActions.EditHistory or
                    FilesSecurityActions.ReadHistory or
                    FilesSecurityActions.SubmitToFormGallery or
                    FilesSecurityActions.Lock)
                {
                    return false;
                }

                if (action is FilesSecurityActions.EditAccess && !isRoom)
                {
                    return false;
                }

                if (await HasFullAccessAsync(e, userId, isGuest, isRoom, isUser))
                {
                    return true;
                }
                break;
            case FolderType.VirtualRooms:
            case FolderType.AiAgents:
            case FolderType.AiHub:
            case FolderType.Forms:
            case FolderType.PrivateRooms:
                // The administrator bypass below does not extend to end-to-end encrypted rooms.
                // Membership there means holding a key, so an administrator who was never invited
                // cannot read anything in one and must not be handed access to it by role alone. This
                // skips the bypass rather than denying outright: an administrator who *was* invited
                // falls through to the ordinary share-based checks and keeps their access.
                if (isDocSpaceAdmin && !inPrivateRoom && !inAiHubRoom && folder is not { FolderType: FolderType.Knowledge} && !parentFolders.Any(p => p.FolderType is FolderType.Knowledge))
                {
                    if (action == FilesSecurityActions.Download)
                    {
                        if (e.ProviderEntry)
                        {
                            return true;
                        }

                        if (isRoom)
                        {
                            if (!folder.SettingsDenyDownload)
                            {
                                return true;
                            }
                        }
                        else
                        {
                            if (room is not { SettingsDenyDownload: true })
                            {
                                return true;
                            }
                        }
                    }

                    if (action is FilesSecurityActions.Duplicate or FilesSecurityActions.Copy)
                    {
                        // an administrator may duplicate a whole room, so they must be able to copy
                        // its content as well - otherwise the recursive copy of the room stops on the
                        // first file inside it. The gate is the same as for Download: whichever room
                        // the entry belongs to must not deny downloading.
                        if (isRoom)
                        {
                            if (!folder.SettingsDenyDownload)
                            {
                                return true;
                            }
                        }
                        else
                        {
                            if (room is not { SettingsDenyDownload: true })
                            {
                                return true;
                            }
                        }
                    }

                    switch (action)
                    {
                        case FilesSecurityActions.Read:
                        case FilesSecurityActions.CopySharedLink when e.Shared:
                            return true;
                    }

                    if (isRoom && action is
                            FilesSecurityActions.Move or
                            FilesSecurityActions.Pin or
                            FilesSecurityActions.ChangeOwner or
                            FilesSecurityActions.IndexExport)
                    {
                        return true;
                    }
                }

                if (file != null && action is
                    FilesSecurityActions.FillForms or
                    FilesSecurityActions.Edit or
                    FilesSecurityActions.StartFilling or
                    FilesSecurityActions.FillingStatus or
                    FilesSecurityActions.ResetFilling or
                    FilesSecurityActions.StopFilling or
                    FilesSecurityActions.UpdateXlsx or
                    FilesSecurityActions.SubmitToFormGallery or
                    FilesSecurityActions.CopyLink or
                                     FilesSecurityActions.OpenForm
                    && file is { IsPdf: true })
                {

                    if (action == FilesSecurityActions.FillForms)
                    {
                        var fileParentFolder = parentFolders.LastOrDefault();
                        if (fileParentFolder != null && ((fileParentFolder.FolderType == FolderType.FormFillingFolderInProgress && file.CreateBy != userId) || fileParentFolder.FolderType == FolderType.FormFillingFolderDone))
                        {
                            return false;
                        }
                    }

                    var fileFolder = parentFolders.FirstOrDefault(r => r.IsRoom);

                    if (action == FilesSecurityActions.FillForms && !DocSpaceHelper.IsFillFormsRoom(fileFolder?.FolderType))
                    {
                        return false;
                    }

                    if (fileFolder is { FolderType: FolderType.VirtualDataRoom } && !userId.Equals(ASC.Core.Configuration.Constants.Guest.ID))
                    {
                        var (currentStep, myRoles) = await cacheFileDao.GetUserFormRoles(file.Id, userId);
                        var role = myRoles.FirstOrDefault(r => !r.Submitted);
                        var properties = await cacheFileDao.GetProperties(file.Id);
                        var formFilling = properties?.FormFilling;

                        var userHasFullAccess = await HasFullAccessAsync(e, userId, isGuest, isRoom, isUser);

                        var shareRecord = await GetShareRecordAsync(room, userId, isDocSpaceAdmin, shares);
                        var formShareRecord = await GetCurrentShareAsync(file, userId, isDocSpaceAdmin, shares);

                        var hasFullAccessToForm = userHasFullAccess || shareRecord is { Share: FileShare.ContentCreator or FileShare.RoomManager };

                        var isFillingStoped = formFilling?.FillingStopedDate != null && !DateTime.MinValue.Equals(formFilling?.FillingStopedDate);

                        // A Content creator manages the filling of a form they created or whose filling they started
                        var managesFilling = userHasFullAccess || shareRecord is { Share: FileShare.RoomManager } ||
                            shareRecord is { Share: FileShare.ContentCreator } && (file.CreateBy.Equals(userId) || formFilling?.StartedByUserId == userId);

                        return action switch
                        {
                            FilesSecurityActions.ResetFilling =>
                                managesFilling && formFilling?.StartFilling == true && isFillingStoped,

                            FilesSecurityActions.StopFilling =>
                                managesFilling && formFilling?.StartFilling == true && !isFillingStoped && currentStep > 0,

                            FilesSecurityActions.StartFilling =>
                                hasFullAccessToForm && (formFilling == null || formFilling?.StartFilling == false || formFilling?.StartFilling == null),

                            FilesSecurityActions.FillForms =>
                                (!isFillingStoped && myRoles.Count != 0 && role != null && role.Sequence == currentStep) || (formShareRecord is { Share: FileShare.FillForms } && myRoles.Count == 0),

                            FilesSecurityActions.Edit =>
                                (currentStep == -1 && (hasFullAccessToForm || e.Access is FileShare.Editing)) || formShareRecord is { Share: FileShare.Editing },

                            FilesSecurityActions.FillingStatus =>
                                formFilling?.StartFilling == true,

                            FilesSecurityActions.OpenForm =>
                                (formFilling?.StartFilling == true && role == null) || currentStep == 0 || isFillingStoped || (role != null && role.Sequence != currentStep),

                            _ => false
                        };
                    }
                    if (fileFolder is { FolderType: FolderType.FillingFormsRoom } && !userId.Equals(ASC.Core.Configuration.Constants.Guest.ID))
                    {
                        if (action is FilesSecurityActions.StartFilling or FilesSecurityActions.StopFilling)
                        {
                            var fileParentFolder = parentFolders.LastOrDefault();
                            if (fileParentFolder?.FolderType is FolderType.FormFillingFolderInProgress or FolderType.FormFillingFolderDone)
                            {
                                return false;
                            }
                        }

                        var properties = await cacheFileDao.GetProperties(file.Id);
                        var formFilling = properties?.FormFilling;

                        var userHasFullAccess = await HasFullAccessAsync(e, userId, isGuest, isRoom, isUser);
                        var shareRecord = await GetShareRecordAsync(room, userId, isDocSpaceAdmin, shares);

                        var hasFullAccessToForm = userHasFullAccess || shareRecord is { Share: FileShare.ContentCreator or FileShare.RoomManager };

                        if (action == FilesSecurityActions.StopFilling)
                        {
                            var isOwnOrStartedByUser = shareRecord is { Share: FileShare.ContentCreator } &&
                                (file.CreateBy.Equals(userId) || formFilling?.StartedByUserId == userId);
                            return userHasFullAccess || shareRecord is { Share: FileShare.RoomManager } || isOwnOrStartedByUser;
                        }

                        if (action == FilesSecurityActions.Edit && formFilling?.StartFilling == true && shareRecord is { Share: FileShare.ContentCreator })
                        {
                            return userHasFullAccess || file.CreateBy.Equals(userId) || formFilling.StartedByUserId == userId;
                        }

                        if (action == FilesSecurityActions.UpdateXlsx)
                        {
                            return userHasFullAccess || shareRecord is { Share: FileShare.RoomManager or FileShare.ContentCreator };
                        }

                        if (action == FilesSecurityActions.StartFilling)
                        {
                            return hasFullAccessToForm;
                        }

                        if (action == FilesSecurityActions.FillForms)
                        {
                            return hasFullAccessToForm || shareRecord is { Share: FileShare.FillForms or FileShare.Editing };
                        }

                    }

                    switch (action)
                    {
                        case FilesSecurityActions.ResetFilling:
                        case FilesSecurityActions.StopFilling:
                        case FilesSecurityActions.StartFilling:
                        case FilesSecurityActions.FillingStatus:
                            return false;
                    }
                }
                else if (file is not { IsPdf: true } && action is FilesSecurityActions.OpenForm)
                {
                    return false;
                }

                if (action == FilesSecurityActions.CopyLink && file != null)
                {
                    if (parentFolders.Exists(parent => DocSpaceHelper.IsFormsFillingSystemFolder(parent.FolderType)))
                    {
                        return false;
                    }

                    if (isDocSpaceAdmin && !inAiHubRoom)
                    {
                        return true;
                    }
                }

                if (file != null || folder != null && !isRoom)
                {
                    var fileFolder = parentFolders?.FirstOrDefault(r => r.IsRoom);

                    switch (action)
                    {
                        case FilesSecurityActions.EditInternal when fileFolder?.FolderType is FolderType.VirtualRooms or FolderType.VirtualDataRoom or FolderType.PublicRoom:
                        case FilesSecurityActions.EditExpiration when fileFolder?.FolderType is FolderType.FillingFormsRoom:
                            return false;
                    }
                }

                if (file != null && room is {SettingsPrivate: true} &&
                    action is
                        FilesSecurityActions.Convert or
                        FilesSecurityActions.AskAi or
                        FilesSecurityActions.Embed or
                        FilesSecurityActions.EditAccess or
                        FilesSecurityActions.Copy
                    )
                {
                    return false;
                }

                if (folder is {SettingsPrivate: true} &&
                    action is
                        FilesSecurityActions.Convert or
                        FilesSecurityActions.AskAi or
                        FilesSecurityActions.Embed
                    )
                {
                    return false;
                }

                if (room is {SettingsPrivate: true} && folder is {IsRoom: false} &&
                    action is FilesSecurityActions.EditAccess or
                        FilesSecurityActions.Copy or
                        FilesSecurityActions.CopyTo)
                {
                    return false;
                }

                if (await HasFullAccessAsync(e, userId, isGuest, isRoom, isUser))
                {
                    return true;
                }
                break;
            case FolderType.Archive:
                if (action != FilesSecurityActions.Read &&
                    action != FilesSecurityActions.Delete &&
                    action != FilesSecurityActions.ReadHistory &&
                    action != FilesSecurityActions.Copy &&
                    action != FilesSecurityActions.Move &&
                    action != FilesSecurityActions.Download &&
                    action != FilesSecurityActions.ReadLinks &&
                    action != FilesSecurityActions.IndexExport
                    )
                {
                    return false;
                }

                if (action is FilesSecurityActions.Delete or FilesSecurityActions.Move &&
                    !isRoom)
                {
                    return false;
                }

                // Archiving does not lift what protects an end-to-end encrypted room while it is active:
                // only membership gives access to it, so the administrator bypass is skipped here too.
                if (isDocSpaceAdmin && !inPrivateRoom && folder is not { FolderType: FolderType.Knowledge} && !parentFolders.Any(p => p.FolderType is FolderType.Knowledge))
                {
                    if (action == FilesSecurityActions.Download)
                    {
                        if (e.ProviderEntry)
                        {
                            return true;
                        }

                        if (isRoom)
                        {
                            if (!folder.SettingsDenyDownload)
                            {
                                return true;
                            }
                        }
                        else
                        {
                            if (room is not { SettingsDenyDownload: true })
                            {
                                return true;
                            }
                        }
                    }

                    if (action is FilesSecurityActions.Read or FilesSecurityActions.Copy)
                    {
                        return true;
                    }

                    if (isRoom && action is FilesSecurityActions.Move or FilesSecurityActions.Delete or FilesSecurityActions.IndexExport)
                    {
                        return true;
                    }
                }

                if (await HasFullAccessAsync(e, userId, isGuest, isRoom, isUser))
                {
                    return true;
                }
                break;
            case FolderType.ThirdpartyBackup:
                if (isDocSpaceAdmin)
                {
                    return true;
                }
                break;
            case FolderType.DefaultTemplates:
                if (action is not (FilesSecurityActions.Read or FilesSecurityActions.Rename or FilesSecurityActions.Download))
                {
                    return false;
                }
                break;
        }

        var ace = e.ShareRecord;

        if (ace == null)
        {
            ace = await GetRecordOfEntryAsync(e, userId, isDocSpaceAdmin, isRoom, shares);
        }

        var defaultShare =
            e.RootFolderType switch
            {
                FolderType.VirtualRooms => DefaultVirtualRoomsShare,
                FolderType.USER => DefaultMyShare,
                FolderType.Privacy => DefaultPrivacyShare,
                FolderType.Archive => DefaultArchiveShare,
                FolderType.RoomTemplates => DefaultRoomTemplatesShare,
                FolderType.AiAgents => DefaultAiAgentsShare,
                FolderType.AiHub => DefaultAiHubShare,
                FolderType.Forms => DefaultFormsShare,
                FolderType.PrivateRooms => DefaultPrivateRoomsShare,
                _ => DefaultCommonShare
            };

        e.ShareRecord = ace;
        e.Access = ace?.Share ?? defaultShare;
        e.Access = e.RootFolderType is FolderType.ThirdpartyBackup ? FileShare.Restrict : e.Access;

        // Handing a private room over reveals none of its content: changeFileOwner refuses a new owner who lacks a key of
        // an encrypted file. So a DocSpace admin who is a member may do it, whatever their role there; it is how a room
        // whose owner a directory synchronization disabled, or whose owner was removed, gets a new one. The administrator
        // bypass above stays off for private rooms, so an administrator who is not a member is still refused.
        if (action == FilesSecurityActions.ChangeOwner && isRoom && inPrivateRoom && isDocSpaceAdmin &&
            e.RootFolderType == FolderType.VirtualRooms &&
            ace is { SubjectType: SubjectType.User, Share: not (FileShare.Restrict or FileShare.None) } && ace.Subject == userId)
        {
            return true;
        }

        if (file != null)
        {
            var fileType = FileUtility.GetFileTypeByFileName(file.Title);
            if (fileType is FileType.Pdf or FileType.Spreadsheet)
            {
                if (parentFolders.Exists(parent => parent.FolderType is FolderType.ReadyFormFolder or FolderType.InProcessFormFolder))
                {
                    if (ace is { Share: FileShare.FillForms } && !userId.Equals(file.CreateBy))
                    {
                        return false;
                    }
                }
            }
        }

        if (ace is { SubjectType: SubjectType.ExternalLink or SubjectType.PrimaryExternalLink } && ace.Subject != userId &&
            await externalShare.ValidateRecordAsync(ace, null, isAuthenticated, e) != Status.Ok)
        {
            return false;
        }

        switch (action)
        {
            case FilesSecurityActions.Read:
            case FilesSecurityActions.Pin:
            case FilesSecurityActions.Mute:
            case FilesSecurityActions.CopyLink:
                if (e is Folder<T> { FolderType: FolderType.Knowledge, Access: FileShare.Read or FileShare.None })
                {
                    return false;
                }

                return e.Access != FileShare.Restrict;
            case FilesSecurityActions.Comment:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access is FileShare.ReadWrite or FileShare.Editing or FileShare.Comment or FileShare.Review or FileShare.CustomFilter)
                        {
                            return true;
                        }

                        break;
                    default:
                        if (e.Access is FileShare.Comment or FileShare.Review or FileShare.RoomManager or FileShare.Editing or FileShare.FillForms or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.FillForms:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access is FileShare.FillForms)
                        {
                            return true;
                        }

                        break;
                    default:
                        if (e.Access is FileShare.FillForms or FileShare.RoomManager or FileShare.Editing or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.Review:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access is FileShare.Editing or FileShare.Review)
                        {
                            return true;
                        }

                        break;
                    default:
                        if (e.Access is FileShare.Review or FileShare.RoomManager or FileShare.Editing or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.Convert:
            case FilesSecurityActions.Create:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return e.Access == FileShare.ReadWrite;
                    default:
                        if (e.Access is FileShare.RoomManager or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.Edit:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access is FileShare.Editing or FileShare.ReadWrite)
                        {
                            return true;
                        }

                        break;
                    default:
                        if (isRoom)
                        {
                            if (e.Access is FileShare.RoomManager)
                            {
                                return true;
                            }
                        }
                        else
                        {
                            if (e.Access is FileShare.RoomManager or FileShare.ContentCreator || (e.Access is FileShare.Editing && !MustConvert(e)))
                            {
                                return true;
                            }
                        }
                        break;
                }

                break;
            case FilesSecurityActions.Delete:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access != FileShare.ReadWrite)
                        {
                            return false;
                        }
                        switch (e)
                        {
                            case File<T> file1:
                                return !Equals(default(T), file1.Id) && ace.Level > -1;
                            case Folder<T> folder1:
                                return !Equals(default(T), folder1.Id) && ace.Level > 0;
                        }
                        break;
                    default:
                        if (e.Access == FileShare.RoomManager ||
                            (e.Access == FileShare.ContentCreator && e.CreateBy == authContext.CurrentAccount.ID))
                        {
                            if (file is { RootFolderType: FolderType.VirtualRooms or FolderType.AiHub })
                            {
                                return true;
                            }

                            if (folder is
                                {
                                    RootFolderType: FolderType.VirtualRooms,
                                    FolderType: FolderType.DEFAULT or FolderType.Ai or FolderType.FormFillingFolderDone or FolderType.FormFillingFolderInProgress
                                })
                            {
                                return true;
                            }
                        }

                        if (e.Access == FileShare.ContentCreator && file != null &&
                            parentFolders.LastOrDefault()?.FolderType is FolderType.FormFillingFolderDone or FolderType.FormFillingFolderInProgress)
                        {
                            var fileProperties = await cacheFileDao.GetProperties(file.Id);
                            var formFillingProps = fileProperties?.FormFilling;
                            if (formFillingProps != null && !Equals(formFillingProps.OriginalFormId, default(T)))
                            {
                                var originalForm = await cacheFileDao.GetFileAsync(formFillingProps.OriginalFormId);
                                if (originalForm?.CreateBy == authContext.CurrentAccount.ID)
                                {
                                    return true;
                                }
                            }
                        }

                        if (file != null && e.Access == FileShare.FillForms && e.CreateBy == userId)
                        {
                            var folderDao = daoFactory.GetFolderDao<T>();
                            var parentFolder = await folderDao.GetFolderAsync(file.ParentId);

                            if (parentFolder.FolderType is FolderType.FormFillingFolderDone or FolderType.FormFillingFolderInProgress)
                            {
                                return true;
                            }
                        }

                        break;
                }

                break;
            case FilesSecurityActions.CustomFilter:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access is FileShare.Editing or FileShare.CustomFilter or FileShare.ReadWrite)
                        {
                            return true;
                        }

                        break;
                    default:
                        if (e.Access is FileShare.RoomManager or FileShare.ContentCreator || (e.Access is FileShare.Editing && !MustConvert(e)))
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.EditRoom:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access == FileShare.RoomManager)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.Rename:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return e.Access == FileShare.ReadWrite;
                    default:
                        if (e.Access == FileShare.RoomManager ||
                            (e.Access == FileShare.ContentCreator && e.CreateBy == authContext.CurrentAccount.ID))
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.ReadHistory:
                if (!isAuthenticated)
                {
                    return false;
                }

                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access != FileShare.Restrict)
                        {
                            return true;
                        }

                        break;
                    default:
                        if (e.Access is FileShare.RoomManager or FileShare.Editing or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.Lock:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access is FileShare.RoomManager)
                        {
                            return true;
                        }

                        if (e.Access is FileShare.ContentCreator)
                        {
                            // a page of files has read its locks in one statement already (EntryStatusManager)
                            if (file.LockRead)
                            {
                                return file.LockOwner == null || file.LockOwner == authContext.CurrentAccount.ID;
                            }

                            var tagDao = daoFactory.GetTagDao<T>();
                            var tagLocked = await tagDao.GetTagsAsync(file.Id, FileEntryType.File, TagType.Locked).FirstOrDefaultAsync();

                            return tagLocked == null || tagLocked.Owner == authContext.CurrentAccount.ID;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.EditHistory:
                if (file is { Encrypted: true })
                {
                    return false;
                }

                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access == FileShare.Editing && isAuthenticated)
                        {
                            return true;
                        }

                        break;
                    default:
                        if (e.Access is FileShare.RoomManager or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.MoveTo:
            case FilesSecurityActions.CopyTo:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return e.Access == FileShare.ReadWrite;

                    default:
                        if (e.Access is FileShare.RoomManager or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.Copy:
                if (e.Access == FileShare.Restrict || ace?.Options is { DenyDownload: true })
                {
                    return false;
                }

                if (e.Access != FileShare.Read && e.Access != FileShare.None)
                {
                    return true;
                }

                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (isAuthenticated && !isGuest)
                        {
                            return true;
                        }

                        break;

                    default:
                        if (isRoom)
                        {
                            return !folder.SettingsDenyDownload;
                        }

                        return room is not { SettingsDenyDownload: true };
                }

                break;
            case FilesSecurityActions.Duplicate:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access == FileShare.RoomManager ||
                            (e.Access == FileShare.ContentCreator && e.CreateBy == authContext.CurrentAccount.ID))
                        {
                            return true;
                        }

                        if (isDocSpaceAdmin && isRoom && !inAiHubRoom && (!folder.SettingsDenyDownload || e.Access is not (FileShare.Restrict or FileShare.Read or FileShare.None)))
                        {
                            return true;
                        }
                        break;
                }
                break;
            case FilesSecurityActions.EditExpiration:
            case FilesSecurityActions.EditInternal:
            case FilesSecurityActions.EditAccess:
            case FilesSecurityActions.ReadLinks:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return e.Access == FileShare.ReadWrite;
                    default:
                        if (e.Access == FileShare.RoomManager)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.Move:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        if (e.Access != FileShare.ReadWrite)
                        {
                            return false;
                        }

                        switch (e)
                        {
                            case File<T> file1:
                                return !Equals(default(T), file1.Id) && ace.Level > -1;
                            case Folder<T> folder1:
                                return !Equals(default(T), folder1.Id) && ace.Level > 0;
                        }
                        break;
                    default:
                        if ((e.Access == FileShare.RoomManager ||
                             (e.Access == FileShare.ContentCreator && e.CreateBy == authContext.CurrentAccount.ID))
                            && !isRoom)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.SubmitToFormGallery:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                }

                break;
            case FilesSecurityActions.Download:
                if (e.Access == FileShare.Restrict || ace?.Options is { DenyDownload: true })
                {
                    return false;
                }

                if (e.RootFolderType == FolderType.USER || (e.Access != FileShare.Read && e.Access != FileShare.None))
                {
                    return true;
                }

                if (e.RootFolderType == FolderType.RoomTemplates)
                {
                    return true;
                }

                if (isRoom)
                {
                    return !folder.SettingsDenyDownload;
                }

                return room is not { SettingsDenyDownload: true };
            case FilesSecurityActions.CopySharedLink:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access == FileShare.RoomManager || (e.Access != FileShare.Restrict && e.Shared && ace is { IsLink: true }))
                        {
                            return true;
                        }

                        break;
                }

                break;

            case FilesSecurityActions.Embed:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access == FileShare.RoomManager && ((isRoom && e.FullShared) || file is { FullShared: true }))
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.IndexExport:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access == FileShare.RoomManager)
                        {
                            return true;
                        }

                        break;
                }

                break;
            case FilesSecurityActions.Vectorization:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access == FileShare.RoomManager)
                        {
                            return true;
                        }

                        break;
                }
                break;
            case FilesSecurityActions.AskAi:
                return e.Access != FileShare.Restrict;
            case FilesSecurityActions.UseChat:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access is FileShare.RoomManager or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }
                break;
            case FilesSecurityActions.CanUseAi:
                switch (e.RootFolderType)
                {
                    case FolderType.USER:
                        return false;
                    default:
                        if (e.Access is FileShare.RoomManager or FileShare.ContentCreator)
                        {
                            return true;
                        }

                        break;
                }
                break;
        }

        if (e.Access != FileShare.Restrict &&
            e.CreateBy == userId &&
            (e.FileEntryType == FileEntryType.File || folder.FolderType != FolderType.COMMON) &&
            e.RootFolderType != FolderType.Archive && e.RootFolderType != FolderType.RoomTemplates && e.RootFolderType != FolderType.VirtualRooms && e.RootFolderType != FolderType.AiHub)
        {
            return true;
        }

        if (e.CreateBy == userId)
        {
            e.Access = FileShare.None; //HACK: for client
        }

        return false;

        bool MustConvert(FileEntry entry)
        {
            return entry.FileEntryType == FileEntryType.File && fileUtility.MustConvert(entry.Title);
        }
    }

    public Task<FileShareRecord<T>> GetCurrentShareAsync<T>(FileEntry<T> entry, Guid userId, bool isDocSpaceAdmin, IEnumerable<FileShareRecord<T>> shares = null)
    {
        return GetCurrentShareAsync(entry, userId, isDocSpaceAdmin, shares, null);
    }

    private async Task<FileShareRecord<T>> GetCurrentShareAsync<T>(FileEntry<T> entry, Guid userId, bool isDocSpaceAdmin, EntryShares<T> shares)
    {
        return await GetCurrentShareAsync(entry, userId, isDocSpaceAdmin, await shares.GetAsync(), shares.Subjects);
    }

    private async Task<FileShareRecord<T>> GetCurrentShareAsync<T>(FileEntry<T> entry, Guid userId, bool isDocSpaceAdmin, IEnumerable<FileShareRecord<T>> shares, List<OrderedSubject> knownSubjects)
    {
        FileShareRecord<T> ace;
        var orderedSubjects = await GetOrderedSubjectsForEntryAsync(entry, userId, isDocSpaceAdmin, knownSubjects);
        if (orderedSubjects == null)
        {
            return null;
        }
        shares ??= await GetSharesOfSubjectsAsync(entry, orderedSubjects);

        if (entry.FileEntryType == FileEntryType.File)
        {
            ace = shares
                .OrderBy(r => r.SubjectType == SubjectType.AiProject)
                .ThenBy(r => r, new OrderedSubjectComparer<T>(orderedSubjects))
                .ThenBy(r => r.Level)
                .ThenByDescending(r => r.Share, new FileShareRecord<T>.ShareComparer(entry.RootFolderType))
                .FirstOrDefault();
        }
        else
        {
            ace = shares
                .OrderBy(r => r.SubjectType == SubjectType.AiProject)
                .ThenBy(r => r, new OrderedSubjectComparer<T>(orderedSubjects))
                .ThenBy(r => r.Level)
                .ThenBy(r => r.Share, new FileShareRecord<T>.ShareComparer(entry.RootFolderType))
                .FirstOrDefault();
        }

        if (ace == null || entry.RootFolderType is FolderType.VirtualRooms or FolderType.AiHub)
        {
            // share on parent folders
            var parentAce = shares.Where(r => (Equals(r.ParentId, entry.Id) || Equals(r.ParentId, entry.ParentId) || Equals(r.EntryId, entry.ParentId)) && r.EntryType == FileEntryType.Folder)
                .OrderBy(r => r.SubjectType == SubjectType.AiProject)
                .ThenBy(r => r, new OrderedSubjectComparer<T>(orderedSubjects))
                .ThenBy(r => r.Level)
                .ThenBy(r => r.Share, new FileShareRecord<T>.ShareComparer(entry.RootFolderType))
                .FirstOrDefault();

            if (parentAce != null)
            {
                ace = parentAce;
            }
        }

        return ace;
    }

    public async Task ShareAsync<T>(T entryId, FileEntryType entryType, Guid @for, FileShare share, SubjectType subjectType = default, FileShareOptions options = null, Guid? owner = null)
    {
        var securityDao = daoFactory.GetSecurityDao<T>();
        var r = new FileShareRecord<T>
        {
            TenantId = tenantManager.GetCurrentTenantId(),
            EntryId = entryId,
            EntryType = entryType,
            Subject = @for,
            Owner = owner ?? authContext.CurrentAccount.ID,
            Share = share,
            SubjectType = subjectType,
            Options = options
        };

        await securityDao.SetShareAsync(r);
    }

    /// <summary>
    /// The share records of <paramref name="subjects"/>, the subjects of the calling account with or without the links
    /// available to it. A listing of rooms and the listing of what is shared with the account read them, the DTO
    /// helper of a rooms listing asks for them right after (<see cref="GetUserRecordsAsync"/>), and a start page makes
    /// several such listings for one account: while a request is served, they come from the read one of its
    /// listings has made when that read covers the subjects (<see cref="SubjectRecordsMemo"/>).
    /// </summary>
    private Task<List<FileShareRecord<string>>> GetListedRecordsAsync(HashSet<Guid> subjects)
    {
        _readListedRecords ??= ReadListedRecordsAsync;

        return listedRecords.GetAsync(tenantManager.GetCurrentTenantId(), subjects, _readListedRecords);
    }

    private Func<HashSet<Guid>, Task<List<FileShareRecord<string>>>> _readListedRecords;

    private async Task<List<FileShareRecord<string>>> ReadListedRecordsAsync(HashSet<Guid> subjects)
    {
        return await daoFactory.GetSecurityDao<string>().GetSharesAsync(subjects).ToListAsync();
    }

    public async Task<IEnumerable<FileShareRecord<T>>> GetSharesAsync<T>(FileEntry<T> entry, HashSet<Guid> subjects = null, bool includeAiProjectAccess = false)
    {
        return await daoFactory.GetSecurityDao<T>().GetSharesAsync(entry, subjects, includeAiProjectAccess);
    }

    public IAsyncEnumerable<FileShareRecord<T>> GetPureSharesAsync<T>(FileEntry<T> entry, IEnumerable<Guid> subjects)
    {
        return daoFactory.GetSecurityDao<T>().GetPureSharesAsync(entry, subjects);
    }

    public Task<bool> IsPublicAsync<T>(FileEntry<T> entry)
    {
        return daoFactory.GetSecurityDao<T>().IsPublicAsync(entry);
    }

    public IAsyncEnumerable<FileShareRecord<T>> GetPureSharesAsync<T>(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status, string text, int offset = 0, int count = -1)
    {
        return daoFactory.GetSecurityDao<T>().GetPureSharesAsync(entry, filterType, status, text, offset, count);
    }

    public Task<int> GetPureSharesCountAsync<T>(FileEntry<T> entry, ShareFilterType filterType, EmployeeActivationStatus? status, string text)
    {
        return daoFactory.GetSecurityDao<T>().GetPureSharesCountAsync(entry, filterType, status, text);
    }

    public async IAsyncEnumerable<FileEntry> GetSharesForMeAsync(FilterType filterType, bool subjectGroup, Guid subjectID, Guid sharedBy, string searchText = "", string[] extension = null, bool searchInContent = false, bool withSubfolders = false,
        MetadataFilter metadataFilter = null)
    {
        var orderedSubjects = await GetUserOrderedSubjectsAsync(authContext.CurrentAccount.ID, true);
        List<FileShareRecord<int>> recordsInternal = [];
        List<FileShareRecord<string>> recordsThirdParty = [];

        // without a sharer to select by, these are the records the listings of rooms read for the same subjects
        var records = sharedBy == Guid.Empty
            ? await GetListedRecordsAsync(orderedSubjects.Select(s => s.Subject).ToHashSet())
            : await daoFactory.GetSecurityDao<string>().GetSharesAsync(orderedSubjects.Select(s => s.Subject), sharedBy).ToListAsync();

        foreach (var r in records)
        {
            if (int.TryParse(r.EntryId, out _))
            {
                recordsInternal.Add(r.MapToFileShareRecordInternal());
            }
            else
            {
                recordsThirdParty.Add(r);
            }
        }


        var firstTask = recordsInternal.Count == 0 ?
            ValueTask.FromResult(new List<FileEntry>(0)) :
            GetSharesForMeAsync(recordsInternal, orderedSubjects, filterType, subjectGroup, subjectID, searchText, extension, searchInContent, withSubfolders, metadataFilter).ToListAsync();

        // the third-party entries never carry metadata, so with a metadata filter the providers are not asked at all
        var secondTask = recordsThirdParty.Count == 0 || metadataFilter is { IsEmpty: false } ?
            ValueTask.FromResult(new List<FileEntry>(0)) :
            GetSharesForMeAsync(recordsThirdParty, orderedSubjects, filterType, subjectGroup, subjectID, searchText, extension, searchInContent, withSubfolders).ToListAsync();

        foreach (var items in await Task.WhenAll(firstTask.AsTask(), secondTask.AsTask()))
        {
            foreach (var item in items)
            {
                yield return item;
            }
        }
    }

    public async Task<List<FileEntry>> GetVirtualRoomsAsync(
        IEnumerable<FilterType> filterTypes,
        Guid subjectId,
        string searchText,
        bool searchInContent,
        bool withSubfolders,
        SearchArea searchArea,
        bool withoutTags,
        IEnumerable<string> tagNames,
        bool excludeSubject,
        ProviderFilter provider,
        Guid subjectOwnerId,
        QuotaFilter quotaFilter,
        StorageFilter storageFilter,
        int? groupId = null,
        RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None,
        bool withAiFolder = false,
        MetadataFilter metadataFilter = null,
        Folder<int> listedFolder = null,
        bool marksOfThePageLater = false,
        bool matchAllTags = false,
        RoomsPage roomsPage = null)
    {
        var securityDao = daoFactory.GetSecurityDao<string>();

        var subjectEntries = subjectId != Guid.Empty
            ? await securityDao.GetSharesAsync([subjectId]).Where(r => r.EntryType == FileEntryType.Folder).Select(r => r.EntryId.ToString()).ToListAsync()
            : null;

        var isAdmin = await fileSecurityCommon.IsDocSpaceAdministratorAsync(authContext.CurrentAccount.ID);

        List<OrderedSubject> currentUserOrderedSubjects = [];
        var userType = await userManager.GetUserTypeAsync(authContext.CurrentAccount.ID);

        if (searchArea is not (SearchArea.Templates or SearchArea.FormTemplates) || userType == EmployeeType.RoomAdmin || userType == EmployeeType.DocSpaceAdmin)
        {
            currentUserOrderedSubjects = await GetUserOrderedSubjectsAsync(authContext.CurrentAccount.ID, searchArea is SearchArea.Active or SearchArea.Any or SearchArea.Forms && !isAdmin);
        }

        var currentUserSubjects = currentUserOrderedSubjects.Select(x => x.Subject).ToHashSet();
        var currentUsersAllRecords = await GetListedRecordsAsync(currentUserSubjects);

        var currentUsersRecords = currentUsersAllRecords.Where(x => x.EntryType == FileEntryType.Folder).ToList();

        var internalRoomsRecords = new Dictionary<int, FileShareRecord<int>>();
        var thirdPartyRoomsRecords = new Dictionary<string, FileShareRecord<string>>();

        var recordGroup = currentUsersRecords.GroupBy(r => new { r.EntryId, r.EntryType }, (_, group) => new
        {
            firstRecord = group.OrderBy(r => r, new OrderedSubjectComparer<string>(currentUserOrderedSubjects))
                .ThenByDescending(r => r.Share, new FileShareRecord<string>.ShareComparer(FolderType.VirtualRooms))
                .First()
        });

        foreach (var record in recordGroup.Select(r => r.firstRecord))
        {
            if (int.TryParse(record.EntryId, out var roomId))
            {
                internalRoomsRecords.TryAdd(roomId, new FileShareRecord<int>
                {
                    TenantId = record.TenantId,
                    EntryId = roomId,
                    EntryType = record.EntryType,
                    SubjectType = record.SubjectType,
                    Subject = record.Subject,
                    Owner = record.Owner,
                    Share = record.Share,
                    Options = record.Options,
                    Level = record.Level
                });
            }
            else
            {
                thirdPartyRoomsRecords.TryAdd(record.EntryId, record);
            }
        }

        // The private rooms section is a view of the rooms tree. A client that asks for the Rooms area with the private
        // filter means this section: the web client still builds it that way.
        if (searchArea == SearchArea.Active && privacyFilter == RoomPrivacyFilter.Private)
        {
            searchArea = SearchArea.PrivateRooms;
        }

        privacyFilter = searchArea switch
        {
            SearchArea.PrivateRooms => RoomPrivacyFilter.Private,
            SearchArea.Active => RoomPrivacyFilter.NotPrivate,
            _ => privacyFilter
        };

        if (searchArea == SearchArea.AiHub)
        {
            withSubfolders = false;
        }

        var rooms = isAdmin && searchArea is not (SearchArea.Templates or SearchArea.FormTemplates)
            ? await GetAllVirtualRoomsAsync(filterTypes, subjectId, searchText, searchInContent, withSubfolders, searchArea, withoutTags, tagNames, excludeSubject, provider,
                subjectOwnerId, subjectEntries, quotaFilter, storageFilter, internalRoomsRecords, thirdPartyRoomsRecords, groupId, privacyFilter, withAiFolder, metadataFilter, listedFolder, marksOfThePageLater, matchAllTags, roomsPage)
            : await GetVirtualRoomsForMeAsync(filterTypes, subjectId, searchText, searchInContent, withSubfolders, searchArea, withoutTags, tagNames, excludeSubject, provider,
                subjectOwnerId, subjectEntries, storageFilter, internalRoomsRecords, thirdPartyRoomsRecords, groupId, privacyFilter, withAiFolder, metadataFilter, listedFolder, marksOfThePageLater, matchAllTags);

        // While the end-to-end encrypted rooms app is off, no area and no filter lists a private room, and nothing that
        // lies in one (a search with subfolders). The state of the app is asked only for a page that holds such an
        // entry or one that may lie in a private room: the other pages are listed alike in both states.
        if (rooms.Exists(e => e is FileEntry<int> entry && !PrivateRoomsGate.IsKnownOutsidePrivateRooms(entry, null)) && !await privateRoomsGate.IsEnabledAsync())
        {
            var cacheFolderDao = daoFactory.GetCacheFolderDao<int>();
            rooms = await rooms.ToAsyncEnumerable()
                .Where(async (e, _) => e is not FileEntry<int> entry || !await DocSpaceHelper.IsOrLocatedInPrivateRoomAsync(entry, cacheFolderDao))
                .ToListAsync();
        }

        return rooms;
    }

    public async Task<List<FileEntry>> GetAiHubRootProjectsAsync()
    {
        const int projectsCount = 5;

        var userId = authContext.CurrentAccount.ID;

        var pinnedIds = await daoFactory.GetTagDao<int>().GetTagsAsync(userId, 0, TagType.Pin)
            .Where(t => t.EntryType == FileEntryType.Folder && t.EntryId is int)
            .Select(t => (int)t.EntryId)
            .ToHashSetAsync();

        var aiHubId = await globalFolder.GetFolderAiHubAsync(daoFactory);

        var projects = await daoFactory.GetFolderDao<int>()
            .GetAiHubRootProjectsAsync(pinnedIds, aiHubId, userId, projectsCount)
            .ToListAsync();

        foreach (var project in projects)
        {
            project.Access = project.ShareRecord?.Share ?? FileShare.None;
            project.Pinned = pinnedIds.Contains(project.Id);
            project.IsFavorite = false;
            project.Tags = [];
        }

        return [.. projects];
    }

    // FillingFormsRoom rooms physically live under VirtualRooms but are surfaced in the separate Forms
    // section, so they are split by the room's own folder type: excluded from the Rooms (Active) listing
    // and shown only in Forms. The same split applies to room templates: they all physically live under
    // the RoomTemplates root, so FillingFormsRoom templates (including ones created before the split) are
    // excluded from the Rooms templates listing and shown only in the Forms templates listing.
    // Private rooms are split off from Rooms the same way, by their own setting.
    // Non-room entries (subfolders) are never affected.
    private static bool MatchesFormsSplit<T>(Folder<T> room, SearchArea searchArea)
    {
        if (!room.IsRoom)
        {
            return true;
        }

        return searchArea.MatchesRoom(room);
    }

    private async Task<List<FileEntry>> GetAllVirtualRoomsAsync(
        IEnumerable<FilterType> filterTypes,
        Guid subjectId,
        string search,
        bool searchInContent,
        bool withSubfolders,
        SearchArea searchArea,
        bool withoutTags,
        IEnumerable<string> tagNames,
        bool excludeSubject,
        ProviderFilter provider,
        Guid subjectOwnerId,
        IEnumerable<string> subjectEntries,
        QuotaFilter quotaFilter,
        StorageFilter storageFilter,
        Dictionary<int, FileShareRecord<int>> internalRecords,
        Dictionary<string, FileShareRecord<string>> thirdPartyRecords,
        int? groupId,
        RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None,
        bool withAiFolder = false,
        MetadataFilter metadataFilter = null,
        Folder<int> listedFolder = null,
        bool marksOfThePageLater = false,
        bool matchAllTags = false,
        RoomsPage roomsPage = null)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var folderThirdPartyDao = daoFactory.GetFolderDao<string>();
        var fileDao = daoFactory.GetFileDao<int>();
        var fileThirdPartyDao = daoFactory.GetFileDao<string>();
        var entries = new List<FileEntry>();

        var rootFoldersIds = searchArea switch
        {
            SearchArea.Active => [await globalFolder.GetFolderVirtualRoomsAsync(daoFactory)],
            SearchArea.Archive => [await globalFolder.GetFolderArchiveAsync(daoFactory)],
            SearchArea.Templates => [await globalFolder.GetFolderRoomTemplatesAsync(daoFactory)],
            SearchArea.AiAgents => [await globalFolder.GetFolderAiAgentsAsync(daoFactory)],
            SearchArea.AiHub => [await globalFolder.GetFolderAiHubAsync(daoFactory)],
            SearchArea.Forms or SearchArea.PrivateRooms => [await globalFolder.GetFolderVirtualRoomsAsync(daoFactory)],
            SearchArea.FormTemplates => [await globalFolder.GetFolderRoomTemplatesAsync(daoFactory)],
            _ => new[] { await globalFolder.GetFolderVirtualRoomsAsync(daoFactory), await globalFolder.GetFolderArchiveAsync(daoFactory) }
        };

        var currentUserId = authContext.CurrentAccount.ID;

        // The Forms section holds the form filling rooms alone, and they lie among all the rooms of the portal: without
        // subfolders the other rooms are left in the database instead of being read and dropped by the split below.
        FolderType? roomTypeOnly = !withSubfolders && searchArea == SearchArea.Forms ? FolderType.FillingFormsRoom : null;

        // A page of the Rooms section sorted by a date is cut by the database (RoomsPage): the rooms that can stand on
        // the page are read, with the conditions the list read whole applies below, and the totals are counted there.
        // The section holds no private room, so the conditions left for a private one have nothing to decide.
        var pageByDatabase = roomsPage != null && !withSubfolders && searchArea == SearchArea.Active && privacyFilter == RoomPrivacyFilter.NotPrivate
                             && storageFilter != StorageFilter.ThirdParty;

        List<Folder<int>> roomsEntries;

        if (pageByDatabase)
        {
            var pinnedIds = (await daoFactory.GetTagDao<int>().GetPinnedStoredIdsAsync(currentUserId))
                .Select(id => int.TryParse(id, out var roomId) ? roomId : 0)
                .Where(id => id > 0)
                .ToList();
            var aiHubRooms = internalRecords.Where(r => r.Value.Share != FileShare.Restrict).Select(r => r.Key).ToList();

            roomsEntries = await folderDao.GetRoomsPageAsync(roomsPage, rootFoldersIds, filterTypes, tagNames, subjectId, search, withoutTags, excludeSubject, provider, subjectOwnerId, subjectEntries,
                quotaFilter, groupId, withAiFolder, metadataFilter, matchAllTags, currentUserId, aiHubRooms, pinnedIds);
        }
        else
        {
            roomsEntries = storageFilter == StorageFilter.ThirdParty ?
                [] :
                await folderDao.GetRoomsAsync(rootFoldersIds, filterTypes, tagNames, subjectId, search, withSubfolders, withoutTags, excludeSubject, provider, subjectOwnerId, subjectEntries, quotaFilter, groupId, privacyFilter, withAiFolder, metadataFilter, shareFlagsLater: marksOfThePageLater, roomTypeOnly: roomTypeOnly, matchAllTags: matchAllTags)
                    .Where(r => withSubfolders || r.IsRoom)
                    .Where(r => MatchesFormsSplit(r, searchArea))
                    // This is the administrator's view, which otherwise lists every room in the portal.
                    // That bypass does not extend to end-to-end encrypted rooms: membership there means
                    // holding a key, so an administrator who was never invited cannot read anything in one
                    // and has no business seeing it listed either.
                    .Where(r => !r.SettingsPrivate || r.CreateBy == currentUserId || internalRecords.ContainsKey(r.Id))
                    .Where(r => !r.FolderType.IsAiHubRoom() || r.CreateBy == currentUserId ||
                                internalRecords.TryGetValue(r.Id, out var record) && record.Share != FileShare.Restrict)
                    .ToListAsync();
        }

        // the metadata values are stored for the internal entries only, so a provider based room can never
        // match the filter: it is excluded instead of being returned unfiltered
        var thirdPartyRoomsEntries = storageFilter == StorageFilter.Internal || privacyFilter == RoomPrivacyFilter.Private || withAiFolder || metadataFilter is { IsEmpty: false } ?
            [] :
            await folderThirdPartyDao.GetProviderBasedRoomsAsync(searchArea, filterTypes, tagNames, subjectId, search, withoutTags, excludeSubject, provider, subjectOwnerId, subjectEntries, groupId, matchAllTags)
                .Where(r => withSubfolders || r.IsRoom)
                .Distinct()
                .ToListAsync();

        if (pageByDatabase)
        {
            // the provider based rooms are read whole and counted as the listing counts a list read whole
            roomsPage.Total += thirdPartyRoomsEntries.Count;
            roomsPage.FilesCount += thirdPartyRoomsEntries.Sum(r => r.FilesCount);
            roomsPage.FoldersCount += thirdPartyRoomsEntries.Sum(r => r.FoldersCount + 1);
            roomsPage.Applied = true;
        }

        entries.AddRange(roomsEntries.Select(x => SetRecord(x, internalRecords)));
        entries.AddRange(thirdPartyRoomsEntries.Select(x => SetRecord(x, thirdPartyRecords)));

        if (withSubfolders && (filterTypes == null || !filterTypes.Contains(FilterType.FoldersOnly)))
        {
            List<File<int>> files;
            List<File<string>> thirdPartyFiles;

            if (!string.IsNullOrEmpty(search))
            {
                files = await fileDao.GetFilesAsync(roomsEntries.Select(r => r.Id), FilterType.None, false, Guid.Empty, search, null, searchInContent).ToListAsync();
                thirdPartyFiles = await fileThirdPartyDao.GetFilesAsync(thirdPartyRoomsEntries.Select(f => f.Id), FilterType.None, false, Guid.Empty, search, null, searchInContent).ToListAsync();
            }
            else
            {
                files = await fileDao.GetFilesAsync(roomsEntries.Where(r => r.IsRoom).Select(r => r.Id), FilterType.None, false, Guid.Empty, search, null, searchInContent).ToListAsync();
                thirdPartyFiles = await fileThirdPartyDao.GetFilesAsync(thirdPartyRoomsEntries.Select(r => r.Id), FilterType.None, false, Guid.Empty, search, null, searchInContent).ToListAsync();
            }

            entries.AddRange(files);
            entries.AddRange(thirdPartyFiles);
        }

        var t1 = marksOfThePageLater ? SetPinAsync(roomsEntries) : SetTagsAndPinAsync(roomsEntries, listedFolder);
        var t2 = SetTagsAndPinAsync(thirdPartyRoomsEntries);

        await Task.WhenAll(t1, t2);

        return entries;

        Folder<T> SetRecord<T>(Folder<T> folder, IReadOnlyDictionary<T, FileShareRecord<T>> records)
        {
            if (records.TryGetValue(folder.Id, out var record))
            {
                folder.ShareRecord = record;
                folder.Access = record.Share;
            }
            else
            {
                folder.Access = FileShare.None;
                folder.ShareRecord = new FileShareRecord<T>
                {
                    EntryId = folder.Id,
                    EntryType = FileEntryType.Folder,
                    Share = FileShare.None,
                    SubjectType = SubjectType.User,
                    Subject = authContext.CurrentAccount.ID
                };
            }

            return folder;
        }
    }


    private async Task<List<FileEntry>> GetVirtualRoomsForMeAsync(
        IEnumerable<FilterType> filterTypes,
        Guid subjectId,
        string search,
        bool searchInContent,
        bool withSubfolders,
        SearchArea searchArea,
        bool withoutTags,
        IEnumerable<string> tagNames,
        bool excludeSubject,
        ProviderFilter provider,
        Guid subjectOwnerId,
        IEnumerable<string> subjectEntries,
        StorageFilter storageFilter,
        Dictionary<int, FileShareRecord<int>> internalRecords,
        Dictionary<string, FileShareRecord<string>> thirdPartyRecords,
        int? groupId = null,
        RoomPrivacyFilter privacyFilter = RoomPrivacyFilter.None,
        bool withAiFolder = false,
        MetadataFilter metadataFilter = null,
        Folder<int> listedFolder = null,
        bool marksOfThePageLater = false,
        bool matchAllTags = false)
    {
        var folderDao = daoFactory.GetFolderDao<int>();
        var folderThirdPartyDao = daoFactory.GetFolderDao<string>();
        var fileDao = daoFactory.GetFileDao<int>();
        var thirdPartyFileDao = daoFactory.GetFileDao<string>();
        var entries = new List<FileEntry>();

        var rootFoldersIds = searchArea switch
        {
            SearchArea.Active => [await globalFolder.GetFolderVirtualRoomsAsync(daoFactory)],
            SearchArea.Archive => [await globalFolder.GetFolderArchiveAsync(daoFactory)],
            SearchArea.Templates => [await globalFolder.GetFolderRoomTemplatesAsync(daoFactory)],
            SearchArea.AiAgents => [await globalFolder.GetFolderAiAgentsAsync(daoFactory)],
            SearchArea.AiHub => [await globalFolder.GetFolderAiHubAsync(daoFactory)],
            SearchArea.Forms or SearchArea.PrivateRooms => [await globalFolder.GetFolderVirtualRoomsAsync(daoFactory)],
            SearchArea.FormTemplates => [await globalFolder.GetFolderRoomTemplatesAsync(daoFactory)],
            _ => new[] { await globalFolder.GetFolderVirtualRoomsAsync(daoFactory), await globalFolder.GetFolderArchiveAsync(daoFactory) }
        };

        var excludeAiProjectContent = withSubfolders && searchArea is SearchArea.Any or SearchArea.AiHub;

        // Read by its id, an archived room does not use a link remembered while it was active: listed by it, the room would show read rights its own page refuses. It is left out of the records the query starts from, so its subfolders and files are not listed either.
        IEnumerable<int> roomIds = internalRecords.Keys;
        var idsByLink = searchArea == SearchArea.Any && storageFilter != StorageFilter.ThirdParty
            ? internalRecords.Where(r => r.Value.IsLink).Select(r => r.Key).ToList()
            : [];

        if (idsByLink.Count > 0)
        {
            var archivedByLink = await folderDao.GetFoldersAsync(idsByLink, checkShare: false)
                .Where(IsArchivedOfAnother)
                .Select(f => f.Id)
                .ToHashSetAsync();

            roomIds = internalRecords.Keys.Where(id => !archivedByLink.Contains(id)).ToList();
        }

        var rooms = storageFilter == StorageFilter.ThirdParty
            ? []
            : await folderDao.GetRoomsAsync(roomIds, filterTypes, tagNames, subjectId, search, withSubfolders, withoutTags, excludeSubject, provider, subjectOwnerId, subjectEntries, rootFoldersIds, groupId, privacyFilter, withAiFolder, metadataFilter,
                    excludeAiProjectContent, marksOfThePageLater, matchAllTags)
                .Where(r => withSubfolders || r.IsRoom)
                .Where(r => MatchesFormsSplit(r, searchArea))
                .Where(r => Filter(r, internalRecords))
                .ToListAsync();

        // the metadata values are stored for the internal entries only, so a provider based room can never
        // match the filter: it is excluded instead of being returned unfiltered
        var thirdPartyRooms = storageFilter == StorageFilter.Internal || privacyFilter == RoomPrivacyFilter.Private || withAiFolder || metadataFilter is { IsEmpty: false }
            ? []
            : await folderThirdPartyDao.GetProviderBasedRoomsAsync(searchArea, thirdPartyRecords.Keys, filterTypes, tagNames, subjectId, search, withoutTags, excludeSubject, provider, subjectOwnerId, subjectEntries, groupId, matchAllTags)
                .Where(r => withSubfolders || r.IsRoom)
                .Where(r => !IsArchivedOfAnother(r) || thirdPartyRecords.GetValueOrDefault(r.Id) is not { IsLink: true })
                .Where(r => Filter(r, thirdPartyRecords))
                .Distinct()
                .ToListAsync();

        if (withSubfolders && (filterTypes == null || !filterTypes.Contains(FilterType.FoldersOnly)))
        {
            var filesParents = excludeAiProjectContent ? rooms.Where(r => r.FolderType != FolderType.AiProjectRoom) : rooms;
            var files = await fileDao.GetFilesAsync(filesParents.Select(r => r.Id), FilterType.None, false, Guid.Empty, search, null, searchInContent).ToListAsync();
            var thirdPartyFiles = await thirdPartyFileDao.GetFilesAsync(thirdPartyRooms.Select(r => r.Id), FilterType.None, false, Guid.Empty, search, null, searchInContent)
                .ToListAsync();

            entries.AddRange(files.Where(f => Filter(f, internalRecords)));
            entries.AddRange(thirdPartyFiles.Where(f => Filter(f, thirdPartyRecords)));
        }

        var t1 = marksOfThePageLater ? SetPinAsync(rooms) : SetTagsAndPinAsync(rooms, listedFolder);
        var t2 = SetTagsAndPinAsync(thirdPartyRooms);

        await Task.WhenAll(t1, t2);

        entries.AddRange(rooms);
        entries.AddRange(thirdPartyRooms);

        return entries;

        bool IsArchivedOfAnother<T>(Folder<T> folder)
        {
            return folder.RootFolderType == FolderType.Archive && folder.CreateBy != authContext.CurrentAccount.ID;
        }

        bool Filter<T>(FileEntry<T> entry, IReadOnlyDictionary<T, FileShareRecord<T>> records)
        {
            var id = entry.FileEntryType == FileEntryType.Folder ? entry.Id : entry.ParentId;
            var record = records.GetValueOrDefault(id);

            switch (searchArea)
            {
                case SearchArea.Archive when entry.RootFolderType == FolderType.Archive:
                case SearchArea.Templates when entry.RootFolderType == FolderType.RoomTemplates:
                case SearchArea.FormTemplates when entry.RootFolderType == FolderType.RoomTemplates:
                    {
                        if (entry.CreateBy != authContext.CurrentAccount.ID)
                        {
                            entry.ShareRecord = record;
                            entry.Access = record?.Share ?? FileShare.None;
                        }
                        return true;
                    }
                case SearchArea.Active when entry.RootFolderType == FolderType.VirtualRooms:
                case SearchArea.Any when entry.RootFolderType is FolderType.VirtualRooms or FolderType.Archive or FolderType.AiAgents or FolderType.AiHub:
                case SearchArea.AiAgents when entry.RootFolderType == FolderType.AiAgents:
                case SearchArea.AiHub when entry.RootFolderType == FolderType.AiHub:
                case SearchArea.Forms when entry.RootFolderType == FolderType.VirtualRooms:
                case SearchArea.PrivateRooms when entry.RootFolderType == FolderType.VirtualRooms:
                    {
                        entry.ShareRecord = record;
                        entry.Access = record?.Share ?? FileShare.None;
                        return true;
                    }
                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// Sets the marks of the rooms of a page for a list read with <c>marksOfThePageLater</c>: the tags, the pins, the
    /// new-room marks and the favorite marks of the internal rooms the page holds, and the favorite mark of the listed
    /// folder, by the read a whole list gets them with; and the share flags of those rooms, which such a list reads
    /// without (<see cref="ISecurityDao{T}.SetFolderShareFlagsAsync"/>).
    /// </summary>
    public Task SetRoomMarksOfThePageAsync(IEnumerable<FileEntry> page, Folder<int> listedFolder)
    {
        var rooms = page.OfType<Folder<int>>().ToList();

        return Task.WhenAll(
            SetTagsAndPinAsync(rooms, listedFolder),
            daoFactory.GetSecurityDao<int>().SetFolderShareFlagsAsync(rooms));
    }

    /// <summary>
    /// Sets the pins of the calling account alone, which the sort needs before the page is cut. The tags and the
    /// favorite marks follow for the page (<see cref="SetRoomMarksOfThePageAsync"/>).
    /// </summary>
    private async Task SetPinAsync(List<Folder<int>> rooms)
    {
        if (rooms.Count == 0)
        {
            return;
        }

        var pinned = await daoFactory.GetTagDao<int>().GetPinnedAsync(authContext.CurrentAccount.ID, rooms);

        foreach (var room in rooms)
        {
            if (pinned.Contains(room.Id))
            {
                room.Pinned = true;
            }
        }
    }

    /// <summary>
    /// Sets the tags of the rooms, the pins and favorite marks the calling account put on them and the new-room marks
    /// it holds, with one read of the tag DAO for the list. A second read, sent next to it, answers the favorite mark
    /// of the listed folder, when there is a room to read for; without one the folder is left for the caller that shows it.
    /// </summary>
    private async Task SetTagsAndPinAsync<T>(List<Folder<T>> entries, Folder<T> listedFolder = null)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var tagDao = daoFactory.GetTagDao<T>();
        var account = authContext.CurrentAccount.ID;
        var withListedFolder = listedFolder != null && listedFolder.NeedsFavoriteCheck(account);

        // The favorite mark of the listed folder is asked apart from the marks of the rooms. A section root carries a
        // "new" mark per account, and with its id among those of the rooms MySQL went through every tag of the portal
        // and the links of each instead of the links of the listed rooms.
        var marksTask = tagDao.GetMarksAsync(account, _roomTagTypes, _roomMarksOfTheAccount, _roomMarksHeldByTheAccount, entries).ToListAsync().AsTask();
        var listedFolderMarksTask = withListedFolder
            ? tagDao.GetMarksAsync(account, [], _listedFolderMarksOfTheAccount, [], [listedFolder]).ToListAsync().AsTask()
            : Task.FromResult(new List<Tag>());

        await Task.WhenAll(marksTask, listedFolderMarksTask);

        var marks = await marksTask;

        var tags = marks.Where(t => t.Type == TagType.Custom).ToLookup(t => (T)t.EntryId);
        var pinned = marks.Where(t => t.Type == TagType.Pin).Select(t => (T)t.EntryId).ToHashSet();
        var favorites = marks.Where(t => t.Type == TagType.Favorite).Select(t => (T)t.EntryId).ToHashSet();
        var newRooms = marks.Where(t => t.Type == TagType.NewRoom).Select(t => (T)t.EntryId).ToHashSet();

        foreach (var room in entries)
        {
            room.Tags = tags[room.Id];

            if (pinned.Contains(room.Id))
            {
                room.Pinned = true;
            }

            // The mark is reported only while its account holds the room: a change of a portal group ends that without
            // touching the room or the mark, and a DocSpace admin goes on listing the room
            if (newRooms.Contains(room.Id) && room.CreateBy != account && IsInvitation(room.ShareRecord))
            {
                room.NewRoom = true;
            }

            // The favorite mark the account put on the room comes with its pin, by the same rule: the account made
            // the link. The room keeps the answer, so the DTO of the room does not read the mark again.
            if (room.NeedsFavoriteCheck(account))
            {
                room.FavoriteCheckedFor = account;

                if (favorites.Contains(room.Id))
                {
                    room.IsFavorite = true;
                }
            }
        }

        if (withListedFolder)
        {
            listedFolder.FavoriteCheckedFor = account;

            if ((await listedFolderMarksTask).Exists(t => t.Type == TagType.Favorite))
            {
                listedFolder.IsFavorite = true;
            }
        }
    }

    /// <summary>
    /// Whether the calling account holds the room by an invitation of its own or of a group of it. The owner of the
    /// room, a DocSpace admin who only sees it and a visitor through an external link do not.
    /// </summary>
    public async Task<bool> IsInvitedToRoomAsync<T>(Folder<T> room)
    {
        var account = authContext.CurrentAccount.ID;

        return room.CreateBy != account && await GetPureSharesAsync(room, await GetUserSubjectsAsync(account)).AnyAsync(IsInvitation);
    }

    private static bool IsInvitation<T>(FileShareRecord<T> record)
    {
        return record is { IsLink: false, Share: not FileShare.None };
    }

    private async IAsyncEnumerable<FileEntry> GetSharesForMeAsync<T>(
        IEnumerable<FileShareRecord<T>> records,
        List<OrderedSubject> orderedSubjects,
        FilterType filterType,
        bool subjectGroup,
        Guid subjectID,
        string searchText = "",
        string[] extension = null,
        bool searchInContent = false,
        bool withSubfolders = false,
        MetadataFilter metadataFilter = null)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();
        var securityDao = daoFactory.GetSecurityDao<T>();

        var fileIds = new Dictionary<T, (FileShare, Guid)>();
        var folderIds = new Dictionary<T, (FileShare, Guid)>();

        var share = await globalFolder.GetFolderShareAsync<T>(daoFactory);

        var recordGroup = records.GroupBy(r => new { r.EntryId, r.EntryType }, (_, group) => new
        {
            firstRecord = group.OrderBy(r => r, new OrderedSubjectComparer<T>(orderedSubjects))
                .ThenByDescending(r => r.Share, new FileShareRecord<T>.ShareComparer(FolderType.SHARE))
                .First()
        });

        foreach (var r in recordGroup.Select(r => r.firstRecord).Where(r => r.Share != FileShare.Restrict))
        {
            if (r.EntryType == FileEntryType.Folder)
            {
                if (!folderIds.ContainsKey(r.EntryId))
                {
                    folderIds.Add(r.EntryId, (r.Share, r.Owner));
                }
            }
            else
            {
                if (!fileIds.ContainsKey(r.EntryId))
                {
                    fileIds.Add(r.EntryId, (r.Share, r.Owner));
                }
            }
        }

        // an unfiltered listing hides the files that live inside a shared folder; any filter, the metadata one included, lists them
        var searchByMetadata = metadataFilter is { IsEmpty: false };
        var folderToExclude = subjectID == Guid.Empty && string.IsNullOrEmpty(searchText) && filterType == FilterType.None && !searchByMetadata ? folderIds.Keys.ToArray() : [];
        var entries = new List<FileEntry<T>>();

        if (filterType != FilterType.FoldersOnly)
        {
            var files = fileDao.GetFilesFilteredAsync(fileIds.Keys.ToArray(), folderToExclude, filterType, subjectGroup, subjectID, searchText, extension, searchInContent, metadataFilter);

            await foreach (var x in files)
            {
                if (fileIds.TryGetValue(x.Id, out var tuple))
                {
                    x.Access = tuple.Item1;
                    x.SharedBy = tuple.Item2;
                    x.FolderIdDisplay = share;
                }

                entries.Add(x);
            }
        }

        if (filterType is FilterType.None or FilterType.FoldersOnly)
        {
            IAsyncEnumerable<FileEntry<T>> folders = folderDao.GetFoldersAsync(folderIds.Keys, folderToExclude, filterType, subjectGroup, subjectID, searchText, withSubfolders && filterType == FilterType.FoldersOnly, false, metadataFilter: metadataFilter);

            if (withSubfolders && filterType == FilterType.FoldersOnly)
            {
                folders = FilterReadAsync(folders);
            }

            await foreach (var folder in folders)
            {
                if (folderIds.TryGetValue(folder.Id, out var access))
                {
                    folder.Access = access.Item1;
                    folder.SharedBy = access.Item2;
                    folder.FolderIdDisplay = share;
                }

                entries.Add(folder);
            }
        }

        // the pass below re-adds the directly shared files found inside the shared folders without the metadata filter,
        // which would bring back the files the filter has just rejected: with the filter the first pass is the only one
        if (filterType != FilterType.FoldersOnly && filterType != FilterType.None && withSubfolders && !searchByMetadata)
        {
            IAsyncEnumerable<FileEntry<T>> filesInSharedFolders = fileDao.GetFilesAsync(folderIds.Keys, filterType, subjectGroup, subjectID, searchText, extension, searchInContent);
            filesInSharedFolders = FilterReadAsync(filesInSharedFolders);

            await foreach (var x in filesInSharedFolders)
            {
                if (!entries.Any(r => Equals(r.Id, x.Id) && r.FileEntryType == x.FileEntryType) && fileIds.TryGetValue(x.Id, out var tuple))
                {
                    x.Access = tuple.Item1;
                    x.SharedBy = tuple.Item2;
                    x.FolderIdDisplay = share;

                    entries.Add(x);
                }
            }
        }

        var data = entries.Where(f =>
                f.RootFolderType is FolderType.USER or FolderType.VirtualRooms &&
                f is File<T> or Folder<T> { IsRoom: false } &&
                f.RootCreateBy != authContext.CurrentAccount.ID
        );

        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            data = data.Where(r => !r.ProviderEntry);
        }

        var failedEntries = entries.Where(x => !string.IsNullOrEmpty(x.Error));
        var failedRecords = new List<FileShareRecord<T>>();

        foreach (var failedEntry in failedEntries)
        {
            var entryType = failedEntry.FileEntryType;

            // the record is only named for the delete, never changed: the callers of the request share it
            var failedRecord = records.First(x => x.EntryId.Equals(failedEntry.Id) && x.EntryType == entryType);

            failedRecords.Add(failedRecord);
        }

        if (failedRecords.Count > 0)
        {
            await securityDao.DeleteShareRecordsAsync(failedRecords);
        }

        data = data.Where(x => string.IsNullOrEmpty(x.Error));

        foreach (var e in data)
        {
            yield return e;
        }
    }

    public async IAsyncEnumerable<FileEntry> GetPrivacyForMeAsync(FilterType filterType, bool subjectGroup, Guid subjectID, string searchText = "", string[] extension = null, bool searchInContent = false, bool withSubfolders = false)
    {
        var securityDao = daoFactory.GetSecurityDao<string>();
        var orderedSubjects = await GetUserOrderedSubjectsAsync(authContext.CurrentAccount.ID);
        var records = await securityDao.GetSharesAsync(orderedSubjects.Select(x => x.Subject)).ToListAsync();
        List<FileShareRecord<int>> internalRecords = [];
        List<FileShareRecord<string>> thirdPartyRecords = [];

        foreach (var record in records)
        {
            if (int.TryParse(record.EntryId, out var eId))
            {
                internalRecords.Add(new FileShareRecord<int>
                {
                    TenantId = record.TenantId,
                    EntryId = eId,
                    EntryType = record.EntryType,
                    SubjectType = record.SubjectType,
                    Subject = record.Subject,
                    Owner = record.Owner,
                    Share = record.Share,
                    Options = record.Options,
                    Level = record.Level
                });
            }
            else
            {
                thirdPartyRecords.Add(record);
            }
        }

        await foreach (var e in GetPrivacyForMeAsync(internalRecords, orderedSubjects, filterType, subjectGroup, subjectID, searchText, extension, searchInContent, withSubfolders))
        {
            yield return e;
        }

        await foreach (var e in GetPrivacyForMeAsync(thirdPartyRecords, orderedSubjects, filterType, subjectGroup, subjectID, searchText, extension, searchInContent, withSubfolders))
        {
            yield return e;
        }
    }

    private async IAsyncEnumerable<FileEntry<T>> GetPrivacyForMeAsync<T>(IEnumerable<FileShareRecord<T>> records, List<OrderedSubject> orderedSubjects, FilterType filterType, bool subjectGroup, Guid subjectID, string searchText = "", string[] extension = null, bool searchInContent = false, bool withSubfolders = false)
    {
        var folderDao = daoFactory.GetFolderDao<T>();
        var fileDao = daoFactory.GetFileDao<T>();

        var fileIds = new Dictionary<T, FileShare>();
        var folderIds = new Dictionary<T, FileShare>();

        var recordGroup = records.GroupBy(r => new { r.EntryId, r.EntryType }, (_, group) => new
        {
            firstRecord = group.OrderBy(r => r, new OrderedSubjectComparer<T>(orderedSubjects))
                .ThenByDescending(r => r.Share, new FileShareRecord<T>.ShareComparer(FolderType.Privacy))
                .First()
        });

        foreach (var r in recordGroup.Select(r => r.firstRecord).Where(r => r.Share != FileShare.Restrict))
        {
            if (r.EntryType == FileEntryType.Folder)
            {
                if (!folderIds.ContainsKey(r.EntryId))
                {
                    folderIds.Add(r.EntryId, r.Share);
                }
            }
            else
            {
                if (!fileIds.ContainsKey(r.EntryId))
                {
                    fileIds.Add(r.EntryId, r.Share);
                }
            }
        }

        var entries = new List<FileEntry<T>>();

        if (filterType != FilterType.FoldersOnly)
        {
            var files = fileDao.GetFilesFilteredAsync(fileIds.Keys.ToArray(), [], filterType, subjectGroup, subjectID, searchText, extension, searchInContent);
            var privateFolder = await globalFolder.GetFolderPrivacyAsync<T>(daoFactory);

            await foreach (var x in files)
            {
                if (fileIds.TryGetValue(x.Id, out var access))
                {
                    x.Access = access;
                    x.FolderIdDisplay = privateFolder;
                }

                entries.Add(x);
            }
        }

        if (filterType is FilterType.None or FilterType.FoldersOnly)
        {
            IAsyncEnumerable<FileEntry<T>> folders = folderDao.GetFoldersAsync(folderIds.Keys, filterType: filterType, subjectGroup: subjectGroup, subjectID: subjectID, searchText: searchText, searchSubfolders: withSubfolders, checkShare: false);

            if (withSubfolders)
            {
                folders = FilterReadAsync(folders);
            }

            var privacyFolder = await globalFolder.GetFolderPrivacyAsync<T>(daoFactory);

            await foreach (var folder in folders)
            {
                if (folderIds.TryGetValue(folder.Id, out var access))
                {
                    folder.Access = access;
                    folder.FolderIdDisplay = privacyFolder;
                }

                entries.Add(folder);
            }
        }

        if (filterType != FilterType.FoldersOnly && withSubfolders)
        {
            IAsyncEnumerable<FileEntry<T>> filesInSharedFolders = fileDao.GetFilesAsync(folderIds.Keys, filterType, subjectGroup, subjectID, searchText, extension, searchInContent);
            filesInSharedFolders = FilterReadAsync(filesInSharedFolders);
            entries.AddRange(await filesInSharedFolders.Distinct().ToListAsync());
        }

        var data = entries.Where(f =>
                f.RootFolderType == FolderType.Privacy // show users files
                && f.RootCreateBy != authContext.CurrentAccount.ID // don't show my files
        );

        foreach (var e in data)
        {
            yield return e;
        }
    }


    public Task RemoveSubjectAsync(Guid subject, bool withoutOwner)
    {
        return daoFactory.GetSecurityDao<int>().RemoveBySubjectAsync(subject, withoutOwner);
    }

    public Task RemoveSecuritiesAsync(Guid subject, Guid owner, SubjectType subjectType)
    {
        return daoFactory.GetSecurityDao<int>().RemoveSecuritiesAsync(subject, owner, subjectType);
    }

    public Task RemoveAiProjectMemberAsync(Guid userId, int projectId)
    {
        return daoFactory.GetSecurityDao<int>().RemoveAiProjectMemberAsync(userId, projectId);
    }

    public Task RemoveFromAiProjectsAsync(Guid userId)
    {
        return daoFactory.GetSecurityDao<int>().RemoveFromAiProjectsAsync(userId);
    }

    public Task MarkAiProjectThreadsDeletedAsync(Guid userId)
    {
        return daoFactory.GetSecurityDao<int>().MarkAiProjectThreadsDeletedAsync(userId);
    }

    public Task MarkOwnedAiProjectThreadsDeletedAsync(Guid userId)
    {
        return daoFactory.GetSecurityDao<int>().MarkOwnedAiProjectThreadsDeletedAsync(userId);
    }

    public async Task<List<Guid>> GetUserSubjectsAsync(Guid userId, bool includeAvailableLinks = false)
    {
        return (await GetUserOrderedSubjectsAsync(userId, includeAvailableLinks)).Select(r=> r.Subject).ToList();
    }

    private async Task<List<OrderedSubject>> GetUserOrderedSubjectsAsync(Guid userId, bool includeAvailableLinks = false)
    {
        if (string.Equals(httpContextAccessor?.HttpContext?.Request.Method, nameof(HttpMethod.Get), StringComparison.OrdinalIgnoreCase))
        {
            return await _subjects.GetOrAdd(new SubjectRecord(userId, includeAvailableLinks), s =>
                new Lazy<Task<List<OrderedSubject>>>(GetUserOrderedSubjectsAsync<int>(s.UserId, s.IncludeLinks))).Value;
        }

        return await GetUserOrderedSubjectsAsync<int>(userId, includeAvailableLinks);
    }

    private Task<List<OrderedSubject>> GetOrderedSubjectsForEntryAsync<T>(FileEntry<T> entry, Guid userId, bool isDocSpaceAdmin, List<OrderedSubject> knownSubjects = null)
    {
        if (entry is Folder<T> { FolderType: FolderType.VirtualRooms or FolderType.Archive })
        {
            return Task.FromResult<List<OrderedSubject>>(null);
        }

        if (knownSubjects != null)
        {
            return Task.FromResult(knownSubjects);
        }

        var includeAvailableLinks = entry switch
        {
            { RootFolderType: FolderType.USER } when entry.CreateBy != userId => true,
            { RootFolderType: FolderType.VirtualRooms } when !isDocSpaceAdmin => true,
            Folder<T> { FolderType: FolderType.FillingFormsRoom } when isDocSpaceAdmin => true,
            _ => false
        };

        return GetUserOrderedSubjectsAsync(userId, includeAvailableLinks);
    }

    private async Task<IEnumerable<FileShareRecord<T>>> PreloadEntrySharesAsync<T>(FileEntry<T> entry, Guid userId, bool isDocSpaceAdmin)
    {
        var orderedSubjects = await GetOrderedSubjectsForEntryAsync(entry, userId, isDocSpaceAdmin);
        if (orderedSubjects == null)
        {
            return null;
        }
        return await GetSharesOfSubjectsAsync(entry, orderedSubjects);
    }

    /// <summary>
    /// The share records of the subjects on the entry and the folders above it. For a stored folder a GET request reads
    /// them once: a listing checks its folder before it reads the entries and again for the answer, and a folder nobody
    /// was given rights on has no record that would answer the second check. The subjects are part of the key as the
    /// list the request keeps for the account, so another list of subjects is another read.
    /// </summary>
    private Task<IEnumerable<FileShareRecord<T>>> GetSharesOfSubjectsAsync<T>(FileEntry<T> entry, List<OrderedSubject> orderedSubjects)
    {
        var includeAiProjectAccess = entry.RootFolderType == FolderType.AiHub;

        return entry is Folder<int> folder
            ? getRequestReads.GetAsync(new FolderSharesKey(tenantManager.GetCurrentTenantId(), folder.Id, includeAiProjectAccess, orderedSubjects), ReadAsync)
            : ReadAsync();

        Task<IEnumerable<FileShareRecord<T>>> ReadAsync()
        {
            return GetSharesAsync(entry, orderedSubjects.Select(s => s.Subject).ToHashSet(), includeAiProjectAccess);
        }
    }

    private sealed record FolderSharesKey(int TenantId, int FolderId, bool IncludeAiProjectAccess, List<OrderedSubject> Subjects);

    public async IAsyncEnumerable<FileShareRecord<string>> GetUserRecordsAsync()
    {
        var securityDao = daoFactory.GetSecurityDao<string>();
        var currentUserSubjects = await GetUserSubjectsAsync(authContext.CurrentAccount.ID);

        // The listing of rooms reads the records of these subjects and, for an account that is not an administrator,
        // of the links available to it as well: the records of these subjects are among the ones it has read.
        var listed = listedRecords.Find(tenantManager.GetCurrentTenantId(), currentUserSubjects);
        if (listed != null)
        {
            foreach (var record in await listed)
            {
                yield return record;
            }

            yield break;
        }

        await foreach (var record in securityDao.GetSharesAsync(currentUserSubjects))
        {
            yield return record;
        }
    }

    public static void CorrectSecurityByLockedStatus<T>(FileEntry<T> entry)
    {
        if (entry is not File<T> file || file.Security == null)
        {
            return;
        }

        if (file.LockedBy != null)
        {
            foreach (var action in _securityEntries[FileEntryType.File])
            {
                if (action != FilesSecurityActions.Read &&
                    action != FilesSecurityActions.ReadHistory &&
                    action != FilesSecurityActions.Copy &&
                    action != FilesSecurityActions.Duplicate &&
                    action != FilesSecurityActions.Lock &&
                    action != FilesSecurityActions.Download)
                {
                    file.Security[action] = false;
                }
            }
        }

        if (file.CustomFilterEnabledBy != null)
        {
            file.Security[FilesSecurityActions.Edit] = false;
        }
    }


    public async Task<IDictionary<SubjectType, IEnumerable<FileShare>>> GetAccesses<T>(File<T> file, SubjectType? subjectTypeForCheck = null)
    {
        var result = new Dictionary<SubjectType, IEnumerable<FileShare>>();

        var mustConvert = fileUtility.MustConvert(file.Title);
        var canEdit = fileUtility.CanWebEdit(file.Title);
        var canCustomFiltering = fileUtility.CanWebCustomFilterEditing(file.Title);
        var canComment = fileUtility.CanWebComment(file.Title);
        var canReview = fileUtility.CanWebReview(file.Title);

        var parentRoomType = file.RootFolderType == FolderType.USER ? FolderType.USER : file.ParentRoomType;
        var folderId = file.ParentId;

        if (parentRoomType == null)
        {
            var room = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(folderId).FirstOrDefaultAsync(f => f.IsRoom);

            if (room != null)
            {
                parentRoomType = room.FolderType;
            }
        }

        foreach (var subjectType in Enum.GetValues<SubjectType>())
        {
            if (!parentRoomType.HasValue ||
                !_availableRoomFileAccesses.TryGetValue(parentRoomType.Value, out var subjectShares) ||
                !subjectShares.TryGetValue(subjectType, out var shares))
            {
                continue;
            }

            List<FileShare> sharesToAdd = [];

            foreach (var s in shares)
            {
                if (s is FileShare.Restrict or FileShare.Read)
                {
                    sharesToAdd.Add(s);
                    continue;
                }

                if (s is FileShare.None)
                {
                    if (file.CreateBy == authContext.CurrentAccount.ID || subjectTypeForCheck is SubjectType.ExternalLink or SubjectType.PrimaryExternalLink)
                    {
                        sharesToAdd.Add(s);
                    }

                    continue;
                }

                if (mustConvert)
                {
                    continue;
                }

                switch (s)
                {
                    case FileShare.Editing when (file.IsPdf && parentRoomType != FolderType.FillingFormsRoom || !file.IsPdf) && canEdit:
                    case FileShare.FillForms when file.IsPdf && DocSpaceHelper.IsFillFormsRoom(parentRoomType):
                    case FileShare.CustomFilter when canCustomFiltering:
                    case FileShare.Comment when canComment:
                    case FileShare.Review when canReview:
                    case FileShare.ReadWrite:
                        sharesToAdd.Add(s);
                        break;
                }
            }

            result.Add(subjectType, sharesToAdd);
        }

        return result;
    }

    /// <summary>
    /// The id whose chain of parents is searched for the room of a folder that is not a room itself. For a folder read
    /// from storage it is the parent: the chain of the folder is the chain of its parent followed by the folder, so the
    /// room is among the parents of its parent. Folders listed from one parent then ask for the same chain, which the
    /// folder cache of the request keeps; folders of a view (Favorites, Recent, Shared with me, a search with
    /// subfolders) have parents of their own. A folder that carries no stored id or no parent (an entity not saved yet,
    /// a root, one built with an id alone) and a folder of a connected storage, whose provider builds the chain, are
    /// asked about themselves.
    /// </summary>
    internal static T GetRoomLookupId<T>(Folder<T> folder)
    {
        return folder is Folder<int> { IsRoom: false, Id: > 0, ParentId: > 0 } ? folder.ParentId : folder.Id;
    }

    public async Task<IDictionary<SubjectType, IEnumerable<FileShare>>> GetAccesses<T>(Folder<T> folder)
    {
        var result = new Dictionary<SubjectType, IEnumerable<FileShare>>();
        var isRoom = folder.IsRoom;
        var room = isRoom ? folder : null;

        var parentRoomType = folder.RootFolderType == FolderType.USER ?
            FolderType.USER :
            room?.FolderType ?? folder.ParentRoomType;

        if (parentRoomType == null)
        {
            room = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(GetRoomLookupId(folder)).FirstOrDefaultAsync(f => f.IsRoom);

            if (room != null)
            {
                parentRoomType = room.FolderType;
            }
        }

        if (folder is { SettingsPrivate: true })
        {
            return result;
        }

        var fillFormsAllowed = DocSpaceHelper.IsFillFormsRoom(parentRoomType);

        foreach (var subjectType in Enum.GetValues<SubjectType>())
        {
            if (!parentRoomType.HasValue ||
                !_availableRoomFileAccesses.TryGetValue(parentRoomType.Value, out var subjectShares) ||
                !subjectShares.TryGetValue(subjectType, out var shares))
            {
                continue;
            }

            List<FileShare> sharesToAdd = [];

            foreach (var s in shares.Where(r => fillFormsAllowed || r != FileShare.FillForms))
            {
                if (s is FileShare.None)
                {
                    if (folder.CreateBy == authContext.CurrentAccount.ID)
                    {
                        sharesToAdd.Add(s);
                    }

                    continue;
                }

                sharesToAdd.Add(s);
            }

            result.Add(subjectType, sharesToAdd);
        }

        return result;

    }

    /// <summary>
    /// The number of links of a kind the entry may have. An item of a private room reports none, so that a client
    /// offers no ordinary link there; <paramref name="privateLink"/> asks for the limit of a link with key material
    /// instead, which is the limit of a room of the same type.
    /// </summary>
    public async Task<int> GetLinksSettings<T>(FileEntry<T> fileEntry, SubjectType subjectType, bool privateLink = false)
    {
        FrozenDictionary<FolderType, FrozenDictionary<SubjectType, int>> linkSettings;

        var folder = fileEntry as Folder<T>;
        var file = folder == null && fileEntry is File<T> ? fileEntry : null;
        var room = folder is { IsRoom: true } ? folder : null;
        var parentRoomType = fileEntry.RootFolderType == FolderType.USER ? FolderType.USER : fileEntry.ParentRoomType;

        if (room != null)
        {
            parentRoomType = room.FolderType;
            linkSettings = _linkCountRoomSettingsAccesses;
        }
        else
        {
            T folderId = default;
            if (file != null)
            {
                folderId = file.ParentId;
            }
            else if (folder != null)
            {
                folderId = GetRoomLookupId(folder);
            }

            if (folderId != null)
            {
                room = await daoFactory.GetCacheFolderDao<T>().GetParentFoldersAsync(folderId).FirstOrDefaultAsync(f => f.IsRoom);
                if (room != null)
                {
                    parentRoomType = room.FolderType;
                }
            }
            linkSettings = _linkCountRoomFileSettingsAccesses;
        }

        if (room is { SettingsPrivate: true } && !privateLink)
        {
            return 0;
        }

        if (parentRoomType.HasValue && linkSettings.TryGetValue(parentRoomType.Value, out var access) && access.TryGetValue(subjectType, out var i))
        {
            return i;
        }

        return 0;
    }

    public static bool IsAvailableAccess(FileShare share, SubjectType subjectType, FolderType roomType)
    {
        return AvailableRoomAccesses.TryGetValue(roomType, out var availableRoles) &&
               availableRoles.TryGetValue(subjectType, out var availableRolesBySubject) &&
               availableRolesBySubject.Contains(share);
    }

    private record SubjectRecord(Guid UserId, bool IncludeLinks);

    private readonly ConcurrentDictionary<SubjectRecord, Lazy<Task<List<OrderedSubject>>>> _subjects = new();

    private async Task<List<OrderedSubject>> GetUserOrderedSubjectsAsync<T>(Guid userId, bool includeAvailableLinks = false)
    {
        // priority order
        // User, Group, admin, everyone

        var result = new List<OrderedSubject> { new(userId, SubjectOrderType.User) };

        var groups = await userManager.GetUserGroupsAsync(userId);

        foreach (var g in groups)
        {
            result.Add(new(g.ID, SubjectOrderType.Group));
        }

        if (await fileSecurityCommon.IsDocSpaceAdministratorAsync(userId))
        {
            result.Add(new(Constants.GroupAdmin.ID, SubjectOrderType.Group));
        }

        if (userId != ASC.Core.Configuration.Constants.Guest.ID)
        {
            result.Add(new(Constants.GroupEveryone.ID, SubjectOrderType.Group));
        }

        var linkId = await externalShare.GetLinkIdAsync();

        var remembered = new List<Guid>();
        if (includeAvailableLinks)
        {
            await foreach (var tag in daoFactory.GetTagDao<T>().GetTagsAsync(userId, default, TagType.RecentByLink))
            {
                if (Guid.TryParse(tag.Name, out var tagId))
                {
                    remembered.Add(tagId);
                }
            }
        }

        // ExternalShare keeps the answer per id for the request or operation, so later entries do not ask again
        var shareKeyLinks = await externalShare.GetShareKeyLinkIdsAsync(remembered);

        var shareKeyLinkId = await externalShare.GetShareKeyLinkIdAsync();
        if (shareKeyLinkId != Guid.Empty)
        {
            shareKeyLinks.Add(shareKeyLinkId);
        }

        result.AddRange(SelectLinkSubjects(linkId, remembered, shareKeyLinks));

        return result;
    }

    /// <summary>
    /// The subjects a share key and the RecentByLink tags add after the account's own and its groups':
    /// the key's id first, as the current link, then each remembered id once, in the order of the tags. An
    /// id ranks the account only when <paramref name="shareKeyLinks"/> holds it, the ids that name a link a share key
    /// may name (<see cref="ShareKeyLink"/>): a key or a tag whose id names a member's or a group's record would
    /// otherwise give its holder that member's access.
    /// </summary>
    public static List<OrderedSubject> SelectLinkSubjects(Guid currentLinkId, IEnumerable<Guid> remembered, IReadOnlySet<Guid> shareKeyLinks)
    {
        var result = new List<OrderedSubject>();

        if (currentLinkId != Guid.Empty && shareKeyLinks.Contains(currentLinkId))
        {
            result.Add(new(currentLinkId, SubjectOrderType.CurrentLink));
        }

        var seen = new HashSet<Guid> { currentLinkId };
        foreach (var id in remembered)
        {
            if (id != Guid.Empty && shareKeyLinks.Contains(id) && seen.Add(id))
            {
                result.Add(new(id, SubjectOrderType.RecentByLink));
            }
        }

        return result;
    }


    /// Access priority order
    public enum SubjectOrderType
    {
        User = 0,
        Group = 1,
        CurrentLink = 2,
        RecentByLink = 3
    }

    public record OrderedSubject(Guid Subject, SubjectOrderType OrderType);

    private async ValueTask<List<Folder<T>>> GetFileParentFolders<T>(T fileParentId)
    {
        var folderDao = daoFactory.GetCacheFolderDao<T>();

        if (folderDao is ICacheFolderDao<T> cacheFolderDao)
        {
            // the list the scope keeps for the folder, not a copy of it: the checks below only read the chain
            return await cacheFolderDao.GetParentFoldersListAsync(fileParentId);
        }

        return await folderDao.GetParentFoldersAsync(fileParentId).ToListAsync();
    }

    private async ValueTask<bool> HasFullAccessAsync<T>(FileEntry<T> entry, Guid userId, bool isGuest, bool isRoom, bool isUser)
    {
        if (isGuest || isUser)
        {
            return false;
        }

        if (isRoom)
        {
            return entry.CreateBy == userId;
        }

        if (_cachedRoomOwner.TryGetValue(GetCacheKey(entry.ParentId), out var roomOwner))
        {
            return roomOwner == userId;
        }

        var folderDao = daoFactory.GetCacheFolderDao<T>();
        var room = await DocSpaceHelper.GetParentRoom(entry, folderDao);

        if (room == null)
        {
            return false;
        }

        _cachedRoomOwner.TryAdd(GetCacheKey(entry.ParentId), room.CreateBy);

        return room.CreateBy == userId;
    }

    // asked for every room of a page, answered for the account once while a request is served
    private readonly AccountMemo<bool> _generalNotificationsOff = new();

    private async Task<bool> IsAllGeneralNotificationSettingsOffAsync()
    {
        var userId = authContext.CurrentAccount.ID;
        var tenantId = tenantManager.GetCurrentTenantId();

        if (_generalNotificationsOff.TryGet(tenantId, userId, out var known))
        {
            return known;
        }

        var off = !await badgesSettingsHelper.GetEnabledForCurrentUserAsync()
            && !await studioNotifyHelper.IsSubscribedToNotifyAsync(userId, serviceProvider.GetService<RoomsActivityNotifyAction>())
            && !await studioNotifyHelper.IsSubscribedToNotifyAsync(userId, serviceProvider.GetService<SendWhatsNewNotifyAction>());

        return _generalNotificationsOff.Keep(tenantId, userId, off, InRequest);
    }

    private string GetCacheKey<T>(T parentId, Guid userId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        return $"{tenantId}-{userId}-{parentId}";
    }

    private string GetCacheKey<T>(T parentId)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        return $"{tenantId}-{parentId}";
    }

    private sealed class OrderedSubjectComparer<T>(List<OrderedSubject> orderedSubjects) : IComparer<FileShareRecord<T>>
    {
        public int Compare(FileShareRecord<T> x, FileShareRecord<T> y)
        {
            var orderedSubjectX = orderedSubjects.Find(s => s.Subject == x.Subject);
            if (orderedSubjectX == null)
            {
                return -1;
            }

            var orderedSubjectY = orderedSubjects.Find(s => s.Subject == y.Subject);
            if (orderedSubjectY == null)
            {
                return 1;
            }

            if (orderedSubjectX.OrderType == orderedSubjectY.OrderType)
            {
                return y.EntryType.CompareTo(x.EntryType);
            }

            return orderedSubjectX.OrderType.CompareTo(orderedSubjectY.OrderType);
        }
    }

    /// <summary>
    /// The right the account has on the entry: the one already found for a neighbour of the same folder when it is held
    /// above them, otherwise the one read for the entry.
    /// </summary>
    private async Task<FileShareRecord<T>> GetRecordOfEntryAsync<T>(FileEntry<T> e, Guid userId, bool isDocSpaceAdmin, bool isRoom, EntryShares<T> shares)
    {
        var record = await FindRecordOfNeighbourAsync(e, userId, isRoom);
        if (record != null)
        {
            return record;
        }

        // The entries of a page are checked side by side, and the right found for the first one of a folder answers for
        // its neighbours: they wait for that first read instead of making one each. When it leaves nothing to answer
        // them with, every one of them reads for itself, still side by side.
        using var turn = !isRoom && KeepsRecordForNeighbours(e.RootFolderType)
            ? await _firstReadsOfParents.EnterAsync((typeof(T), GetCacheKey(e.ParentId, userId)))
            : default;

        if (turn.Waited)
        {
            record = await FindRecordOfNeighbourAsync(e, userId, isRoom);
        }

        return record ?? await ReadRecordOfEntryAsync(e, userId, isDocSpaceAdmin, shares);
    }

    private async ValueTask<FileShareRecord<T>> FindRecordOfNeighbourAsync<T>(FileEntry<T> e, Guid userId, bool isRoom)
    {
        var cachedRecords = GetCachedRecords<T>();

        if (((!isRoom && KeepsRecordForNeighbours(e.RootFolderType) &&
             cachedRecords.TryGetValue(GetCacheKey(e.ParentId, userId), out var value)) ||
            cachedRecords.TryGetValue(GetCacheKey(e.ParentId, await externalShare.GetShareKeyLinkIdAsync()), out value)) &&
            value != null)
        {
            // the copy keeps the entry the right is held on: the answer tells a right given on the entry itself by it
            return value.Clone();
        }

        return null;
    }

    private async Task<FileShareRecord<T>> ReadRecordOfEntryAsync<T>(FileEntry<T> e, Guid userId, bool isDocSpaceAdmin, EntryShares<T> shares)
    {
        var userType = await userManager.GetUserTypeAsync(authContext.CurrentAccount.ID);
        if (e.RootFolderType == FolderType.RoomTemplates && userType != EmployeeType.RoomAdmin && userType != EmployeeType.DocSpaceAdmin)
        {
            return null;
        }

        var record = await GetCurrentShareAsync(e, userId, isDocSpaceAdmin, shares);

        // a right held on the entry itself says nothing about the entries next to it, only one held above them does
        var heldOnEntry = record != null && record.IsHeldOn(e);

        if (!heldOnEntry && KeepsRecordForNeighbours(e.RootFolderType) &&
            record is { SubjectType: SubjectType.User or SubjectType.AiProject or SubjectType.ExternalLink or SubjectType.PrimaryExternalLink })
        {
            var id = record.SubjectType is SubjectType.ExternalLink or SubjectType.PrimaryExternalLink ? record.Subject : userId;

            GetCachedRecords<T>().TryAdd(GetCacheKey(e.ParentId, id), record);
        }

        return record;
    }

    private async Task<FileShareRecord<T>> GetShareRecordAsync<T>(Folder<T> room, Guid userId, bool isDocSpaceAdmin, EntryShares<T> shares)
    {
        var cachedRecords = GetCachedRecords<T>();
        var cacheKey = GetCacheKey(room.Id, userId);

        if (!cachedRecords.TryGetValue(cacheKey, out var record))
        {
            record = await GetCurrentShareAsync(room, userId, isDocSpaceAdmin, shares);
            cachedRecords.TryAdd(cacheKey, record);
        }

        return record;
    }

    private sealed class EntryShares<T>
    {
        private readonly Func<Task<IEnumerable<FileShareRecord<T>>>> _load;
        private Task<IEnumerable<FileShareRecord<T>>> _shares;

        /// <summary>
        /// The subjects the records were picked by, when the caller has already worked them out; null otherwise.
        /// </summary>
        public List<OrderedSubject> Subjects { get; }

        public EntryShares(IEnumerable<FileShareRecord<T>> shares, List<OrderedSubject> subjects = null)
        {
            _shares = Task.FromResult(shares);
            Subjects = subjects;
        }

        public EntryShares(Func<Task<IEnumerable<FileShareRecord<T>>>> load)
        {
            _load = load;
        }

        public Task<IEnumerable<FileShareRecord<T>>> GetAsync()
        {
            return _shares ??= _load();
        }
    }

    /// <summary>
    /// The actions that can be performed with the file.
    /// </summary>
    public enum FilesSecurityActions
    {
        [Description("Read")]
        Read,

        [Description("Comment")]
        Comment,

        [Description("Fill forms")]
        FillForms,

        [Description("Review")]
        Review,

        [Description("Create")]
        Create,

        [Description("CreateFrom")]
        CreateFrom,

        [Description("Edit")]
        Edit,

        [Description("Delete")]
        Delete,

        [Description("Custom filter")]
        CustomFilter,

        [Description("Edit room")]
        EditRoom,

        [Description("Rename")]
        Rename,

        [Description("Read history")]
        ReadHistory,

        [Description("Lock")]
        Lock,

        [Description("Edit history")]
        EditHistory,

        [Description("Copy to")]
        CopyTo,

        [Description("Copy")]
        Copy,

        [Description("Move to")]
        MoveTo,

        [Description("Move")]
        Move,

        [Description("Pin")]
        Pin,

        [Description("Mute")]
        Mute,

        [Description("Edit access")]
        EditAccess,

        [Description("Duplicate")]
        Duplicate,

        [Description("Submit to form gallery")]
        SubmitToFormGallery,

        [Description("Download")]
        Download,

        [Description("Convert")]
        Convert,

        [Description("Copy shared link")]
        CopySharedLink,

        [Description("Read links")]
        ReadLinks,

        [Description("Reconnect")]
        Reconnect,

        [Description("Create room from")]
        CreateRoomFrom,

        [Description("Copy link")]
        CopyLink,

        [Description("Embed")]
        Embed,

        [Description("Change owner")]
        ChangeOwner,

        [Description("Index export")]
        IndexExport,

        [Description("Start filling")]
        StartFilling,

        [Description("Filling status")]
        FillingStatus,

        [Description("Reset filling")]
        ResetFilling,

        [Description("Start filling")]
        StopFilling,

        [Description("Open form")]
        OpenForm,

        [Description("Edit internal")]
        EditInternal,

        [Description("Edit expiration")]
        EditExpiration,

        [Description("Vectorization")]
        Vectorization,

        [Description("Asc AI")]
        AskAi,

        [Description("Use chat")]
        UseChat,

        [Description("Update xlsx")]
        UpdateXlsx,

        [Description("Analyze responses")]
        AnalyzeResponses,

        [Description("Use AI")]
        CanUseAi,

        [Description("History export")]
        HistoryExport,

        [Description("Create knowledge base")]
        CreateKnowledgeBase,

        [Description("Create website")]
        CreateWebsite
    }
}
