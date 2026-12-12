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

namespace ASC.Web.Api.Tests.Tests._02_Settings.Webplugins;

/// <summary>
/// The pages of an administrator's list of the members' personal web plugins
/// (<c>GET api/2.0/settings/personalwebplugins/plugins</c>): the order, <c>startIndex</c>, <c>count</c> and
/// <c>total</c>, and a list read before a member's upload or delete that follows the change.
/// </summary>
[Trait("Category", "Settings")]
public class MembersWebPluginsPageTests(
    AspireAppFixture fixture)
    : WebPluginTestBase(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetMembersWebPlugins_StartIndexAndCount_GivesThatPageByNameThenMemberIdWithTheTotal()
    {
        // Arrange
        var first = await InviteMember(EmployeeType.User);
        var second = await InviteMember(EmployeeType.User);
        await UploadPersonalAsync(first, "page-c");
        await UploadPersonalAsync(second, "page-a");
        await UploadPersonalAsync(second, "page-b");
        await UploadPersonalAsync(first, "page-b");

        // Act
        await _webApiClient.Authenticate(Owner);
        var (page, total) = await ReadPageWithMembersAsync("?startIndex=1&count=2");

        // Assert
        page.Should().Equal(new[] { first.Id, second.Id }.Order().Select(id => ("page-b", id)));
        total.Should().Be(4);
    }

    [Fact]
    public async Task GetMembersWebPlugins_MemberUploadsThenDeletesAfterARead_ListFollowsEachChange()
    {
        // Arrange
        const string pluginName = "page-followed";
        var member = await InviteMember(EmployeeType.User);
        await _webApiClient.Authenticate(Owner);
        var (before, beforeTotal) = await ReadPageAsync();

        // Act
        await UploadPersonalAsync(member, pluginName);
        await _webApiClient.Authenticate(Owner);
        var (afterUpload, uploadTotal) = await ReadPageAsync();
        await _webApiClient.Authenticate(member);
        using var delete = await _webApiClient.DeleteAsync($"api/2.0/settings/webplugins/{pluginName}?personal=true", Ct);
        await _webApiClient.Authenticate(Owner);
        var (afterDelete, deleteTotal) = await ReadPageAsync();

        // Assert
        before.Should().BeEmpty();
        beforeTotal.Should().Be(0);
        afterUpload.Should().Equal(pluginName);
        uploadTotal.Should().Be(1);
        delete.StatusCode.Should().Be(HttpStatusCode.OK);
        afterDelete.Should().BeEmpty();
        deleteTotal.Should().Be(0);
    }

    [Theory]
    [InlineData(0, HttpStatusCode.BadRequest)]
    [InlineData(1, HttpStatusCode.OK)]
    [InlineData(100, HttpStatusCode.OK)]
    [InlineData(101, HttpStatusCode.BadRequest)]
    public async Task GetMembersWebPlugins_Count_AcceptsOneToHundred(int count, HttpStatusCode expected)
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        using var response = await _webApiClient.GetAsync($"api/2.0/settings/personalwebplugins/plugins?count={count}", Ct);

        // Assert
        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task GetMembersWebPlugins_NegativeStartIndex_BadRequest()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        using var response = await _webApiClient.GetAsync("api/2.0/settings/personalwebplugins/plugins?startIndex=-1", Ct);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<(List<string> Names, long Total)> ReadPageAsync(string query = "")
    {
        var (page, total) = await ReadPageWithMembersAsync(query);

        return (page.Select(x => x.Name).ToList(), total);
    }

    private async Task<(List<(string Name, Guid Member)> Page, long Total)> ReadPageWithMembersAsync(string query)
    {
        using var response = await _webApiClient.GetAsync($"api/2.0/settings/personalwebplugins/plugins{query}", Ct);
        var (status, body) = await WebPluginsTestData.ReadAsync(response, Ct);
        status.Should().Be(200, body);

        var root = JsonDocument.Parse(body).RootElement;

        return (
            root.GetProperty("response").EnumerateArray()
                .Select(x => (x.GetProperty("name").GetString()!, x.GetProperty("createBy").GetProperty("id").GetGuid()))
                .ToList(),
            root.GetProperty("total").GetInt64());
    }
}
