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
/// <see cref="ASC.Files.Core.Core.AI.KnowledgeWebsiteManager.RetryVectorizationAsync"/>: two calls that read a failed website
/// before either of them moved it queue its indexing once, since the conditional update moves the row for one of them.
/// The integration suite cannot hold both calls at that point: a call that reads the website after the other has moved it
/// finds it <c>InProgress</c> with no task holding it and queues it once more by design. The socket events have no hub here;
/// their failures are logged and do not stop the call.
/// </summary>
public class KnowledgeWebsiteRetryOnceTests
{
    private const int RoomId = 5;
    private const int WebsiteId = 3_100_001;

    [Fact]
    public async Task Retry_TwoCallsReadTheWebsiteFailed_QueueItsIndexingOnce()
    {
        var website = new StoredKnowledgeWebsite { Id = WebsiteId, RoomId = RoomId, Status = VectorizationStatus.Failed };
        var queued = new List<int>();
        var read = new KnowledgeWebsite(WebsiteId, RoomId, website.Url, website.Title, website.CreateBy, website.CreateOn, VectorizationStatus.Failed);

        var first = await Manager(website, queued).RetryVectorizationAsync(Room(), [read]);
        var second = await Manager(website, queued).RetryVectorizationAsync(Room(), [read]);

        queued.Should().Equal(WebsiteId);
        first.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((WebsiteId, VectorizationStatus.InProgress));
        second.Select(w => (w.Id, w.VectorizationStatus)).Should().Equal((WebsiteId, VectorizationStatus.InProgress));
    }

    private static Folder<int> Room()
    {
        return new Folder<int>(null) { Id = RoomId, FolderType = FolderType.KnowledgeRoom, RootFolderType = FolderType.AiHub };
    }

    private static ASC.Files.Core.Core.AI.KnowledgeWebsiteManager Manager(StoredKnowledgeWebsite website, List<int> queued)
    {
        var eventBus = StubProxy<IEventBus>.Create(new()
        {
            [nameof(IEventBus.PublishAsync)] = args =>
            {
                queued.Add(((ASC.Files.Core.Vectorization.Events.KnowledgeWebsiteVectorizationIntegrationEvent)args![0]!).WebsiteId);

                return Task.CompletedTask;
            }
        });

        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(StoredKnowledgeWebsites.TenantId, "portal"));

        return new ASC.Files.Core.Core.AI.KnowledgeWebsiteManager(null!, new AiProjectRoomDao(new RequeuedWebsite(website), null!), null!, TestAccount.SignIn(Guid.NewGuid()), tenantManager,
            null!, null!, new VectorizationHelper(new InMemoryHeartBeatMonitor()), eventBus, new RecordingLogger<ASC.Files.Core.Core.AI.KnowledgeWebsiteManager>());
    }

    /// <summary>
    /// One row of <c>files_knowledge_website</c> behind the queries of the retry: an update moves it to <c>InProgress</c>
    /// only when the state the command expects is the stored one, a read answers the stored one.
    /// </summary>
    private sealed class RequeuedWebsite(StoredKnowledgeWebsite website) : DbCommandInterceptor, IDbContextFactory<FilesDbContext>
    {
        public FilesDbContext CreateDbContext()
        {
            return new FilesDbContext(RecordedFilesCommand.ClosedOptions().AddInterceptors(this).Options);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var where = command.CommandText[command.CommandText.IndexOf("WHERE", StringComparison.Ordinal)..];
            var condition = Regex.Match(where, @"`vectorization_status` = (?<value>@?\w+)");
            var value = condition.Groups["value"].Value;
            var expected = condition.Success ? Convert.ToInt32(value.StartsWith('@') ? command.Parameters[value].Value : value, CultureInfo.InvariantCulture) : (int?)null;
            var matches = expected is null || expected == (int)website.Status;

            if (matches)
            {
                website.Status = VectorizationStatus.InProgress;
            }

            return new ValueTask<InterceptionResult<int>>(InterceptionResult<int>.SuppressWithResult(matches ? 1 : 0));
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            var select = command.CommandText[..command.CommandText.IndexOf("FROM", StringComparison.Ordinal)];
            var values = Regex.Matches(select, @"`\w+`\.`(\w+)`").Select(m => (Column: m.Groups[1].Value, website.Value(m.Groups[1].Value).Type, website.Value(m.Groups[1].Value).Value)).ToList();
            var table = new DataTable { Locale = CultureInfo.InvariantCulture };

            foreach (var (column, type, _) in values)
            {
                table.Columns.Add(column, type);
            }

            table.Rows.Add([.. values.Select(v => v.Value ?? DBNull.Value)]);

            return new ValueTask<InterceptionResult<DbDataReader>>(InterceptionResult<DbDataReader>.SuppressWithResult(table.CreateDataReader()));
        }
    }
}
