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
/// <see cref="ASC.Files.Core.Core.AI.KnowledgeWebsiteManager.AddAsync"/> when the room cannot be read after the website
/// was stored: the website is released, so the address can be added again, and the caller gets the failure of the read.
/// The integration suite cannot make that read fail. The mark is written by the real DAO; only the insert, which needs a
/// database, is replaced.
/// </summary>
public class KnowledgeWebsiteAddReleaseTests
{
    private const int RoomId = 5;
    private const int WebsiteId = 7;

    private readonly StoredKnowledgeWebsites _websites = new();
    private readonly RecordingLogger<ASC.Files.Core.Core.AI.KnowledgeWebsiteManager> _logger = new();
    private readonly InvalidOperationException _readFailure = new("the room was not read");

    [Fact]
    public async Task Add_TheRoomIsNotRead_ReleasesTheWebsiteAndThrowsTheFailure()
    {
        var add = () => Manager(() => Task.FromException<Folder<int>>(_readFailure)).AddAsync(Room(), "https://example.com/");

        (await add.Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(_readFailure);
        _websites.Writes.Should().ContainSingle().Which.Should().Contain("`deleted_on` = ");
        _logger.Warnings.Should().BeEmpty("nothing was recorded, sent or queued for a website that was released");
    }

    [Fact]
    public async Task Add_TheRoomIsNotReadAndTheReleaseFails_ThrowsTheFailureOfTheRead()
    {
        _websites.BeforeWrite = () => throw new TimeoutException("the website was not released");

        var add = () => Manager(() => Task.FromException<Folder<int>>(_readFailure)).AddAsync(Room(), "https://example.com/");

        (await add.Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(_readFailure);
        _logger.Warnings.Should().ContainSingle();
    }

    [Fact]
    public async Task Add_TheRoomIsGone_ReleasesTheWebsiteAndFindsNoRoom()
    {
        var add = () => Manager(() => Task.FromResult<Folder<int>>(null!)).AddAsync(Room(), "https://example.com/");

        await add.Should().ThrowAsync<ItemNotFoundException>();
        _websites.Writes.Should().ContainSingle().Which.Should().Contain("`deleted_on` = ");
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Add_TheRoomIsGoneAndTheReleaseFails_StillFindsNoRoom()
    {
        _websites.BeforeWrite = () => throw new TimeoutException("the website was not released");

        var add = () => Manager(() => Task.FromResult<Folder<int>>(null!)).AddAsync(Room(), "https://example.com/");

        await add.Should().ThrowAsync<ItemNotFoundException>();
        _logger.Warnings.Should().ContainSingle();
    }

    private static Folder<int> Room()
    {
        return new Folder<int>(null) { Id = RoomId, FolderType = FolderType.KnowledgeRoom, RootFolderType = FolderType.AiHub };
    }

    private ASC.Files.Core.Core.AI.KnowledgeWebsiteManager Manager(Func<Task<Folder<int>>> readRoom)
    {
        var folderDao = StubProxy<IFolderDao<int>>.Create(new() { [nameof(IFolderDao<>.GetFolderAsync)] = _ => readRoom() });
        var daoFactory = StubProxy<IDaoFactory>.Create(new() { [nameof(IDaoFactory.GetFolderDao)] = _ => folderDao });

        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        tenantManager.SetCurrentTenant(new Tenant(StoredKnowledgeWebsites.TenantId, "portal"));

        return new ASC.Files.Core.Core.AI.KnowledgeWebsiteManager(daoFactory, new StoringDao(_websites), null!, TestAccount.SignIn(Guid.NewGuid()), tenantManager, null!, null!, null!, null!, _logger);
    }

    private sealed class StoringDao(StoredKnowledgeWebsites websites) : AiProjectRoomDao(websites, null!)
    {
        public override Task<KnowledgeWebsite> AddKnowledgeWebsiteAsync(int tenantId, int roomId, string url, Guid createBy)
        {
            websites.Rows.Add(new StoredKnowledgeWebsite { Id = WebsiteId, RoomId = roomId, Url = url, CreateBy = createBy });

            return Task.FromResult(new KnowledgeWebsite(WebsiteId, roomId, url, null, createBy, DateTime.UtcNow, VectorizationStatus.InProgress));
        }
    }
}
