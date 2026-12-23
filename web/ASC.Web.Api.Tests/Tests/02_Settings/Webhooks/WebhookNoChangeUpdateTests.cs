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

namespace ASC.Web.Api.Tests.Tests._02_Settings.Webhooks;

/// <summary>
/// An update that repeats the current values changes nothing. group.updated is sent only for a real change
/// (<see cref="WebhookGroupPayloadTests.GroupUpdated_ByAnUpdateThatChangesNothing_IsNotPublished"/>); room.updated and
/// user.updated are still sent for such a call (bug 86408).
/// </summary>
[Trait("Category", "Settings")]
public class WebhookNoChangeUpdateTests(
    AspireAppFixture fixture)
    : WebhookDeliveryTestBase(fixture)
{
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86408")]
    public async Task RoomUpdated_ByAnUpdateThatChangesNothing_IsNotPublished()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var title = $"room-{Guid.NewGuid():N}";

        await _filesClient.Authenticate(Owner);
        var room = (await _roomsApi.CreateRoomAsync(
            new CreateRoomRequestDto(title: title, roomType: RoomType.CustomRoom), cancellationToken)).Response;

        var subscription = await CreateSubscriptionAsync(CreateReceiver(), WebhookTrigger.RoomUpdated);

        // Act: the current title, then a rename as the control the first call is measured against
        await _filesClient.Authenticate(Owner);
        await _roomsApi.UpdateRoomAsync(room.Id, new UpdateRoomRequest(title: title), cancellationToken);

        var newTitle = $"renamed-{Guid.NewGuid():N}";
        await _roomsApi.UpdateRoomAsync(room.Id, new UpdateRoomRequest(title: newTitle), cancellationToken);

        // Assert: the rename is published; the call that repeated the title is not
        (await WaitForEventPayloadAsync<RoomPayload>(subscription.Id, "room.updated", p => p.Title == newTitle))
            .Should().NotBeNull("the rename is a change");

        var unchanged = (await GetLogAsync(subscription.Id))
            .Select(r => WebhookParser.Parse(r.RequestPayload).PayloadAs<RoomPayload>())
            .Count(p => p?.Title == title);

        unchanged.Should().Be(0, "the update that repeated the current title changed nothing");
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86408")]
    public async Task UserUpdated_ByAnUpdateThatChangesNothing_IsNotPublished()
    {
        // Arrange: a member who has just renamed themselves
        var subject = await InviteContact(EmployeeType.User);
        var firstName = await RenameAsync(subject);
        var subscription = await CreateSubscriptionAsync(CreateReceiver(), WebhookTrigger.UserUpdated);

        // Act: the same name again, then a new name as the control the first call is measured against
        await _peopleClient.Authenticate(subject);
        await _profilesApi.UpdateMemberAsync(
            subject.Id.ToString(), new UpdateMemberRequestDto { FirstName = firstName }, TestContext.Current.CancellationToken);

        var newFirstName = await RenameAsync(subject);

        // Assert: the rename is published; the call that repeated the name is not
        (await WaitForEventPayloadAsync<UserPayload>(
            subscription.Id, "user.updated", p => p.Id == subject.Id && p.FirstName == newFirstName))
            .Should().NotBeNull("the rename is a change");

        var unchanged = (await GetLogAsync(subscription.Id))
            .Select(r => WebhookParser.Parse(r.RequestPayload).PayloadAs<UserPayload>())
            .Count(p => p?.Id == subject.Id && p.FirstName == firstName);

        unchanged.Should().Be(0, "the update that repeated the current name changed nothing");
    }
}
