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

/// <summary>
/// The end-to-end encrypted rooms app switches the private rooms on and off for a portal. While it is off, no private
/// room, folder or file of one is listed, served or created; the records stay, so turning the app on brings them back.
/// The key routes of a user are not behind it.
/// </summary>
[Scope]
public class PrivateRoomsGate(AppSettingsService appSettingsService, TenantManager tenantManager, IDaoFactory daoFactory, IHttpContextAccessor httpContextAccessor = null)
{
    public const string AppId = "e2e-rooms";

    // Asked for every private entry a request checks; the answer is kept for the request (this service is scoped), not
    // across requests, so a change of the app is seen by the next request. It is kept with its tenant. A scope without
    // a request (a file operation, a background task) can run on after the app is switched, so it keeps nothing and
    // asks every time. Several workers of one request ask at once (the rows of a listing, the sections of
    // GET files/@root), so the pair is one reference, replaced whole: a reader never sees half of it.
    private EnabledForTenant _enabled;

    public async Task<bool> IsEnabledAsync()
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var cached = _enabled;
        if (cached == null || cached.TenantId != tenantId)
        {
            cached = new EnabledForTenant(tenantId, await appSettingsService.GetAppAsync(tenantId, AppId) is { Enabled: true });

            if (httpContextAccessor?.HttpContext != null)
            {
                _enabled = cached;
            }
        }

        return cached.Enabled;
    }

    private sealed record EnabledForTenant(int TenantId, bool Enabled);

    /// <summary>
    /// Whether the entry is a private room or lies in one while the app is off. A caller that has already read the
    /// room the entry lies in passes it as <paramref name="room"/>.
    /// </summary>
    public async Task<bool> IsHiddenAsync<T>(FileEntry<T> entry, Folder<T> room = null)
    {
        if (entry == null || IsKnownOutsidePrivateRooms(entry, room))
        {
            return false;
        }

        if (entry is not FileEntry<int>)
        {
            // where an entry of a connected storage lies is asked from its provider, so the state of the app goes first
            return !await IsEnabledAsync() && await DocSpaceHelper.IsOrLocatedInPrivateRoomAsync(entry, daoFactory.GetCacheFolderDao<T>());
        }

        // A stored entry is asked where it lies first: the chain of its parents is read once per request and the access
        // check that follows needs it too, while the state of the app is a query that only an entry of a private room
        // has to wait for.
        return await DocSpaceHelper.IsOrLocatedInPrivateRoomAsync(entry, daoFactory.GetCacheFolderDao<T>()) && !await IsEnabledAsync();
    }

    /// <summary>
    /// Whether the entry is seen, without a read, to be neither a private room nor in one: such an entry is shown
    /// whatever the state of the app, so the app is not asked about it. False means "not seen", not "private". It
    /// follows <see cref="DocSpaceHelper.IsOrLocatedInPrivateRoomAsync{T}"/>: a room says it itself, nothing outside
    /// the rooms and the archive lies in a room, the root of those sections lies in none, and for the rest the answer
    /// is the room the caller has read, when that is a room.
    /// </summary>
    internal static bool IsKnownOutsidePrivateRooms<T>(FileEntry<T> entry, Folder<T> room)
    {
        if (entry is Folder<T> { IsRoom: true } itself)
        {
            return !itself.SettingsPrivate;
        }

        if (entry.RootFolderType is not (FolderType.VirtualRooms or FolderType.Archive))
        {
            return true;
        }

        if (entry is Folder<T> { FolderType: FolderType.VirtualRooms or FolderType.Archive })
        {
            return true;
        }

        return room is { IsRoom: true, SettingsPrivate: false };
    }

    /// <summary>Answers 404 for an entry that <see cref="IsHiddenAsync{T}"/> hides.</summary>
    public async Task ThrowIfHiddenAsync<T>(FileEntry<T> entry, Folder<T> room = null)
    {
        if (await IsHiddenAsync(entry, room))
        {
            throw new ItemNotFoundException(entry.FileEntryType == FileEntryType.File
                ? FilesCommonResource.ErrorMessage_FileNotFound
                : FilesCommonResource.ErrorMessage_FolderNotFound);
        }
    }

    /// <summary>Answers 403 to a request for a new private room while the app is off.</summary>
    public async Task DemandEnabledAsync()
    {
        if (!await IsEnabledAsync())
        {
            throw new InvalidOperationException(FilesCommonResource.ErrorMessage_PrivateRoomsAppOff);
        }
    }
}
