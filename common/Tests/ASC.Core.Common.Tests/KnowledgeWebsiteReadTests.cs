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

public class KnowledgeWebsiteReadTests
{
    private const int WebsiteId = 42;
    private const int RoomId = 7;
    private const string Url = "https://example.com/pricing";

    private static readonly Guid _createBy = new("5f0c3a52-7c1e-4a7b-9a53-0d6f1b8f2c11");
    private static readonly DateTime _createOn = new(2026, 11, 5, 10, 20, 30, DateTimeKind.Unspecified);

    [Theory]
    [InlineData("Pricing", "Pricing")]
    [InlineData(null, Url)]
    public async Task GetKnowledgeWebsite_StoredRow_ReturnsAllItsFields(string? storedTitle, string expectedTitle)
    {
        var websites = new StoredKnowledgeWebsites(new StoredKnowledgeWebsite
        {
            Id = WebsiteId,
            RoomId = RoomId,
            Url = Url,
            Title = storedTitle,
            CreateBy = _createBy,
            CreateOn = _createOn,
            Status = VectorizationStatus.Failed
        });

        var website = await new AiProjectRoomDao(websites, null!).GetKnowledgeWebsiteAsync(StoredKnowledgeWebsites.TenantId, RoomId, WebsiteId);

        website.Should().Be(new KnowledgeWebsite(WebsiteId, RoomId, Url, expectedTitle, _createBy, _createOn, VectorizationStatus.Failed));
        website.CreateOn.Kind.Should().Be(DateTimeKind.Utc);
    }
}
