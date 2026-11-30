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
/// A delivery is not decided once, when the subscription is saved: before every attempt the portal asks again
/// whether the subscription's author may still receive the event. A deactivated author stops being delivered to and
/// a promoted one is delivered more, with nothing in the subscription changing to say so.
/// </summary>
[Trait("Category", "Settings")]
public class WebhookAuthorStateTests(
    AspireAppFixture fixture)
    : WebhookDeliveryTestBase(fixture)
{
    [Fact]
    public async Task UserUpdated_AuthorTerminated_IsNoLongerDeliveredToAndTheSubscriptionStaysEnabled()
    {
        // Arrange: two subscriptions to the same event; the owner's is the control, so silence cannot mean nothing was published
        var author = await InviteContact(EmployeeType.RoomAdmin);
        var subject = await InviteContact(EmployeeType.User);
        var authorsSubscription = await CreateSubscriptionAsync(CreateReceiver(), WebhookTrigger.UserUpdated, author);
        var control = await CreateSubscriptionAsync(CreateReceiver(), WebhookTrigger.UserUpdated);

        var before = await RenameAsync(subject);
        (await WaitForPayloadAsync<UserPayload>(authorsSubscription.Id, p => p.Id == subject.Id && p.FirstName == before))
            .Should().NotBeNull("while the author is active the delivery reaches them");

        // Act
        await TerminateAsync(author);
        var after = await RenameAsync(subject);

        // Assert
        (await WaitForPayloadAsync<UserPayload>(control.Id, p => p.Id == subject.Id && p.FirstName == after))
            .Should().NotBeNull("the control saw the event, so it was published");

        (await GetLogAsync(authorsSubscription.Id)).Select(r => WebhookParser.Parse(r.RequestPayload).PayloadAs<UserPayload>())
            .Should().Contain(p => p != null && p.FirstName == before, "the delivery from before the deactivation is not removed")
            .And.NotContain(p => p != null && p.FirstName == after, "it is no longer written to");

        await _webApiClient.Authenticate(Owner);
        var listed = (await _webhooksApi.GetTenantWebhooksAsync(TestContext.Current.CancellationToken)).Response
            .Should().ContainSingle(w => w.Configs.Id == authorsSubscription.Id, "the subscription is still listed").Subject;
        listed.Configs.Enabled.Should().BeTrue("nothing in the subscription tells it apart from the control");
    }

    /// <summary>
    /// The other direction, lowering a role until it loses a trigger, has no path through the API from RoomAdmin to
    /// User; the mechanism is the same either way.
    /// </summary>
    [Fact]
    public async Task UserCreated_AuthorPromotedToRoomAdmin_CatchAllSubscriptionWidens()
    {
        // Arrange: a room the author edits, whose file events are the part of the stream a plain member is entitled to
        var author = await InviteContact(EmployeeType.User);
        var roomId = await CreateRoomAsync();
        await _filesClient.Authenticate(Owner);
        await _roomsApi.SetRoomSecurityAsync(
            roomId,
            new RoomInvitationRequest(invitations: [new RoomInvitation(author.Id, DocSpace.API.SDK.Model.FileShare.Editing)], notify: false),
            TestContext.Current.CancellationToken);
        var subscription = await CreateSubscriptionAsync(CreateReceiver(), WebhookTrigger.All, author);

        // Act: raised first, so that the file event arriving proves the member event had its chance and was left out
        var addedWhileUser = await InviteContact(EmployeeType.User);
        var (_, title) = await CreateFileAsync(roomId);

        // Assert
        (await WaitForEventPayloadAsync<FilePayload>(subscription.Id, "file.created", p => p.Title == title))
            .Should().NotBeNull("a plain member receives the file event");
        (await WaitForPayloadAsync<UserPayload>(subscription.Id, p => p.Id == addedWhileUser.Id, timeoutSeconds: 2))
            .Should().BeNull("a plain member is not told about a new member");

        // A promotion is immediate (updateUserType); only a demotion from RoomAdmin runs as a background task.
        await _peopleClient.Authenticate(Owner);
        await _userTypeApi.UpdateUserTypeAsync(EmployeeType.RoomAdmin, new UpdateMembersRequestDto([author.Id]), TestContext.Current.CancellationToken);
        var addedAfterPromotion = await InviteContact(EmployeeType.User);

        (await WaitForEventPayloadAsync<UserPayload>(subscription.Id, "user.created", p => p.Id == addedAfterPromotion.Id))
            .Should().NotBeNull("the same subscription receives the member event once the role may have it");
    }
}
