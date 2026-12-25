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
/// What a list of AI rooms costs: <see cref="AiHubRoomsInfoProvider"/> sends the same commands for a list of 50 rooms as
/// for one room, as long as the caller hands it the whole list.
/// </summary>
public class AiHubRoomsInfoProviderQueriesTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    public async Task GetKnowledgeRoomsInfo_AnyNumberOfRooms_SendsOneCommandForTheFilesAndOneForTheWebsites(int rooms)
    {
        var commands = await RecordAsync(provider => provider.GetKnowledgeRoomsInfoAsync(KnowledgeRooms(rooms)));

        commands.Should().HaveCount(2);
        commands.Should().ContainSingle(sql => sql.Contains("`files_file_vectorization`"));
        commands.Should().ContainSingle(sql => sql.Contains("`files_knowledge_website`"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    public async Task GetLinkedProjectsCounts_AnyNumberOfRooms_SendsOneCommand(int rooms)
    {
        var commands = await RecordAsync(provider => provider.GetLinkedProjectsCountsAsync(KnowledgeRooms(rooms)));

        commands.Should().ContainSingle();
    }

    [Fact]
    public async Task ListWithoutAiRooms_SendsNoCommand()
    {
        var folders = new List<FileEntry>
        {
            new Folder<int>(null!) { Id = 1, FolderType = FolderType.CustomRoom, RootFolderType = FolderType.VirtualRooms },
            new Folder<string>(null!) { Id = "webdav-1", FolderType = FolderType.CustomRoom, RootFolderType = FolderType.VirtualRooms }
        };

        var commands = await RecordAsync(async provider =>
        {
            await provider.GetKnowledgeRoomsInfoAsync(folders);
            await provider.GetLinkedProjectsCountsAsync(folders);
            await provider.GetSummariesAsync(folders);
        });

        commands.Should().BeEmpty();
    }

    private static List<FileEntry> KnowledgeRooms(int count)
    {
        return [.. Enumerable.Range(1, count).Select(id => new Folder<int>(null!) { Id = id, FolderType = FolderType.KnowledgeRoom, RootFolderType = FolderType.AiHub })];
    }

    private static async Task<List<string>> RecordAsync(Func<AiHubRoomsInfoProvider, Task> read)
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal"));
        var contexts = new RecordingContexts();

        await read(new AiHubRoomsInfoProvider(new AiProjectRoomDao(contexts, null!), null!, null!, null!, tenantManager, null!));

        return contexts.Commands;
    }

    /// <summary>Contexts whose reads are recorded and find nothing; no database is asked.</summary>
    private sealed class RecordingContexts : DbCommandInterceptor, IDbContextFactory<FilesDbContext>
    {
        public List<string> Commands { get; } = [];

        public FilesDbContext CreateDbContext()
        {
            return new FilesDbContext(RecordedFilesCommand.ClosedOptions().AddInterceptors(this).Options);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);

            return new ValueTask<InterceptionResult<DbDataReader>>(InterceptionResult<DbDataReader>.SuppressWithResult(new DataTable { Locale = CultureInfo.InvariantCulture }.CreateDataReader()));
        }
    }
}
