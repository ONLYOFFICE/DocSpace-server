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

/// <summary>
/// The folder that several files are saved into one after another, with what a save reads about it: the room above the
/// folder. A caller that copies many files into one folder passes the same instance with each of them, so the folder and
/// the room above it are read for the first file and not for every file; with a room quota the room is still read for
/// every file, inside the quota lock. The caller makes the instance with a folder it has just read, and decides how
/// long it is used: what it holds is as old as that read, so the caller reads the folder again and makes a new
/// instance when that is too old.
/// </summary>
public sealed class FileSaveDestination<T>(Folder<T> folder)
{
    /// <summary>
    /// For how long a caller keeps one instance before it reads the folder again. A folder moved in that time still
    /// gets the files saved meanwhile, with the checks, the quota and the owner of the used space taken from where the
    /// folder was when it was read. A folder deleted in that time gets none: the save finds no folder above the file
    /// and rolls the row of the file back.
    /// </summary>
    public static readonly TimeSpan KnownFor = TimeSpan.FromSeconds(2);

    private readonly long _readAt = Stopwatch.GetTimestamp();

    public Folder<T> Folder { get; } = folder ?? throw new ArgumentNullException(nameof(folder));

    /// <summary>Whether the instance was made longer ago than <see cref="KnownFor"/>.</summary>
    public bool IsOld => Stopwatch.GetElapsedTime(_readAt) > KnownFor;

    /// <summary>The id and the type of the room above the folder, once a save has read them; -1 for no room.</summary>
    internal (int Id, FolderType Type)? RoomInfo { get; set; }

    /// <summary>The room above the folder, once a save has read it.</summary>
    internal Folder<T> Room { get; set; }
}
