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
/// What the log says of a pass of the sweep over the files and the websites marked deleted that did not reach its end: how
/// many of them it sent again, and a failure only when there was one.
/// </summary>
public class OrphanVectorsSweepTests
{
    private const int BatchSize = 100;

    private readonly RecordingLogger<OrphanVectorsCleanerService> _logger = new();

    [Theory]
    [InlineData(true, "orphan vector")]
    [InlineData(false, "websites")]
    public async Task Sweep_TheSecondBatchIsNotRead_TheFirstIsCounted(bool files, string logged)
    {
        var marked = Marked(files);
        var sent = 0;

        await SweepAsync(marked, () =>
        {
            if (++sent == BatchSize)
            {
                marked.ReadFailure = new TimeoutException("database");
            }
        }, TestContext.Current.CancellationToken);

        sent.Should().Be(BatchSize);
        _logger.Information.Should().ContainSingle().Which.Should().Contain($"Requeued {BatchSize} ").And.Contain(logged);
        _logger.Errors.Should().ContainSingle(error => error.Contains(logged));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sweep_TheWorkerStopsDuringARead_IsNotAnError(bool files)
    {
        using var stop = new CancellationTokenSource();
        var marked = Marked(files);
        marked.BeforeRead = () =>
        {
            stop.Cancel();
            stop.Token.ThrowIfCancellationRequested();
        };

        await Record.ExceptionAsync(() => SweepAsync(marked, () => { }, stop.Token));

        stop.IsCancellationRequested.Should().BeTrue();
        _logger.Errors.Should().BeEmpty();
    }

    private static StoredKnowledgeWebsites Marked(bool files)
    {
        var ids = Enumerable.Range(1, BatchSize);

        return files
            ? new StoredKnowledgeWebsites { MarkedFiles = [.. ids] }
            : new StoredKnowledgeWebsites([.. ids.Select(id => new StoredKnowledgeWebsite { Id = id, RoomId = 5, Deleted = true })]);
    }

    private async Task SweepAsync(StoredKnowledgeWebsites marked, Action onSent, CancellationToken cancellationToken)
    {
        var eventBus = StubProxy<IEventBus>.Create(new Dictionary<string, Func<object?[]?, object?>>
        {
            [nameof(IEventBus.PublishAsync)] = _ =>
            {
                onSent();

                return Task.CompletedTask;
            }
        });

        using var service = new Sweep(_logger, marked, eventBus);

        await service.RunAsync(cancellationToken);
    }

    private sealed class Sweep(ILogger<OrphanVectorsCleanerService> logger, StoredKnowledgeWebsites marked, IEventBus eventBus)
        : OrphanVectorsCleanerService(logger, null!, new ConfigurationBuilder().Build(), marked, eventBus)
    {
        public Task RunAsync(CancellationToken cancellationToken)
        {
            return ExecuteTaskAsync(cancellationToken);
        }
    }
}
