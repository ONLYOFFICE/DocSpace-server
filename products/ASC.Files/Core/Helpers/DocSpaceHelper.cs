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

namespace ASC.Files.Core.Helpers;

public static class DocSpaceHelper
{
    public static readonly HashSet<FolderType> RoomTypes =
    [
        FolderType.CustomRoom,
        FolderType.EditingRoom,
        FolderType.FillingFormsRoom,
        FolderType.PublicRoom,
        FolderType.VirtualDataRoom,
        FolderType.AiRoom,
        FolderType.InstructionsRoom,
        FolderType.KnowledgeRoom,
        FolderType.AiProjectRoom
    ];

    extension(FolderType folderType)
    {
        public bool IsRoom()
        {
            return RoomTypes.Contains(folderType);
        }

        public bool IsAgent()
        {
            return folderType == FolderType.AiRoom;
        }

        /// <summary>
        /// A room kept under the AI rooms root (<see cref="FolderType.AiHub"/>): an Instructions room, a Knowledge
        /// room or an AI project. Such a room is created there only, is never archived and has no templates.
        /// </summary>
        public bool IsAiHubRoom()
        {
            return folderType is FolderType.InstructionsRoom or FolderType.KnowledgeRoom or FolderType.AiProjectRoom;
        }

        /// <summary>
        /// A room the audit trail shows under AI Chat: an AI agent, an AI project (shown as an AI agent), a skill set
        /// (an Instructions room) or a knowledge base (a Knowledge room).
        /// </summary>
        public bool IsAiChatRoom()
        {
            return folderType is FolderType.AiRoom || folderType.IsAiHubRoom();
        }

        public MessageAction RoomCreatedAction()
        {
            return folderType switch
            {
                FolderType.AiRoom or FolderType.AiProjectRoom => MessageAction.AgentCreated,
                FolderType.InstructionsRoom => MessageAction.SkillSetCreated,
                FolderType.KnowledgeRoom => MessageAction.KnowledgeBaseCreated,
                _ => MessageAction.RoomCreated
            };
        }

        public MessageAction RoomRenamedAction()
        {
            return folderType switch
            {
                FolderType.AiRoom or FolderType.AiProjectRoom => MessageAction.AgentRenamed,
                FolderType.InstructionsRoom => MessageAction.SkillSetRenamed,
                FolderType.KnowledgeRoom => MessageAction.KnowledgeBaseRenamed,
                _ => MessageAction.RoomRenamed
            };
        }

        public MessageAction RoomDeletedAction()
        {
            return folderType switch
            {
                FolderType.AiRoom or FolderType.AiProjectRoom => MessageAction.AgentDeleted,
                FolderType.InstructionsRoom => MessageAction.SkillSetDeleted,
                FolderType.KnowledgeRoom => MessageAction.KnowledgeBaseDeleted,
                _ => MessageAction.RoomDeleted
            };
        }

        public MessageAction RoomCopiedAction()
        {
            return folderType switch
            {
                FolderType.InstructionsRoom => MessageAction.SkillSetCopied,
                FolderType.KnowledgeRoom => MessageAction.KnowledgeBaseCopied,
                _ => MessageAction.RoomCopied
            };
        }

        /// <summary>
        /// The webhook of a new room: an AI agent and an AI project raise agent.created, an Instructions room
        /// skillSet.created, a Knowledge room knowledgeBase.created, every other room room.created. The updated and
        /// deleted webhooks follow the same split.
        /// </summary>
        public WebhookTrigger RoomCreatedWebhook()
        {
            return folderType switch
            {
                FolderType.AiRoom or FolderType.AiProjectRoom => WebhookTrigger.AgentCreated,
                FolderType.InstructionsRoom => WebhookTrigger.SkillSetCreated,
                FolderType.KnowledgeRoom => WebhookTrigger.KnowledgeBaseCreated,
                _ => WebhookTrigger.RoomCreated
            };
        }

        public WebhookTrigger RoomUpdatedWebhook()
        {
            return folderType switch
            {
                FolderType.AiRoom or FolderType.AiProjectRoom => WebhookTrigger.AgentUpdated,
                FolderType.InstructionsRoom => WebhookTrigger.SkillSetUpdated,
                FolderType.KnowledgeRoom => WebhookTrigger.KnowledgeBaseUpdated,
                _ => WebhookTrigger.RoomUpdated
            };
        }

        public WebhookTrigger RoomDeletedWebhook()
        {
            return folderType switch
            {
                FolderType.AiRoom or FolderType.AiProjectRoom => WebhookTrigger.AgentDeleted,
                FolderType.InstructionsRoom => WebhookTrigger.SkillSetDeleted,
                FolderType.KnowledgeRoom => WebhookTrigger.KnowledgeBaseDeleted,
                _ => WebhookTrigger.RoomDeleted
            };
        }

        /// <summary>
        /// The webhook of a duplicated room: an Instructions room raises skillSet.copied, a Knowledge room
        /// knowledgeBase.copied, every other room room.copied. An AI agent and an AI project cannot be duplicated.
        /// </summary>
        public WebhookTrigger RoomCopiedWebhook()
        {
            return folderType switch
            {
                FolderType.InstructionsRoom => WebhookTrigger.SkillSetCopied,
                FolderType.KnowledgeRoom => WebhookTrigger.KnowledgeBaseCopied,
                _ => WebhookTrigger.RoomCopied
            };
        }

        /// <summary>
        /// A folder whose files are vectorized for knowledge search: the agent's knowledge folder
        /// or a knowledge room (the whole room is the knowledge base, subfolders included).
        /// </summary>
        public bool IsKnowledgeStorage()
        {
            return folderType is FolderType.Knowledge or FolderType.KnowledgeRoom;
        }

        /// <summary>
        /// A section root the whole portal shares (created without a user, see <c>FolderDao.GetFolderID*</c>):
        /// whoever happened to touch the section first is recorded as its author, so that author is not reported.
        /// The roots every account owns itself - My documents, Trash, Privacy - are not among them.
        /// </summary>
        public bool IsPublicSystemFolder()
        {
            return folderType is FolderType.AiAgents or FolderType.AiHub or FolderType.Forms or FolderType.PrivateRooms
                or FolderType.VirtualRooms or FolderType.Archive or FolderType.RoomTemplates
                or FolderType.SHARE or FolderType.Recent or FolderType.Favorites
                or FolderType.COMMON or FolderType.Templates or FolderType.DefaultTemplates;
        }
    }

    public static readonly HashSet<FolderType> FormsFillingSystemFolders = [
        FolderType.FormFillingFolderDone,
        FolderType.FormFillingFolderInProgress,
        FolderType.InProcessFormFolder,
        FolderType.ReadyFormFolder
    ];

    public static bool IsFillFormsRoom(FolderType? roomType) =>
        roomType is FolderType.FillingFormsRoom or FolderType.VirtualDataRoom or FolderType.USER;

    // the roots of the sections that hold rooms: a file is never placed in them directly
    public static bool IsRoomsSectionRoot(FolderType folderType) =>
        folderType is FolderType.VirtualRooms or FolderType.AiAgents or FolderType.AiHub or FolderType.Archive or FolderType.RoomTemplates or FolderType.Forms or FolderType.PrivateRooms;

    public static bool IsFormsFillingSystemFolder(FolderType folderType)
    {
        return FormsFillingSystemFolders.Contains(folderType);
    }

    public static bool IsFormsFillingFolder<T>(FileEntry<T> entry)
    {
        return entry is Folder<T> f && (f.FolderType == FolderType.FillingFormsRoom || IsFormsFillingSystemFolder(f.FolderType));
    }

    public static RoomType? MapToRoomType(FolderType folderType)
    {
        return folderType switch
        {
            FolderType.FillingFormsRoom => RoomType.FillingFormsRoom,
            FolderType.EditingRoom => RoomType.EditingRoom,
            FolderType.CustomRoom => RoomType.CustomRoom,
            FolderType.PublicRoom => RoomType.PublicRoom,
            FolderType.VirtualDataRoom => RoomType.VirtualDataRoom,
            FolderType.AiRoom => RoomType.AiRoom,
            FolderType.InstructionsRoom => RoomType.InstructionsRoom,
            FolderType.KnowledgeRoom => RoomType.KnowledgeRoom,
            FolderType.AiProjectRoom => RoomType.AiProjectRoom,
            _ => null
        };
    }

    public static FolderType MapToFolderType(RoomType roomType)
    {
        return roomType switch
        {
            RoomType.FillingFormsRoom => FolderType.FillingFormsRoom,
            RoomType.EditingRoom => FolderType.EditingRoom,
            RoomType.CustomRoom => FolderType.CustomRoom,
            RoomType.PublicRoom => FolderType.PublicRoom,
            RoomType.VirtualDataRoom => FolderType.VirtualDataRoom,
            RoomType.AiRoom => FolderType.AiRoom,
            RoomType.InstructionsRoom => FolderType.InstructionsRoom,
            RoomType.KnowledgeRoom => FolderType.KnowledgeRoom,
            RoomType.AiProjectRoom => FolderType.AiProjectRoom,
            _ => throw new ArgumentOutOfRangeException(nameof(roomType), roomType, null)
        };
    }

    public static IEnumerable<FolderType> MapToFolderTypes(IEnumerable<FilterType> filterTypes)
    {
        if (filterTypes == null)
        {
            return null;
        }

        var result = new HashSet<FolderType>();

        foreach (var type in filterTypes)
        {
            var folderType = MapToFolderType(type);
            if (folderType.HasValue)
            {
                result.Add(folderType.Value);
            }
        }

        return result;
    }

    public static FolderType? MapToFolderType(FilterType filterType)
    {
        return filterType switch
        {
            FilterType.FillingFormsRooms => FolderType.FillingFormsRoom,
            FilterType.EditingRooms => FolderType.EditingRoom,
            FilterType.CustomRooms => FolderType.CustomRoom,
            FilterType.PublicRooms => FolderType.PublicRoom,
            FilterType.VirtualDataRooms => FolderType.VirtualDataRoom,
            FilterType.AiRooms => FolderType.AiRoom,
            FilterType.InstructionsRooms => FolderType.InstructionsRoom,
            FilterType.KnowledgeRooms => FolderType.KnowledgeRoom,
            FilterType.AiProjectRooms => FolderType.AiProjectRoom,
            _ => null
        };
    }

    public static async Task<bool> LocatedInPrivateRoomAsync<T>(FileEntry<T> file, IFolderDao<T> folderDao)
    {
        var room = await GetParentRoom(file, folderDao);

        return LocatedInPrivateRoom(room);
    }

    /// <summary>Whether the entry is a private room itself, or a folder or a file of one, active or archived.</summary>
    public static async Task<bool> IsOrLocatedInPrivateRoomAsync<T>(FileEntry<T> entry, IFolderDao<T> folderDao)
    {
        if (entry is Folder<T> { IsRoom: true } room)
        {
            return room.SettingsPrivate;
        }

        return entry.RootFolderType is FolderType.VirtualRooms or FolderType.Archive
            && await LocatedInPrivateRoomAsync(entry, folderDao);
    }

    /// <summary>
    /// The encrypted files under <paramref name="folderId"/> that hold no key for <paramref name="userId"/>,
    /// which that user could not open. A file stored in the clear needs no key and is not reported.
    /// </summary>
    public static async Task<List<T>> GetEncryptedFilesWithoutKeyAsync<T>(IFileDao<T> fileDao, T folderId, Guid userId)
    {
        var encrypted = await fileDao.GetFilesAsync(folderId, new OrderBy(SortedByType.AZ, true), FilterType.FilesOnly, false, Guid.Empty, string.Empty, null, false, withSubfolders: true)
            .Where(f => f.Encrypted)
            .Select(f => f.Id)
            .ToListAsync();

        if (encrypted.Count == 0)
        {
            return encrypted;
        }

        var withKey = await fileDao.GetFileIdsWithKeyAsync(encrypted, userId).ToHashSetAsync();

        return encrypted.Where(id => !withKey.Contains(id)).ToList();
    }

    public static bool LocatedInPrivateRoom<T>(Folder<T> room)
    {
        return room is { SettingsPrivate: true };
    }

    public static async ValueTask<bool> InAiProjectAsync<T>(FileEntry<T> entry, IFolderDao<T> folderDao)
    {
        if (entry.RootFolderType != FolderType.AiHub || entry is Folder<T> { IsRoom: true })
        {
            return false;
        }

        if (entry.ParentRoomType.HasValue)
        {
            return entry.ParentRoomType == FolderType.AiProjectRoom;
        }

        var room = await GetParentRoom(entry, folderDao);

        return room is { FolderType: FolderType.AiProjectRoom };
    }

    public static bool AnnouncesEntriesToMembers(FolderType roomType)
    {
        return roomType != FolderType.AiProjectRoom;
    }

    public static bool ReportsActivityInDigest(FolderType? roomType)
    {
        return roomType != FolderType.AiProjectRoom;
    }

    /// <summary>
    /// Whether the file lies in a private room or in a room with a watermark, whose content is not converted into a
    /// file of its own: such a file would leave the room unencrypted or without the watermark.
    /// </summary>
    public static async Task<bool> IsConversionForbiddenAsync<T>(FileEntry<T> file, IFolderDao<T> folderDao)
    {
        var room = await GetParentRoom(file, folderDao);

        return LocatedInPrivateRoom(room) || IsWatermarkEnabled(room);
    }

    // for a target folder the folder itself counts, as a result may be saved straight into the room
    public static async Task<bool> IsConversionForbiddenAsync<T>(Folder<T> folder, IFolderDao<T> folderDao)
    {
        if (folder.RootFolderType is not (FolderType.VirtualRooms or FolderType.Archive))
        {
            return false;
        }

        var room = await folderDao.GetParentFoldersAsync(folder.Id).FirstOrDefaultAsync(f => f.IsRoom);

        return LocatedInPrivateRoom(room) || IsWatermarkEnabled(room);
    }

    public static async Task<bool> IsWatermarkEnabled<T>(FileEntry<T> file, IFolderDao<T> folderDao)
    {
        if (file.ProviderEntry || file.RootFolderType is not (FolderType.VirtualRooms or FolderType.Archive))
        {
            return false;
        }

        var room = await GetParentRoom(file, folderDao);

        return IsWatermarkEnabled(room);
    }

    public static bool IsWatermarkEnabled<T>(Folder<T> room)
    {
        return room?.SettingsWatermark != null;
    }

    public static async Task<Folder<T>> GetParentRoom<T>(FileEntry<T> file, IFolderDao<T> folderDao)
    {
        return await folderDao.GetParentFoldersAsync(file.ParentId).FirstOrDefaultAsync(f => f.IsRoom);
    }
}
