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

namespace ASC.Site.Core.Tests;

/// <summary>
/// The decision of <see cref="SubscriptionController.Status"/> without a database: a request it refuses gets 400 and
/// never reaches the store; one it accepts reaches the store, which here has no Workspace connection string.
/// </summary>
public class SubscriptionStatusActionTests
{
    private readonly SubscriptionController _controller = new(
        null!,
        new WorkspaceSubscriptionStore(new ServiceCollection().BuildServiceProvider()),
        NullLogger<SubscriptionController>.Instance);

    [Theory]
    [InlineData(null, SubscribeType.SkillUpdates)]
    [InlineData("", SubscribeType.SkillUpdates)]
    [InlineData("not an address", SubscribeType.SkillUpdates)]
    [InlineData("user@example.com", null)]
    [InlineData("user@example.com", (SubscribeType)99)]
    [InlineData(null, null)]
    public async Task RequestWithABadAddressOrList_Gets400(string? email, SubscribeType? type)
    {
        var result = await _controller.Status(new SubscriptionStatusRequestDto(email!, type));

        result.Result.Should().BeOfType<BadRequestResult>();
    }

    [Fact]
    public async Task RequestWithoutABody_Gets400()
    {
        var result = await _controller.Status(null!);

        result.Result.Should().BeOfType<BadRequestResult>();
    }

    [Fact]
    public async Task ValidRequest_ReachesTheStore_WhichNamesTheMissingConnectionString()
    {
        // The exception reaches CustomExceptionHandler, and the caller gets 500.
        var status = () => _controller.Status(new SubscriptionStatusRequestDto(" User@Example.com ", SubscribeType.SkillUpdates));

        (await status.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage($"*\"{WorkspaceDbContext.ConnectionStringName}\"*");
    }
}
