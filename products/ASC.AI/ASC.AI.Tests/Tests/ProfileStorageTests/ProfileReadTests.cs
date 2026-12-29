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

namespace ASC.AI.Tests.Tests.ProfileStorageTests;

[Trait("Category", "CRUD")]
[Trait("Feature", "AI/Profiles")]
public class ProfileReadTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    /// <summary>
    /// Open (bug 86383): the create answer carries a <c>createdAt</c> no later read reproduces. The ASC.AI storage
    /// returns the in-memory timestamp (milliseconds) from the insert but stores it without them, so the same profile
    /// reads back with <c>createdAt</c> truncated to the second.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86383")]
    public async Task ReadById_Existing_ReturnsProfile()
    {
        var created = await CreateProfileAsync();

        var profile = await _aiProfiles.AiProfilesGetByIdAsync(created.Id, TestContext.Current.CancellationToken);

        // The public single read carries no key and no headers (Bug 82821): its model has no such fields.
        profile.Id.Should().Be(created.Id);
        profile.Name.Should().Be(created.Name);
        profile.ProviderType.GetString().Should().Be(created.ProviderType.GetString());
        profile.BaseUrl.Should().Be(created.BaseUrl);
        profile.ModelId.Should().Be(created.ModelId);
        profile.CreatedAt.Should().Be(created.CreatedAt);
    }

    [Fact]
    public async Task ReadById_NonExisting_Returns404()
    {
        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _aiProfiles.AiProfilesGetByIdAsync(Guid.NewGuid().ToString(), TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(404);
    }

    [Fact]
    public async Task ReadAll_Owner_ReturnsAllCreated()
    {
        var first = await CreateProfileAsync("a");
        var second = await CreateProfileAsync("b");

        var all = await _aiProfiles.AiProfilesListAsync(TestContext.Current.CancellationToken);

        all.Should().HaveCount(2);
        all.Select(p => p.Id).Should().BeEquivalentTo([first.Id, second.Id]);
        all.Should().OnlyContain(p => p.Key == StubModelProvider.Key, "the owner is an administrator, whose list carries the keys");
    }

    [Fact]
    public async Task ReadAll_Empty_ReturnsEmpty()
    {
        var all = await _aiProfiles.AiProfilesListAsync(TestContext.Current.CancellationToken);

        all.Should().BeEmpty();
    }
}
