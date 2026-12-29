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
/// The order in which a delete operation sends files to the trash (<see cref="TrashBatch{T}"/>): the files that go
/// together are moved before a file that goes by itself, so a failure of that file finds the ones before it in the
/// trash, as when each file was sent there in its turn.
/// </summary>
public class TrashBatchTests
{
    [Fact]
    public async Task Alone_FilesWaitBeforeIt_AreMovedFirst()
    {
        List<string> steps = [];
        var batch = NewBatch(100, steps);

        await batch.AddAsync(NewFile(1));
        await batch.AddAsync(NewFile(2));
        await batch.AloneAsync(() =>
        {
            steps.Add("alone 3");

            return Task.CompletedTask;
        });

        steps.Should().Equal("moved 1,2", "alone 3");
    }

    [Fact]
    public async Task Alone_ItsWorkFails_TheFilesBeforeItAreInTheTrash()
    {
        List<string> steps = [];
        var batch = NewBatch(100, steps);

        await batch.AddAsync(NewFile(1));
        await batch.AddAsync(NewFile(2));
        var alone = () => batch.AloneAsync(() => throw new InvalidOperationException("the file cannot be moved"));

        await alone.Should().ThrowAsync<InvalidOperationException>();
        steps.Should().Equal("moved 1,2");
    }

    /// <summary>
    /// The files are handed over as soon as the batch is full, so a cancellation of the operation between two files
    /// leaves only those collected since then where they were.
    /// </summary>
    [Theory]
    [InlineData(2, 5, "moved 1,2", "moved 3,4")]
    [InlineData(3, 5, "moved 1,2,3")]
    [InlineData(5, 5, "moved 1,2,3,4,5")]
    [InlineData(6, 5)]
    public async Task Add_AsManyFilesWaitAsTheBatchHolds_MovesThem(int size, int files, params string[] moves)
    {
        List<string> steps = [];
        var batch = NewBatch(size, steps);

        for (var id = 1; id <= files; id++)
        {
            (await batch.AddAsync(NewFile(id))).Should().BeTrue();
        }

        steps.Should().Equal(moves);
    }

    [Fact]
    public async Task Add_FileListedTwice_IsTakenOnceAlsoAfterItWasMoved()
    {
        List<string> steps = [];
        var batch = NewBatch(2, steps);

        (await batch.AddAsync(NewFile(1))).Should().BeTrue();
        (await batch.AddAsync(NewFile(1))).Should().BeFalse();
        (await batch.AddAsync(NewFile(2))).Should().BeTrue();
        (await batch.AddAsync(NewFile(1))).Should().BeFalse();
        await batch.MoveAsync();

        steps.Should().Equal("moved 1,2");
    }

    [Fact]
    public async Task Move_NothingWaits_MovesNothing()
    {
        List<string> steps = [];
        var batch = NewBatch(2, steps);

        await batch.MoveAsync();
        await batch.AloneAsync(() => Task.CompletedTask);

        steps.Should().BeEmpty();
    }

    /// <summary>
    /// The end of the list: the files that wait go to the trash before the first file is deleted for good, so a
    /// failure of a delete finds them moved.
    /// </summary>
    [Fact]
    public async Task End_FilesWaitAndDeletesFollow_TheFilesAreMovedBeforeTheFirstDelete()
    {
        List<string> steps = [];
        var batch = NewBatch(100, steps);

        await batch.AddAsync(NewFile(1));
        await batch.AddAsync(NewFile(2));
        await batch.EndAsync(["a", "b"], chunk =>
        {
            steps.Add("deleted " + chunk);

            return Task.CompletedTask;
        }, TestContext.Current.CancellationToken);

        steps.Should().Equal("moved 1,2", "deleted a", "deleted b");
    }

    [Fact]
    public async Task End_ADeleteFails_TheFilesThatWaitedAreInTheTrash()
    {
        List<string> steps = [];
        var batch = NewBatch(100, steps);

        await batch.AddAsync(NewFile(1));
        var end = () => batch.EndAsync(["a"], _ => throw new InvalidOperationException("the tags cannot be read"), TestContext.Current.CancellationToken);

        await end.Should().ThrowAsync<InvalidOperationException>();
        steps.Should().Equal("moved 1");
    }

    /// <summary>A cancelled operation deletes no further part of its files for good.</summary>
    [Fact]
    public async Task End_OperationCancelledDuringADelete_DeletesNoFurtherPart()
    {
        List<string> steps = [];
        var batch = NewBatch(100, steps);
        using var cancellation = new CancellationTokenSource();

        var end = () => batch.EndAsync(["a", "b", "c"], chunk =>
        {
            steps.Add("deleted " + chunk);
            cancellation.Cancel();

            return Task.CompletedTask;
        }, cancellation.Token);

        await end.Should().ThrowAsync<OperationCanceledException>();
        steps.Should().Equal("deleted a");
    }

    /// <summary>
    /// The move of several files to the trash did not answer for these files, so where they are is read again. One
    /// that is in the trash now is not sent there a second time, and one still in the folder it was listed in goes by
    /// itself.
    /// </summary>
    [Fact]
    public async Task Locate_FilesAreReadAgain_OnlyThoseStillInTheirFolderGoOneByOne()
    {
        var outcome = await TrashBatch<int>.LocateAsync(ListedIn((1, 5), (2, 5), (3, 6)), () => Task.FromResult(new Dictionary<int, int> { [1] = Trash, [2] = 5, [3] = Trash }), Trash, _ => { });

        outcome.InTrash.Should().BeEquivalentTo([1, 3]);
        outcome.OneByOne.Should().BeEquivalentTo([2]);
        outcome.NotFound.Should().BeEmpty();
        outcome.Unknown.Should().BeEmpty();
    }

    /// <summary>
    /// Somebody moved the file to another folder in the meantime. The rights were checked for the folder it was listed
    /// in, so it does not go to the trash by them: it is not found.
    /// </summary>
    [Fact]
    public async Task Locate_FileNowInAnotherFolder_IsNotFoundAndDoesNotGoOneByOne()
    {
        var outcome = await TrashBatch<int>.LocateAsync(ListedIn((1, 5), (2, 5)), () => Task.FromResult(new Dictionary<int, int> { [1] = 5, [2] = 6 }), Trash, _ => { });

        outcome.OneByOne.Should().BeEquivalentTo([1]);
        outcome.NotFound.Should().BeEquivalentTo([2]);
        outcome.InTrash.Should().BeEmpty();
    }

    /// <summary>A file the read does not return was deleted for good in the meantime: not found, and not moved.</summary>
    [Fact]
    public async Task Locate_FileTheReadDoesNotReturn_IsNotFoundAndDoesNotGoOneByOne()
    {
        var outcome = await TrashBatch<int>.LocateAsync(ListedIn((1, 5), (2, 5)), () => Task.FromResult(new Dictionary<int, int> { [1] = 5 }), Trash, _ => { });

        outcome.OneByOne.Should().BeEquivalentTo([1]);
        outcome.NotFound.Should().BeEquivalentTo([2]);
    }

    /// <summary>The files cannot be read again either: where they are stays unknown, and none of them is moved.</summary>
    [Fact]
    public async Task Locate_TheFilesCannotBeReadAgain_NoneIsMoved()
    {
        List<Exception> failures = [];

        var outcome = await TrashBatch<int>.LocateAsync(ListedIn((1, 5), (2, 5)), () => throw new TimeoutException("the database does not answer"), Trash, failures.Add);

        outcome.InTrash.Should().BeEmpty();
        outcome.OneByOne.Should().BeEmpty();
        outcome.NotFound.Should().BeEmpty();
        outcome.Unknown.Should().BeEquivalentTo([1, 2]);
        failures.Should().ContainSingle().Which.Should().BeOfType<TimeoutException>();
    }

    private const int Trash = 9;

    private static Dictionary<int, int> ListedIn(params (int File, int Folder)[] files)
    {
        return files.ToDictionary(f => f.File, f => f.Folder);
    }

    private static TrashBatch<int> NewBatch(int size, List<string> steps)
    {
        return new TrashBatch<int>(size, files =>
        {
            steps.Add("moved " + string.Join(",", files.Select(f => f.Id)));

            return Task.CompletedTask;
        });
    }

    private static File<int> NewFile(int id)
    {
        return new File<int>(null) { Id = id, Title = "Report.docx", RootFolderType = FolderType.USER };
    }
}
