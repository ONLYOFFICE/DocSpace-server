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
/// The events of a digest are read once for the recipients of a portal, and each recipient still gets the ones a read
/// of their own would give: the newest 100 that are not their own.
/// </summary>
public class WhatsNewPortalDataTests
{
    private static readonly Guid _author = Guid.NewGuid();
    private static readonly Guid _product = Guid.NewGuid();

    [Fact]
    public async Task GetEvents_ManyRecipients_AreReadOnce()
    {
        var portal = new Portal(Enumerable.Repeat(_author, 300));
        var data = new WhatsNewPortalData();

        for (var i = 0; i < 50; i++)
        {
            var recipient = Guid.NewGuid();
            (await data.GetEventsAsync(_product, recipient, "en-US", portal.ReadAsync)).Should().Equal(portal.Expected(recipient));
        }

        portal.Reads.Should().Be(1);
    }

    /// <summary>The recipient wrote the given number of the newest events, others the ones before them.</summary>
    [Theory]
    [InlineData(0, 300, 1)]
    [InlineData(100, 300, 1)]
    [InlineData(101, 300, 2)]
    [InlineData(300, 300, 2)]
    [InlineData(101, 98, 1)]
    [InlineData(101, 99, 2)]
    [InlineData(10, 5, 1)]
    [InlineData(5, 0, 1)]
    public async Task GetEvents_RecipientWithEventsOfTheirOwn_GetsTheNewestOnesOfOthers(int own, int ofOthers, int reads)
    {
        var recipient = Guid.NewGuid();
        var portal = new Portal(Enumerable.Repeat(recipient, own).Concat(Enumerable.Repeat(_author, ofOthers)));

        var events = await new WhatsNewPortalData().GetEventsAsync(_product, recipient, "en-US", portal.ReadAsync);

        events.Should().Equal(portal.Expected(recipient));
        portal.Reads.Should().Be(reads);
    }

    /// <summary>The title of a private room is written into the events in the language of the recipient.</summary>
    [Fact]
    public async Task GetEvents_AnotherLanguage_IsReadInThatLanguage()
    {
        var portal = new Portal([_author]);
        var data = new WhatsNewPortalData();

        await data.GetEventsAsync(_product, Guid.NewGuid(), "en-US", portal.ReadAsync);
        await data.GetEventsAsync(_product, Guid.NewGuid(), "de-DE", portal.ReadAsync);
        await data.GetEventsAsync(_product, Guid.NewGuid(), "en-US", portal.ReadAsync);

        portal.Reads.Should().Be(2);
    }

    /// <summary>Each product reads the events of its own actions, so one of them never gets the events of another.</summary>
    [Fact]
    public async Task GetEvents_AnotherProduct_GetsItsOwnEvents()
    {
        var recipient = Guid.NewGuid();
        var first = new Portal(Enumerable.Repeat(_author, 3));
        var second = new Portal(Enumerable.Repeat(_author, 5));
        var data = new WhatsNewPortalData();

        (await data.GetEventsAsync(_product, recipient, "en-US", first.ReadAsync)).Should().Equal(first.Expected(recipient));
        (await data.GetEventsAsync(Guid.NewGuid(), recipient, "en-US", second.ReadAsync)).Should().Equal(second.Expected(recipient));
    }

    [Theory]
    [InlineData(19)]
    [InlineData(null)]
    public async Task GetRoomType_OfOneRoom_IsReadOnce(int? type)
    {
        var data = new WhatsNewPortalData();
        var reads = 0;

        for (var i = 0; i < 3; i++)
        {
            (await data.GetRoomTypeAsync(7, _ => Task.FromResult(++reads == 1 ? type : -1))).Should().Be(type);
        }

        reads.Should().Be(1);
    }

    /// <summary>The events of a portal, the newest first, read as the audit trail reads them.</summary>
    private sealed class Portal(IEnumerable<Guid> authors)
    {
        private readonly List<AuditEvent> _events = authors.Select((author, i) => new AuditEvent { Id = i, UserId = author }).ToList();

        public int Reads { get; private set; }

        public List<AuditEvent> Expected(Guid recipient)
        {
            return _events.Where(e => e.UserId != recipient).Take(100).ToList();
        }

        public Task<IEnumerable<AuditEvent>> ReadAsync(Guid? withoutUserId, int limit)
        {
            Reads++;

            return Task.FromResult<IEnumerable<AuditEvent>>(_events.Where(e => e.UserId != withoutUserId).Take(limit).ToList());
        }
    }
}
