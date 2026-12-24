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

namespace ASC.Files.Tests.Tests._03_Rooms;

/// <summary>
/// A custom tag of another portal linked to the entry id of a room of this one. The API does not produce such a link, so
/// it is written to the database; disposing deletes the tag and the link.
/// </summary>
internal sealed class ForeignTagLink : IAsyncDisposable
{
    private readonly AspireAppFixture _fixture;

    private ForeignTagLink(AspireAppFixture fixture)
    {
        _fixture = fixture;
    }

    public string Name { get; } = $"Foreign{Guid.NewGuid():N}";

    /// <summary>Links a tag to an internal room.</summary>
    public static Task<ForeignTagLink> CreateAsync(AspireAppFixture fixture, int tenantId, int roomId)
    {
        return CreateAsync(fixture, tenantId, roomId.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Links a tag to a third-party room, which has to be tagged or shared before: a link names its hashed id.</summary>
    public static async Task<ForeignTagLink> CreateForThirdPartyAsync(AspireAppFixture fixture, int tenantId, string roomId)
    {
        await using var db = await fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken);

        var hash = await db.ThirdpartyIdMapping
            .Where(r => r.Id == roomId)
            .Select(r => r.HashId)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken);
        hash.Should().NotBeNullOrEmpty();

        return await CreateAsync(fixture, tenantId, hash!);
    }

    public async ValueTask DisposeAsync()
    {
        await using var db = await _fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken);

        var links = await db.TagLink
            .Where(l => db.Tag.Any(t => t.Id == l.TagId && t.Name == Name))
            .ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        var tags = await db.Tag
            .Where(t => t.Name == Name)
            .ExecuteDeleteAsync(TestContext.Current.CancellationToken);

        (links + tags).Should().Be(2);
    }

    private static async Task<ForeignTagLink> CreateAsync(AspireAppFixture fixture, int tenantId, string entryId)
    {
        var link = new ForeignTagLink(fixture);
        var owner = Guid.NewGuid();

        await using var tenants = await fixture.CreateDbContextAsync<ASC.Core.Common.EF.Context.TenantDbContext>(TestContext.Current.CancellationToken);
        var foreignTenantId = await tenants.Tenants
            .Where(t => t.Id > 0 && t.Id != tenantId)
            .MinAsync(t => t.Id, TestContext.Current.CancellationToken);

        await using var db = await fixture.CreateDbContextAsync<FilesDbContext>(TestContext.Current.CancellationToken);

        var tag = new DbFilesTag { TenantId = foreignTenantId, Name = link.Name, Owner = owner, Type = TagType.Custom };
        db.Tag.Add(tag);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        db.TagLink.Add(new DbFilesTagLink
        {
            TenantId = foreignTenantId,
            TagId = tag.Id,
            EntryType = CoreFileEntryType.Folder,
            EntryId = entryId,
            CreateBy = owner,
            CreateOn = DateTime.UtcNow
        });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        return link;
    }
}
