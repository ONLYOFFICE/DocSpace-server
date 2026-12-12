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
/// GET /api/2.0/settings/webhooks/log - what the record of one delivery keeps: where the event went,
/// the body and the headers that left the portal, and the answer that came back.
/// </summary>
[Trait("Category", "Settings")]
public class WebhookLogRecordTests(
    AspireAppFixture fixture)
    : WebhookDeliveryTestBase(fixture)
{
    [Fact]
    public async Task GetWebhooksLogs_RecordOfAnEvent_CarriesWhatWasSentAndTheAnswerThatCameBack()
    {
        // Arrange: a target that refuses the body, so the record is not mistaken for a delivered one
        var receiver = CreateReceiver(405);
        var subscription = await CreateSubscriptionAsync(receiver, WebhookTrigger.RoomCreated);

        // Act
        var roomId = await CreateRoomAsync();

        // Assert: only the event the subscription asked for was recorded, and it says where it went
        var record = await WaitForRecordAsync(subscription.Id, r => r.Status != 0);

        record.Trigger.Should().Be(WebhookTrigger.RoomCreated);
        record.ConfigName.Should().Be(subscription.Name);
        record.Method.Should().Be("POST");
        record.Route.Should().Be(subscription.Uri);

        // what left the portal: the room as itself, its author as a summary
        using var sent = JsonDocument.Parse(record.RequestPayload);
        var payload = sent.RootElement.GetProperty("payload");
        payload.GetProperty("id").GetInt32().Should().Be(roomId);
        payload.GetProperty("roomType").GetInt32().Should().Be((int)RoomType.CustomRoom);
        var createdBy = payload.GetProperty("createdBy");
        createdBy.GetProperty("id").GetString().Should().NotBeNullOrEmpty();
        createdBy.GetProperty("displayName").GetString().Should().NotBeNullOrEmpty();

        // a delivery has no reader, so nothing that depends on one is in the body
        foreach (var field in new[] { "security", "access", "canShare", "shared", "mute", "pinned", "new", "inRoom" })
        {
            payload.TryGetProperty(field, out _).Should().BeFalse($"'{field}' describes the caller, and a delivery has none");
        }

        // the headers a receiver checks: the signature of the exact body the log keeps, and the event it can route on
        using var headers = JsonDocument.Parse(record.RequestHeaders);
        headers.RootElement.GetProperty("x-docspace-signature-256").EnumerateArray().Select(v => v.GetString())
            .Should().Equal(WebhookSignature.Compute(record.RequestPayload, subscription.SecretKey));
        headers.RootElement.GetProperty("x-docspace-event-id").EnumerateArray().Select(v => v.GetString())
            .Should().Equal(record.EventId.ToString(CultureInfo.InvariantCulture));

        // a refused delivery is never recorded as delivered, and the record keeps the sender's own reason
        record.Status.Should().Be(405);
        record.Delivery.Should().BeNull();
        record.ResponsePayload.Should().Contain("405");
    }
}
