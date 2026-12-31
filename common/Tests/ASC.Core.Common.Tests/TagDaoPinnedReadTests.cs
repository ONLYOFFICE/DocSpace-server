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
/// The rooms an account pinned are the same for every section a start page lists, so <c>TagDao.GetPinnedAsync</c>
/// reads them once per GET request, portal and account (<see cref="GetRequestReads"/>), and each time in any other request
/// and outside a request. The rows of the statement are given here, no database is asked; the statement itself is in
/// <see cref="TagQueriesTests"/>.
/// </summary>
public class TagDaoPinnedReadTests
{
    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _anotherAccount = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task GetRequest_TwoSections_ReadThePinsOnce_AndEachGetsItsOwnPinnedRooms()
    {
        var contexts = new PinnedContexts("5", "9");
        var dao = CreateDao(contexts, HttpMethods.Get);

        var rooms = await dao.GetPinnedAsync(_account, [Folder(5), Folder(6)]);
        var archive = await dao.GetPinnedAsync(_account, [Folder(9), Folder(10)]);

        rooms.Should().BeEquivalentTo([5]);
        archive.Should().BeEquivalentTo([9]);
        contexts.PinnedReads.Should().Be(1);
    }

    /// <summary>The pins belong to the account: another account of the same request gets a read of its own.</summary>
    [Fact]
    public async Task GetRequest_AnotherAccount_ReadsItsOwnPins()
    {
        var contexts = new PinnedContexts("5");
        var dao = CreateDao(contexts, HttpMethods.Get);

        await dao.GetPinnedAsync(_account, [Folder(5)]);
        await dao.GetPinnedAsync(_anotherAccount, [Folder(5)]);

        contexts.PinnedReads.Should().Be(2);
    }

    /// <summary>The pins belong to the portal: after the scope is switched to another portal the same account id gets a read of its own.</summary>
    [Fact]
    public async Task GetRequest_AnotherPortal_ReadsItsOwnPins()
    {
        var contexts = new PinnedContexts("5");
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        var dao = CreateDao(contexts, HttpMethods.Get, tenantManager);

        await dao.GetPinnedAsync(_account, [Folder(5)]);
        tenantManager.SetCurrentTenant(new Tenant(2, "another"));
        await dao.GetPinnedAsync(_account, [Folder(5)]);

        contexts.PinnedReads.Should().Be(2);
    }

    /// <summary>Two sections that ask at the same time, as a start page lists them: the second waits for the read of the first.</summary>
    [Fact]
    public async Task GetRequest_TwoSectionsAtTheSameTime_ReadThePinsOnce()
    {
        var contexts = new PinnedContexts("5", "9");
        var dao = CreateDao(contexts, HttpMethods.Get);

        var answers = await Task.WhenAll(dao.GetPinnedAsync(_account, [Folder(5), Folder(6)]), dao.GetPinnedAsync(_account, [Folder(9), Folder(10)]));

        answers[0].Should().BeEquivalentTo([5]);
        answers[1].Should().BeEquivalentTo([9]);
        contexts.PinnedReads.Should().Be(1);
    }

    /// <summary>A request that changes data can pin a room and read the pins after it, so it keeps no answer; a scope without a request has no end to keep one until.</summary>
    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData(null)]
    public async Task NotAGetRequest_ReadsThePinsEachTime(string? method)
    {
        var contexts = new PinnedContexts("5");
        var dao = CreateDao(contexts, method);

        var first = await dao.GetPinnedAsync(_account, [Folder(5), Folder(6)]);
        var second = await dao.GetPinnedAsync(_account, [Folder(5), Folder(6)]);

        first.Should().BeEquivalentTo([5]);
        second.Should().BeEquivalentTo([5]);
        contexts.PinnedReads.Should().Be(2);
    }

    /// <summary>No folders are asked about: nothing is read, in a GET request too.</summary>
    [Fact]
    public async Task NoFolders_ReadsNothing()
    {
        var contexts = new PinnedContexts("5");

        var pinned = await CreateDao(contexts, HttpMethods.Get).GetPinnedAsync(_account, []);

        pinned.Should().BeEmpty();
        contexts.PinnedReads.Should().Be(0);
    }

    private static TagDao CreateDao(PinnedContexts contexts, string? method, TenantManager? tenantManager = null)
    {
        tenantManager ??= new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(1, "portal"));

        var accessor = new HttpContextAccessor();

        if (method != null)
        {
            accessor.HttpContext = new DefaultHttpContext();
            accessor.HttpContext.Request.Method = method;
        }

        var daoFactory = StubProxy<IDaoFactory>.Create(new() { [nameof(IDaoFactory.GetMapping)] = _ => new OwnIds() });

        return new TagDao(daoFactory, null!, contexts, tenantManager, null!, null!, null!, null!, null!, null!, null!, null!, null!, new NewTagOwnerMemo(null!), new GetRequestReads(accessor));
    }

    private static Folder<int> Folder(int id)
    {
        return new Folder<int>(null!) { Id = id, FolderType = FolderType.CustomRoom };
    }

    /// <summary>The stored id of an entry of the portal's own storage: its number as text.</summary>
    private sealed class OwnIds : IMappingId<int>
    {
        public ValueTask<(string, int)> MappingIdAsync(int id, bool saveIfNotExist = false)
        {
            return ValueTask.FromResult((id.ToString(CultureInfo.InvariantCulture), 0));
        }
    }

    /// <summary>Contexts that answer the statement of the pins with the given stored ids and count how often it is sent. No database is asked.</summary>
    private sealed class PinnedContexts(params string[] storedIds) : DbCommandInterceptor, IDbContextFactory<FilesDbContext>
    {
        public int PinnedReads { get; private set; }

        public FilesDbContext CreateDbContext()
        {
            return new FilesDbContext(RecordedFilesCommand.ClosedOptions().AddInterceptors(this).Options);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            var table = new DataTable { Locale = CultureInfo.InvariantCulture };
            table.Columns.Add("entry_id", typeof(string));

            if (command.CommandText.StartsWith("SELECT `f0`.`entry_id`", StringComparison.Ordinal))
            {
                PinnedReads++;

                foreach (var id in storedIds)
                {
                    table.Rows.Add(id);
                }
            }

            return new ValueTask<InterceptionResult<DbDataReader>>(InterceptionResult<DbDataReader>.SuppressWithResult(table.CreateDataReader()));
        }
    }
}
