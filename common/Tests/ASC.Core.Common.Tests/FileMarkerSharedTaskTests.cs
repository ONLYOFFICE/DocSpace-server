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
/// Which files of a copy or a move share one task of "new" marks (<see cref="FileMarker.MarkFilesAsNewAsync{T}"/>) and
/// which keep the task of their own, where the recipients are taken from the file: a PDF of a room, an entry of a
/// project, a file that is not in the internal storage.
/// </summary>
public class FileMarkerSharedTaskTests
{
    [Theory]
    [InlineData("Report.docx", FolderType.VirtualRooms)]
    [InlineData("Report.docx", FolderType.USER)]
    [InlineData("Form.pdf", FolderType.USER)]
    [InlineData("Form.pdf", FolderType.Archive)]
    public void IsMarkedOnItsOwn_InternalFileWithReadersAsRecipients_SharesTheTask(string title, FolderType root)
    {
        FileMarker.IsMarkedOnItsOwn(new File<int>(null) { Id = 7, Title = title, RootFolderType = root }).Should().BeFalse();
    }

    [Fact]
    public void IsMarkedOnItsOwn_PdfOfARoom_KeepsItsOwnTask()
    {
        FileMarker.IsMarkedOnItsOwn(new File<int>(null) { Id = 7, Title = "Form.pdf", RootFolderType = FolderType.VirtualRooms }).Should().BeTrue();
    }

    [Fact]
    public void IsMarkedOnItsOwn_EntryOfAProject_KeepsItsOwnTask()
    {
        FileMarker.IsMarkedOnItsOwn(new File<int>(null) { Id = 7, Title = "Report.docx", RootFolderType = FolderType.BUNCH }).Should().BeTrue();
    }

    [Fact]
    public void IsMarkedOnItsOwn_FileOfAThirdPartyAccount_KeepsItsOwnTask()
    {
        FileMarker.IsMarkedOnItsOwn(new File<int>(null) { Id = 7, Title = "Report.docx", RootFolderType = FolderType.USER, ProviderKey = "WebDav" }).Should().BeTrue();
    }

    [Fact]
    public void IsMarkedOnItsOwn_FileWithATextId_KeepsItsOwnTask()
    {
        FileMarker.IsMarkedOnItsOwn(new File<string>(null) { Id = "sbox-1-7", Title = "Report.docx", RootFolderType = FolderType.USER }).Should().BeTrue();
    }

    [Fact]
    public async Task MarkInParts_ReadOfOnePartFails_TheFilesOfTheOtherPartsAreMarked()
    {
        List<int> marked = [];
        List<Exception> failures = [];
        List<(int Untouched, int InWork)> left = [];

        await FileMarker.MarkInPartsAsync<int>([1, 2, 3, 4, 5], 2,
            part => part.Contains(3) ? throw new InvalidOperationException("the database does not answer") : Task.FromResult(part.ToDictionary(id => id, NewFile)),
            file =>
            {
                marked.Add(file.Id);

                return Task.CompletedTask;
            },
            failures.Add,
            (untouched, inWork) => left.Add((untouched, inWork)),
            TestContext.Current.CancellationToken);

        marked.Should().Equal(1, 2, 5);
        failures.Should().ContainSingle();
        left.Should().BeEmpty();
    }

    [Fact]
    public async Task MarkInParts_MarkOfOneFileFails_TheFilesAfterItAreMarked()
    {
        List<int> marked = [];
        List<Exception> failures = [];
        List<(int Untouched, int InWork)> left = [];

        await FileMarker.MarkInPartsAsync<int>([1, 2, 3], 2,
            part => Task.FromResult(part.ToDictionary(id => id, NewFile)),
            file =>
            {
                if (file.Id == 1)
                {
                    throw new InvalidOperationException("the recipients cannot be read");
                }

                marked.Add(file.Id);

                return Task.CompletedTask;
            },
            failures.Add,
            (untouched, inWork) => left.Add((untouched, inWork)),
            TestContext.Current.CancellationToken);

        marked.Should().Equal(2, 3);
        failures.Should().ContainSingle();
    }

    /// <summary>
    /// The task was cancelled while a step ran: what the step throws then ends the walk, with no failure reported for
    /// the files left. How many of them got no mark is reported once, so the log of the task can say it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MarkInParts_TaskCancelledDuringAStep_EndsTheWalkAndReportsNoFailure(bool whileReading)
    {
        List<int> marked = [];
        List<Exception> failures = [];
        List<(int Untouched, int InWork)> left = [];
        using var cancellation = new CancellationTokenSource();

        var walk = () => FileMarker.MarkInPartsAsync<int>([1, 2, 3, 4, 5], 2,
            part =>
            {
                if (whileReading && part.Contains(3))
                {
                    cancellation.Cancel();
                    throw new OperationCanceledException(cancellation.Token);
                }

                return Task.FromResult(part.ToDictionary(id => id, NewFile));
            },
            file =>
            {
                if (!whileReading && file.Id == 3)
                {
                    cancellation.Cancel();
                    throw new OperationCanceledException(cancellation.Token);
                }

                marked.Add(file.Id);

                return Task.CompletedTask;
            },
            failures.Add,
            (untouched, inWork) => left.Add((untouched, inWork)),
            cancellation.Token);

        await walk.Should().ThrowAsync<OperationCanceledException>();
        marked.Should().Equal(1, 2);
        failures.Should().BeEmpty();

        // the read of a part gave its files no mark; a file whose marking was interrupted may have a part of its marks
        left.Should().Equal(whileReading ? (3, 0) : (2, 1));
    }

    /// <summary>
    /// A step that ended normally does not hide the cancellation of the task: the walk stops before the next file,
    /// also when no step throws.
    /// </summary>
    [Fact]
    public async Task MarkInParts_TaskCancelledBetweenFiles_MarksNoFurtherFile()
    {
        List<int> marked = [];
        List<Exception> failures = [];
        List<(int Untouched, int InWork)> left = [];
        using var cancellation = new CancellationTokenSource();

        var walk = () => FileMarker.MarkInPartsAsync<int>([1, 2, 3, 4, 5], 2,
            part => Task.FromResult(part.ToDictionary(id => id, NewFile)),
            file =>
            {
                marked.Add(file.Id);

                if (file.Id == 3)
                {
                    cancellation.Cancel();
                }

                return Task.CompletedTask;
            },
            failures.Add,
            (untouched, inWork) => left.Add((untouched, inWork)),
            cancellation.Token);

        await walk.Should().ThrowAsync<OperationCanceledException>();
        marked.Should().Equal(1, 2, 3);
        failures.Should().BeEmpty();
        left.Should().Equal((2, 0));
    }

    /// <summary>
    /// A cancellation a dependency raises by itself, a timeout of a request for one, is not the cancellation of the
    /// task: it costs the marks of that part or that file like any other failure, and the walk goes on.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MarkInParts_CancellationOfADependency_CostsOnlyItsOwnMarks(bool whileReading)
    {
        List<int> marked = [];
        List<Exception> failures = [];
        List<(int Untouched, int InWork)> left = [];

        await FileMarker.MarkInPartsAsync<int>([1, 2, 3, 4, 5], 2,
            part => whileReading && part.Contains(3) ? throw new TaskCanceledException("the request timed out") : Task.FromResult(part.ToDictionary(id => id, NewFile)),
            file =>
            {
                if (!whileReading && file.Id == 3)
                {
                    throw new TaskCanceledException("the request timed out");
                }

                marked.Add(file.Id);

                return Task.CompletedTask;
            },
            failures.Add,
            (untouched, inWork) => left.Add((untouched, inWork)),
            TestContext.Current.CancellationToken);

        marked.Should().Equal(whileReading ? [1, 2, 5] : [1, 2, 4, 5]);
        failures.Should().ContainSingle().Which.Should().BeOfType<TaskCanceledException>();
    }

    [Fact]
    public async Task MarkInParts_FileTheReadDoesNotReturn_GetsNoMark()
    {
        List<int> marked = [];

        await FileMarker.MarkInPartsAsync<int>([1, 2, 3], 10,
            part => Task.FromResult(part.Where(id => id != 2).ToDictionary(id => id, NewFile)),
            file =>
            {
                marked.Add(file.Id);

                return Task.CompletedTask;
            },
            _ => { },
            (_, _) => { },
            TestContext.Current.CancellationToken);

        marked.Should().Equal(1, 3);
    }

    /// <summary>
    /// The files of a part that could not be read, and a file its read did not return, have had their turn: a
    /// cancellation after them does not count them among the files that got no mark because of it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MarkInParts_TaskCancelledAfterFilesThatGotNoMark_CountsOnlyTheFilesNotReached(bool partNotRead)
    {
        List<int> marked = [];
        List<(int Untouched, int InWork)> left = [];
        using var cancellation = new CancellationTokenSource();

        var walk = () => FileMarker.MarkInPartsAsync<int>([1, 2, 3, 4, 5], 2,
            part => partNotRead && part.Contains(1)
                ? throw new InvalidOperationException("the database does not answer")
                : Task.FromResult(part.Where(id => id != 1).ToDictionary(id => id, NewFile)),
            file =>
            {
                marked.Add(file.Id);

                if (file.Id == 3)
                {
                    cancellation.Cancel();
                }

                return Task.CompletedTask;
            },
            _ => { },
            (untouched, inWork) => left.Add((untouched, inWork)),
            cancellation.Token);

        await walk.Should().ThrowAsync<OperationCanceledException>();
        marked.Should().Equal(partNotRead ? [3] : [2, 3]);
        left.Should().Equal((2, 0));
    }

    private static File<int> NewFile(int id)
    {
        return new File<int>(null) { Id = id, Title = "Report.docx", RootFolderType = FolderType.USER };
    }
}
