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
/// MySQL puts NULL first in an ascending order and last in a descending one, PostgreSQL the other way round, so a query
/// ordered by a value that can be missing says itself where the missing ones go. Only the SQL text is checked.
/// </summary>
public class PostgreSqlNullOrderingTests
{
    [Fact]
    public async Task WebhookStatus_WithoutADelivery_IsOfTheNewestRequest_AFailedOneIncluded()
    {
        var sql = await CapturedSql.OfAsync(async capture =>
        {
            await using var context = ServiceDbContexts.Create<ASC.Webhooks.Core.EF.Context.WebhooksDbContext>(ServiceDbContexts.PostgreSql, null, capture);
            await context.WebhooksConfigWithStatusAsync(1, null).ToListAsync(TestContext.Current.CancellationToken);
        });

        Regex.Replace(sql, @"\s+", " ").Should()
            .MatchRegex(@"ORDER BY \(?\w+\.delivery IS NOT NULL\)? DESC, \w+\.delivery DESC, \w+\.id DESC").And.NotMatchRegex("AND .*delivery IS NOT NULL.* ORDER BY");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GroupsByManager_WithoutAManager_AreWhereMySqlPutsThem(bool ascending)
    {
        var sql = await CapturedSql.OfAsync(async capture =>
            await UserService(capture).GetGroupsAsync(1, null, Guid.Empty, false, ASC.Core.Common.Core.GroupSortType.Manager, ascending).ToListAsync(TestContext.Current.CancellationToken));

        AssertMissingNameIsAnEmptyOne(sql, "firstname", ascending);
    }

    [Theory]
    [InlineData("en", "firstname", true)]
    [InlineData("en", "firstname", false)]
    [InlineData("ru", "lastname", true)]
    [InlineData("ru", "lastname", false)]
    public async Task UsersByCreator_WithoutACreator_AreWhereMySqlPutsThem(string culture, string name, bool ascending)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        var filter = new ASC.Core.Common.Users.UserQueryFilter { TenantId = 1, SortType = ASC.Core.Common.Core.UserSortType.CreatedBy, SortOrderAsc = ascending, IncludeStrangers = true, IncludeGroups = [], ExcludeGroups = [], CombinedGroups = [], Limit = 10 };

        var sql = await CapturedSql.OfAsync(async capture =>
            await UserService(capture).GetUsers(filter).ToListAsync(TestContext.Current.CancellationToken));

        AssertMissingNameIsAnEmptyOne(sql, name, ascending);
    }

    // an empty string is the first one on both databases, and the subquery of the name is run once
    private static void AssertMissingNameIsAnEmptyOne(string sql, string name, bool ascending)
    {
        Regex.Replace(sql, @"\s+", " ").Should()
            .MatchRegex($@"ORDER BY COALESCE\(.*{name}.*, ''\){(ascending ? "(?! DESC)" : " DESC")}")
            .And.NotContain("IS NOT NULL");
    }

    private static EFUserService UserService(CapturedSql capture)
    {
        return new EFUserService(
            new SingleContextFactory<ASC.Core.Common.EF.UserDbContext>(() => ServiceDbContexts.Create<ASC.Core.Common.EF.UserDbContext>(ServiceDbContexts.PostgreSql, null, capture)),
            null!,
            new AuthContext(new HttpContextAccessor()));
    }
}
