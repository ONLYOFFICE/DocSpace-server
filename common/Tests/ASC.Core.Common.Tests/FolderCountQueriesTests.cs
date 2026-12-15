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
/// The two counts of the folders directly in a folder, by the statement each sends: the one a quota is checked
/// against does not depend on the caller, the total of a listing leaves out the folders the caller has a Restrict
/// record on. No database is asked: the command is recorded before it is sent.
/// </summary>
public class FolderCountQueriesTests
{
    private static readonly CommandRecorder _recorder = new();
    private static readonly ClosedConnection _closedConnection = new();

    [Fact]
    public async Task CountChildFoldersAsync_TheCountOfAQuota_ReadsNoShareRecordAndTakesNoUser()
    {
        var recorded = await RecordAsync(context => context.CountChildFoldersAsync(42));

        recorded.Sql.Should().Contain("files_folder_tree").And.NotContain("files_security");
        recorded.Parameters.Should().Be(1);
    }

    [Fact]
    public async Task CountListedFoldersAsync_TheTotalOfAListing_LeavesOutTheFoldersOfTheUsersRestrictRecords()
    {
        var recorded = await RecordAsync(context => context.CountListedFoldersAsync(1, 42, Guid.NewGuid()));

        recorded.Sql.Should().Contain("files_folder_tree").And.Contain("NOT EXISTS").And.Contain("files_security");
        recorded.Parameters.Should().Be(3);
    }

    /// <summary>
    /// The rows that reserve blocks of file ids carry the tenant <c>FileIdAllocator.MarkTenantId</c>. The readers of
    /// the files table that name no tenant join it to the active portals (the search indexer), and that tenant is
    /// seeded as a suspended one, so its rows are not among theirs.
    /// </summary>
    [Fact]
    public void MarkTenant_IsSeededAsATenantThatIsNotActive()
    {
        using var context = new FilesDbContext(Options().Options);
        var model = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>(context).Model;

        var seeded = model.FindEntityType(typeof(ASC.Core.Common.EF.Model.DbTenant))!.GetSeedData()
            .Where(row => Equals(row[nameof(ASC.Core.Common.EF.Model.DbTenant.Id)], FileIdAllocator.MarkTenantId))
            .ToList();

        seeded.Should().ContainSingle().Which[nameof(ASC.Core.Common.EF.Model.DbTenant.Status)].Should().Be(TenantStatus.Suspended);
    }

    [Fact]
    public async Task DeleteFileIdMarksAsync_RemovesRowsOfTheMarkTenantOnly()
    {
        var recorded = await Assert.ThrowsAsync<RecordedCommandException>(async () =>
        {
            await using var context = new FilesDbContext(Options().Options);
            await context.DeleteFileIdMarksAsync(100);
        });

        recorded.Sql.Should().StartWith("DELETE").And.Contain("files_file").And.Contain("`tenant_id` = -1");
    }

    private static async Task<RecordedCommandException> RecordAsync(Func<FilesDbContext, Task> run)
    {
        await using var context = new FilesDbContext(Options().Options);

        return await Assert.ThrowsAsync<RecordedCommandException>(() => run(context));
    }

    private static DbContextOptionsBuilder<FilesDbContext> Options()
    {
        return new DbContextOptionsBuilder<FilesDbContext>()
            .EnableServiceProviderCaching(false)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .UseMySql("Server=localhost;Database=none;User ID=none", ServerVersion.Parse("8.4.0-mysql"), providerOptions => providerOptions.UseMicrosoftJson())
            .AddInterceptors(_recorder, _closedConnection);
    }

    /// <summary>Carries the command the provider was about to send; throwing it ends the query before any database is asked.</summary>
    private sealed class RecordedCommandException(string sql, int parameters) : Exception
    {
        public string Sql => sql;
        public int Parameters => parameters;
    }

    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            throw new RecordedCommandException(command.CommandText.ReplaceLineEndings(" "), command.Parameters.Count);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            throw new RecordedCommandException(command.CommandText.ReplaceLineEndings(" "), command.Parameters.Count);
        }
    }

    private sealed class ClosedConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            return new ValueTask<InterceptionResult>(InterceptionResult.Suppress());
        }

        public override ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
        {
            return new ValueTask<InterceptionResult>(InterceptionResult.Suppress());
        }
    }
}
