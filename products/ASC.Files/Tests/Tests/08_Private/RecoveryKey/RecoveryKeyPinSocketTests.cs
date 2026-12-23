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


namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// <c>PUT privacyroom/recoveryKey/pin</c> tells all of the caller's connections that the record changed with
/// <c>s:change-recovery-key-pin</c>, in the private room only the socket service puts a user's connections into. The
/// event carries no value: the client re-reads <c>GET privacyroom/recoveryKey/pin</c>. A refused call sends nothing.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyPinSocketTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string Event = "s:change-recovery-key-pin";
    private static readonly TimeSpan _noDeliveryWindow = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task AStoredPin_ReachesTheUsersConnections_WithoutTheValue()
    {
        var user = await InviteContact(EmployeeType.User);
        await using var socket = await ConnectSocket(user);

        await _filesClient.Authenticate(user);
        (await StorePinValue("AQID")).Status.Should().Be(200);

        var received = await socket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        received.Payload.ValueKind.Should().Be(JsonValueKind.Undefined, "the client re-reads the stored record instead");
    }

    [Fact]
    public async Task AStoredPin_DoesNotReachAnotherUser()
    {
        var user = await InviteContact(EmployeeType.User);
        var stranger = await InviteContact(EmployeeType.User);
        await using var userSocket = await ConnectSocket(user);
        await using var strangerSocket = await ConnectSocket(stranger);

        await _filesClient.Authenticate(user);
        (await StorePinValue("AQID")).Status.Should().Be(200);

        // the user's own connection proves the event was sent before the stranger's silence is read
        await userSocket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);
        (await strangerSocket.ArrivesWithinAsync(Event, _ => true, _noDeliveryWindow, TestContext.Current.CancellationToken))
            .Should().BeFalse("the record is the user's own");
    }

    [Fact]
    public async Task ARefusedPin_SendsNoEvent()
    {
        var user = await InviteContact(EmployeeType.User);
        await using var socket = await ConnectSocket(user);

        await _filesClient.Authenticate(user);
        (await StorePinValue("not base64")).Status.Should().Be(400);

        // The stored record is the marker: once its event is in, an event of the refused call would be too.
        (await StorePinValue("AQID")).Status.Should().Be(200);
        await socket.WaitForAsync(Event, _ => true, cancellationToken: TestContext.Current.CancellationToken);

        var second = () => socket.WaitForCountAsync(Event, _ => true, 2, _noDeliveryWindow, TestContext.Current.CancellationToken);
        await second.Should().ThrowAsync<TimeoutException>("the refused call sends none");
    }
}
