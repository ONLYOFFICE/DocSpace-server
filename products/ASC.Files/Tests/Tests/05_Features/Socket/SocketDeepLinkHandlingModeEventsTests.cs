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

namespace ASC.Files.Tests.Tests._05_Features.Socket;

/// <summary>
/// PUT /files/deepLinkHandlingMode tells all of the caller's connections that the mode changed with
/// <c>s:change-deep-link-handling-mode</c>, in the private room only the socket service puts a user's connections into.
/// The event carries no mode: the client re-reads GET /files/settings.
/// </summary>
/// <remarks>Raw HTTP: the generated SDK (4.1.0) predates the endpoint. Move the call to the SDK once it is regenerated
/// and republished.</remarks>
[Trait("Category", "Socket")]
public class SocketDeepLinkHandlingModeEventsTests(AspireAppFixture fixture) : SocketTestBase(fixture)
{
    private const string ChangeDeepLinkHandlingMode = "s:change-deep-link-handling-mode";

    [Fact]
    public async Task SetMode_ReachesTheUsersOtherConnectionsWithoutTheMode()
    {
        var user = await InviteContact(EmployeeType.User);
        await using var socket = await ConnectSocket(user);

        await _filesClient.Authenticate(user);
        await PutModeAsync(DeepLinkHandlingMode.App);

        var received = await socket.WaitForAsync(ChangeDeepLinkHandlingMode, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        received.Payload.ValueKind.Should().Be(JsonValueKind.Undefined, "the client re-reads the stored mode instead");
    }

    [Fact]
    public async Task SetMode_DoesNotReachAnotherUser()
    {
        var user = await InviteContact(EmployeeType.User);
        var stranger = await InviteContact(EmployeeType.User);
        await using var userSocket = await ConnectSocket(user);
        await using var strangerSocket = await ConnectSocket(stranger);

        await _filesClient.Authenticate(user);
        await PutModeAsync(DeepLinkHandlingMode.Web);

        // the user's own connection proves the event was sent before the stranger's silence is read
        await userSocket.WaitForAsync(ChangeDeepLinkHandlingMode, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        (await strangerSocket.ArrivesWithinAsync(ChangeDeepLinkHandlingMode, _ => true, _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the mode is the user's own setting");
    }

    [Fact]
    public async Task SetMode_SameModeAgain_SendsNothing()
    {
        var user = await InviteContact(EmployeeType.User);
        await using var socket = await ConnectSocket(user);

        await _filesClient.Authenticate(user);
        await PutModeAsync(DeepLinkHandlingMode.App);

        // the event of the first change has arrived, so none of it is still in flight when the second call is read
        await socket.WaitForAsync(ChangeDeepLinkHandlingMode, _ => true, cancellationToken: TestContext.Current.CancellationToken);

        // Act - nothing changes, so nothing is announced
        await PutModeAsync(DeepLinkHandlingMode.App);

        var second = () => socket.WaitForCountAsync(ChangeDeepLinkHandlingMode, _ => true, 2, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await second.Should().ThrowAsync<TimeoutException>("the stored mode did not change");
    }

    private async Task PutModeAsync(DeepLinkHandlingMode mode)
    {
        using var response = await new RawApiClient(_filesClient).PutAsync(
            "api/2.0/files/deepLinkHandlingMode", new { handlingMode = (int)mode }, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
    }
}
