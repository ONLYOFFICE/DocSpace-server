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


namespace ASC.AI.Tests.Tests.SettingsTests;

/// <summary>
/// <c>GET /api/2.0/ai/plugin-agent</c>: whether the chat offers the caller its plugin tools. The AppHost gives the chat
/// service a plugin agent, and the installation switches plugins, their upload and personal plugins on: the owner and
/// a DocSpace admin get it, any other member but a Guest gets it while the portal does not limit the developer tools to
/// admins, and a Guest is refused. The route is not in the SDK, so it is read over raw HTTP.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "AI/Settings")]
public class SettingsPluginAgentTests(AspireAppFixture fixture) : SettingsTestBase(fixture)
{
    private const string PluginAgentRoute = "/api/2.0/ai/plugin-agent";

    private const string Premise =
        "the AppHost configures a plugin agent for the tests, and the chat service reads the plugin skill from its agent-skills submodule";

    [Theory]
    [InlineData(null)]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.User)]
    public async Task GetPluginAgent_AnyMemberButAGuest_IsAvailable(EmployeeType? type)
    {
        // Arrange
        if (type is not null)
        {
            await ActAsMemberAsync(type.Value);
        }

        // Act
        var (status, body) = await ReadPluginAgentAsync();

        // Assert
        status.Should().Be(HttpStatusCode.OK, body);
        AvailableOf(body).Should().BeTrue(Premise);
    }

    [Theory]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.User)]
    public async Task GetPluginAgent_MemberWhileDevToolsLimited_IsNotAvailable(EmployeeType type)
    {
        // Arrange
        await ActAsMemberAsync(type);
        await SetDevToolsLimitedAsync(true);

        // Act
        var (status, body) = await ReadPluginAgentAsync();

        // Assert
        status.Should().Be(HttpStatusCode.OK, body);
        AvailableOf(body).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(EmployeeType.DocSpaceAdmin)]
    public async Task GetPluginAgent_AdminWhileDevToolsLimited_IsAvailable(EmployeeType? type)
    {
        // Arrange
        if (type is not null)
        {
            await ActAsMemberAsync(type.Value);
        }

        await SetDevToolsLimitedAsync(true);

        // Act
        var (status, body) = await ReadPluginAgentAsync();

        // Assert
        status.Should().Be(HttpStatusCode.OK, body);
        AvailableOf(body).Should().BeTrue(Premise);
    }

    [Fact]
    public async Task GetPluginAgent_Guest_Returns403()
    {
        // Arrange
        await ActAsMemberAsync(EmployeeType.Guest);

        // Act
        var (status, body) = await ReadPluginAgentAsync();

        // Assert
        status.Should().Be(HttpStatusCode.Forbidden, body);
        body.Should().NotContain("available");
    }

    private async Task<(HttpStatusCode Status, string Body)> ReadPluginAgentAsync()
    {
        using var response = await _aiChatClient.GetAsync(PluginAgentRoute, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static bool AvailableOf(string body)
    {
        using var document = JsonDocument.Parse(body);

        return document.RootElement.GetProperty("available").GetBoolean();
    }

    private async Task SetDevToolsLimitedAsync(bool limited)
    {
        await WebApiHttpClient.Authenticate(Owner);
        await AccessToDevToolsApi.SetTenantDevToolsAccessSettingsAsync(
            new TenantDevToolsAccessSettingsRequestDto(limited),
            TestContext.Current.CancellationToken);
    }
}
