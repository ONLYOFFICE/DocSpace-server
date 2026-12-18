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
/// Who hears about personal web plugins. A change of one plugin goes as <c>s:change-personal-web-plugin</c> with
/// <c>{webPluginName, enabled}</c> to the private room of its member, and as <c>s:change-members-web-plugin</c> with
/// <c>{userId, webPluginName, enabled}</c> to the room <c>members-webplugins</c> of the owner and DocSpace admins.
/// The calls are raw HTTP: the pinned SDK package has none of the <c>personalwebplugins</c> operations and no
/// <c>personal</c> parameter on the plugin operations.
/// </summary>
[Trait("Category", "Settings")]
[Trait("Category", "Socket")]
public class PersonalWebPluginSocketTests(
    AspireAppFixture fixture)
    : WebPluginTestBase(fixture)
{
    private const string PluginEvent = "s:change-personal-web-plugin";

    private const string MembersEvent = "s:change-members-web-plugin";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UploadPersonalWebPlugin_OwnerAndAnotherMember_OnlyTheOwnerIsTold()
    {
        // Arrange
        const string pluginName = "personal-socket";
        var pluginOwner = await InviteMember(EmployeeType.User);
        var otherUser = await InviteMember(EmployeeType.User);
        await Fixture.WaitForSocketHubAsync().WaitAsync(Ct);
        await using var ownerSocket = await Clients.ConnectSocketAsync(pluginOwner, Ct);
        await using var otherSocket = await Clients.ConnectSocketAsync(otherUser, Ct);
        await otherSocket.SubscribeAsync(false, Ct, "quota");

        // Act
        await UploadPersonalAsync(pluginOwner, pluginName);
        var told = await ownerSocket.WaitForAsync(PluginEvent, payload => IsFor(payload, pluginName), cancellationToken: Ct);
        await UploadAsOwnerAsync("personal-socket-control");
        await otherSocket.WaitForAsync("s:change-web-plugin", payload => IsFor(payload, "personal-socket-control"), cancellationToken: Ct);
        var otherTold = await otherSocket.ArrivesWithinAsync(PluginEvent, payload => IsFor(payload, pluginName), TimeSpan.Zero, Ct);
        var otherToldAsPortal = await otherSocket.ArrivesWithinAsync("s:change-web-plugin", payload => IsFor(payload, pluginName), TimeSpan.Zero, Ct);

        // Assert
        told.Payload.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo("webPluginName", "enabled");
        told.Payload.GetProperty("enabled").GetBoolean().Should().BeTrue();
        otherTold.Should().BeFalse();
        otherToldAsPortal.Should().BeFalse();
    }

    [Fact]
    public async Task UploadPersonalWebPlugin_AdminInMembersRoom_IsToldWithTheMember()
    {
        // Arrange
        const string pluginName = "personal-socket-members";
        var pluginOwner = await InviteMember(EmployeeType.User);
        var otherUser = await InviteMember(EmployeeType.User);
        await Fixture.WaitForSocketHubAsync().WaitAsync(Ct);
        await using var adminSocket = await Clients.ConnectSocketAsync(Owner, Ct);
        await using var otherSocket = await Clients.ConnectSocketAsync(otherUser, Ct);
        await adminSocket.SubscribeAsync(false, Ct, "members-webplugins", "quota");
        await otherSocket.SubscribeAsync(false, Ct, "members-webplugins", "quota");
        await otherSocket.SubscribeInSpacesAsync(Ct, $"{Clients.TenantId}-members-webplugins");

        // Act
        await UploadPersonalAsync(pluginOwner, pluginName);
        var told = await adminSocket.WaitForAsync(MembersEvent, payload => IsFor(payload, pluginName), cancellationToken: Ct);
        await UploadAsOwnerAsync("personal-socket-members-control");
        await otherSocket.WaitForAsync("s:change-web-plugin", payload => IsFor(payload, "personal-socket-members-control"), cancellationToken: Ct);
        var otherTold = await otherSocket.ArrivesWithinAsync(MembersEvent, payload => IsFor(payload, pluginName), TimeSpan.Zero, Ct);

        // Assert
        told.Payload.GetProperty("userId").GetGuid().Should().Be(pluginOwner.Id);
        told.Payload.GetProperty("enabled").GetBoolean().Should().BeTrue();
        otherTold.Should().BeFalse();
    }

    [Fact]
    public async Task UploadPersonalWebPlugin_AdminDemotedWithAnOpenSocket_IsNoLongerTold()
    {
        // Arrange
        const string pluginName = "personal-socket-demoted";
        var pluginOwner = await InviteMember(EmployeeType.User);
        var demoted = await InviteMember(EmployeeType.DocSpaceAdmin);
        await Fixture.WaitForSocketHubAsync().WaitAsync(Ct);
        await using var oldSocket = await Clients.ConnectSocketAsync(demoted, Ct);
        await oldSocket.SubscribeAsync(false, Ct, "members-webplugins");
        await _peopleClient.Authenticate(Owner);
        await _userTypeApi.UpdateUserTypeAsync(EmployeeType.RoomAdmin, new UpdateMembersRequestDto([demoted.Id], resendAll: false), Ct);
        await oldSocket.WaitForAsync("s:change-my-type", payload => payload.GetProperty("id").GetGuid() == demoted.Id, cancellationToken: Ct);
        await using var newSocket = await Clients.ConnectSocketAsync(demoted, Ct);
        await newSocket.SubscribeAsync(false, Ct, "members-webplugins", "quota");

        // Act
        await UploadPersonalAsync(pluginOwner, pluginName);
        await UploadAsOwnerAsync("personal-socket-demoted-control");
        await newSocket.WaitForAsync("s:change-web-plugin", payload => IsFor(payload, "personal-socket-demoted-control"), cancellationToken: Ct);
        var oldTold = await oldSocket.ArrivesWithinAsync(MembersEvent, payload => IsFor(payload, pluginName), TimeSpan.Zero, Ct);
        var newTold = await newSocket.ArrivesWithinAsync(MembersEvent, payload => IsFor(payload, pluginName), TimeSpan.Zero, Ct);

        // Assert
        oldTold.Should().BeFalse();
        newTold.Should().BeFalse();
    }

    [Fact]
    public async Task UploadPersonalWebPlugin_UserJoiningAdminRoomsWithNestedParts_IsNotTold()
    {
        // Arrange
        const string pluginName = "personal-socket-nested";
        var pluginOwner = await InviteMember(EmployeeType.User);
        var otherUser = await InviteMember(EmployeeType.User);
        await Fixture.WaitForSocketHubAsync().WaitAsync(Ct);
        await using var otherSocket = await Clients.ConnectSocketAsync(otherUser, Ct);
        await otherSocket.SubscribeAsync(false, Ct, "quota");
        await otherSocket.SubscribeWithNestedPartsAsync(Ct, "members-webplugins", "backup");

        // Act
        await UploadPersonalAsync(pluginOwner, pluginName);
        await UploadAsOwnerAsync("personal-socket-nested-control");
        await otherSocket.WaitForAsync("s:change-web-plugin", payload => IsFor(payload, "personal-socket-nested-control"), cancellationToken: Ct);
        var told = await otherSocket.ArrivesWithinAsync(MembersEvent, payload => IsFor(payload, pluginName), TimeSpan.Zero, Ct);

        // Assert
        told.Should().BeFalse();
    }

    [Fact]
    public async Task SetMemberWebPlugin_SameStateTwice_TellsTheAdminsOnce()
    {
        // Arrange
        const string pluginName = "personal-socket-same-state";
        const string markerName = "personal-socket-same-state-marker";
        var pluginOwner = await InviteMember(EmployeeType.User);
        await UploadPersonalAsync(pluginOwner, pluginName);
        await UploadPersonalAsync(pluginOwner, markerName);
        await Fixture.WaitForSocketHubAsync().WaitAsync(Ct);
        await using var adminSocket = await Clients.ConnectSocketAsync(Owner, Ct);
        await adminSocket.SubscribeAsync(false, Ct, "members-webplugins");
        await _webApiClient.Authenticate(Owner);

        // Act
        foreach (var (name, enabled) in new[] { (pluginName, false), (pluginName, false), (pluginName, true), (markerName, false) })
        {
            using var response = await _webApiClient.PutAsJsonAsync(
                $"api/2.0/settings/personalwebplugins/plugins/{pluginOwner.Id}/{name}", new { enabled }, Ct);
            response.EnsureSuccessStatusCode();
        }

        await adminSocket.WaitForAsync(MembersEvent, payload => IsFor(payload, pluginName) && payload.GetProperty("enabled").GetBoolean(), cancellationToken: Ct);
        await adminSocket.WaitForAsync(MembersEvent, payload => IsFor(payload, markerName) && !payload.GetProperty("enabled").GetBoolean(), cancellationToken: Ct);

        // Assert
        adminSocket.CountOf(MembersEvent, payload => IsFor(payload, pluginName) && !payload.GetProperty("enabled").GetBoolean()).Should().Be(1);
    }

    private static bool IsFor(JsonElement payload, string pluginName)
    {
        return payload.TryGetProperty("webPluginName", out var name) && name.GetString() == pluginName;
    }
}
