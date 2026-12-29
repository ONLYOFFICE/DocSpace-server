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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The retry of the transaction that sends several files to the trash (<see cref="FileDao.MovedByAttemptBefore"/>).
/// When a commit succeeds and its answer is lost, the transaction runs again and finds no file in the folders it was
/// asked about: the files the attempt before chose are in the trash then, and the answer has to stay those files.
/// The transaction moves all the files it chose or none, so one of them in the trash says that the attempt took effect;
/// a chosen file that has left the trash since is not in the answer and is not moved again.
/// </summary>
public class MoveFilesToTrashRetryTests
{
    private const int Trash = 9;

    [Fact]
    public void MovedByAttemptBefore_EveryChosenFileIsInTheTrash_IsAllOfThem()
    {
        FileDao.MovedByAttemptBefore([1, 2], [(1, Trash), (1, Trash), (2, Trash), (3, 5)], Trash).Should().Equal(1, 2);
    }

    /// <summary>
    /// One of the chosen files was restored between the two attempts: the other one is still the answer, so its events
    /// are sent and it is not sent to the trash again, and the restored one is not moved back.
    /// </summary>
    [Fact]
    public void MovedByAttemptBefore_OneChosenFileHasLeftTheTrashSince_IsTheOnesStillThere()
    {
        FileDao.MovedByAttemptBefore([1, 2], [(1, Trash), (2, 5)], Trash).Should().Equal(1);
    }

    /// <summary>A chosen file with no row was deleted for good since: the answer is the files still in the trash.</summary>
    [Fact]
    public void MovedByAttemptBefore_OneChosenFileHasNoRow_IsTheOnesStillThere()
    {
        FileDao.MovedByAttemptBefore([1, 2], [(1, Trash)], Trash).Should().Equal(1);
    }

    /// <summary>A file with one version in the trash and another in a folder is not taken for a moved one.</summary>
    [Fact]
    public void MovedByAttemptBefore_NoChosenFileIsInTheTrash_IsEmpty()
    {
        FileDao.MovedByAttemptBefore([1, 2], [(1, 5), (2, 5), (2, Trash)], Trash).Should().BeEmpty();
    }

    [Fact]
    public void MovedByAttemptBefore_NoAttemptBeforeOrNoFileChosen_IsEmpty()
    {
        FileDao.MovedByAttemptBefore(null, [(1, Trash)], Trash).Should().BeEmpty();
        FileDao.MovedByAttemptBefore([], [(1, Trash)], Trash).Should().BeEmpty();
    }
}
