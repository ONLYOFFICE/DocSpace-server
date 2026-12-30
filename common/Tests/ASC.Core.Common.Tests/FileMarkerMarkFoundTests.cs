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
/// <see cref="FileMarker.RemoveMarkAsNewAsync{T}"/> of an entry that has a mark tells the tag DAO that the account owns
/// a linked "new" tag before it reads the marks around the entry: what is removed, and what the notice of the section
/// says, does not rest on an answer the request read before the mark was made.
/// </summary>
public class FileMarkerMarkFoundTests
{
    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly List<string> _steps = [];
    private readonly List<Guid> _told = [];
    private readonly FileMarker _marker;
    private bool _hasMark = true;

    public FileMarkerMarkFoundTests()
    {
        var tagDao = StubProxy<ITagDao<int>>.Create(new()
        {
            [nameof(ITagDao<>.GetNewTagsAsync)] = args =>
            {
                // two arguments look up the mark of one entry, three read the marks under a folder
                if (args!.Length == 2)
                {
                    _steps.Add("mark of the entry");

                    return _hasMark
                        ? new[] { new Tag { Name = "new", Type = TagType.New, Owner = _account, Count = 1 } }.ToAsyncEnumerable()
                        : AsyncEnumerable.Empty<Tag>();
                }

                _steps.Add("marks under the folder");

                throw new EndOfTestException();
            },
            [nameof(ITagDao<>.NoteNewTagOwner)] = args =>
            {
                _steps.Add("told");
                _told.Add((Guid)args![0]!);

                return null;
            }
        });

        var folderDao = StubProxy<IFolderDao<int>>.Create(new()
        {
            [nameof(IFolderDao<>.GetFolderIDUserAsync)] = _ => Task.FromResult(100),
            [nameof(IFolderDao<>.GetFolderIDPrivacyAsync)] = _ => Task.FromResult(0),
            [nameof(IFolderDao<>.GetParentFoldersAsync)] = _ =>
            {
                _steps.Add("parents of the file");

                throw new EndOfTestException();
            }
        });

        var daoFactory = StubProxy<IDaoFactory>.Create(new()
        {
            [nameof(IDaoFactory.GetTagDao)] = _ => tagDao,
            [nameof(IDaoFactory.GetFolderDao)] = _ => folderDao
        });

        var securityContext = new SecurityContext(null!, null!, null!, TestAccount.SignIn(_account), null!, null!, null!, null!, null!, null!);

        _marker = new FileMarker(null!, null!, daoFactory, null!, null!, securityContext, null!, null!, null!, null!, null!, null!, null!);
    }

    [Fact]
    public async Task RemoveMarkAsNew_FolderThatHasAMark_TellsTheDaoBeforeTheMarksUnderItAreRead()
    {
        var remove = () => _marker.RemoveMarkAsNewAsync(new Folder<int>(null) { Id = 7, FolderType = FolderType.DEFAULT }).AsTask();

        await remove.Should().ThrowAsync<EndOfTestException>();
        _steps.Should().Equal("mark of the entry", "told", "marks under the folder");
        _told.Should().Equal(_account);
    }

    [Fact]
    public async Task RemoveMarkAsNew_FileThatHasAMark_TellsTheDaoBeforeItsParentsAreUpdated()
    {
        var remove = () => _marker.RemoveMarkAsNewAsync(new File<int>(null) { Id = 9, ParentId = 7 }).AsTask();

        await remove.Should().ThrowAsync<EndOfTestException>();
        _steps.Should().Equal("mark of the entry", "told", "parents of the file");
        _told.Should().Equal(_account);
    }

    [Fact]
    public async Task RemoveMarkAsNew_EntryWithoutAMark_TellsNothing()
    {
        _hasMark = false;

        await _marker.RemoveMarkAsNewAsync(new Folder<int>(null) { Id = 7, FolderType = FolderType.DEFAULT });

        _steps.Should().Equal("mark of the entry");
    }

    // the test stops the removal where the reads that depend on the answer begin
    private sealed class EndOfTestException : Exception;
}
