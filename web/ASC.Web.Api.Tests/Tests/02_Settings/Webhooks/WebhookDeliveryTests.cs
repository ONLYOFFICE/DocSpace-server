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
/// What the sender in Web.Studio does with a delivery, by the answer it gets: the request it sends, how a
/// failure is retried and given up on, and what a 410 or a disabled subscription stops. The integration-test
/// profile retries every half second, three times (<see cref="WebhookDeliveryTestBase.ProfileRetryCount"/>), so a
/// delivery gets four attempts in all; a retry that is due still waits for the next poll of the sender.
/// </summary>
[Trait("Category", "Settings")]
public class WebhookDeliveryTests(
    AspireAppFixture fixture)
    : WebhookDeliveryTestBase(fixture)
{
    private const int AttemptsInAll = ProfileRetryCount + 1;

    [Fact]
    public async Task Delivery_TargetAnswers200_IsRecordedAsDeliveredOnTheFirstAttempt()
    {
        // Arrange
        var receiver = CreateReceiver();
        var subscription = await CreateSubscriptionAsync(receiver);

        // Act
        await FireEventAsync();

        // Assert
        var record = await WaitForRecordAsync(subscription.Id, r => r.Status != 0);

        record.Status.Should().Be(200);
        record.Delivery.Should().NotBeNull();
        record.Attempts.Should().Be(1);
        record.NextAttemptOn.Should().BeNull();
    }

    [Fact]
    public async Task Delivery_TargetAnswers200_CarriesEventIdTimestampAndSignature()
    {
        // Arrange
        var receiver = CreateReceiver();
        var subscription = await CreateSubscriptionAsync(receiver);

        // Act
        await FireEventAsync();

        // Assert
        var delivery = (await receiver.WaitForDeliveriesAsync(1)).Should().ContainSingle().Subject;
        var record = await WaitForRecordAsync(subscription.Id, r => r.Status != 0);

        var eventInfo = WebhookParser.Parse(delivery.Body).Event!;

        eventInfo.Id.Should().Be(record.Id);
        delivery.Header("x-docspace-event-id").Should().Be(record.Id.ToString());

        DateTime.Parse(delivery.Header("x-docspace-event-timestamp")!).ToUniversalTime()
            .Should().Be(eventInfo.CreateOn!.Value.ToUniversalTime());

        delivery.IsSignedWith(subscription.SecretKey)
            .Should().BeTrue("the receiver checks the signature of the exact body it got");
    }

    [Fact]
    public async Task Delivery_TargetFailsTwiceThenAnswers200_IsRetriedUnderTheSameEventId()
    {
        // Arrange
        var receiver = WebhookReceiver.CreateSequence(500, 500, 200);
        var subscription = await CreateSubscriptionAsync(receiver);

        // Act
        await FireEventAsync();

        // Assert
        var record = await WaitForRecordAsync(subscription.Id, r => r.Delivery is not null);

        record.Status.Should().Be(200);
        record.Attempts.Should().Be(3);
        record.NextAttemptOn.Should().BeNull();

        var deliveries = receiver.GetDeliveries();

        deliveries.Should().HaveCount(3);
        deliveries.Should().AllSatisfy(d => d.Header("x-docspace-event-id").Should().Be(record.Id.ToString()));
        deliveries.Select(d => RetryCountOf(d.Body)).Should().Equal(0, 1, 2);
    }

    /// <summary>
    /// The first attempt carries no retry fields; a retry carries its number and what the previous attempt
    /// failed with. The schedule itself (a minute, then five) belongs to the production profile; this stack
    /// retries at <see cref="WebhookDeliveryTestBase.ProfileRetryInterval"/>, so only the content of the retry is checked.
    /// Read from the raw body: the webhook SDK model carries only <c>retryCount</c>.
    /// </summary>
    [Fact]
    public async Task Delivery_RetryAfterAFailure_CarriesTheAttemptNumberAndTheLastFailure()
    {
        // Arrange
        var receiver = WebhookReceiver.CreateSequence(405, 200);
        await CreateSubscriptionAsync(receiver);

        // Act
        await FireEventAsync();

        // Assert
        var deliveries = await receiver.WaitForDeliveriesAsync(2);
        deliveries.Should().HaveCount(2);

        using var first = JsonDocument.Parse(deliveries[0].Body);
        var firstHook = first.RootElement.GetProperty("webhook");
        firstHook.TryGetProperty("retryCount", out _).Should().BeFalse("the first attempt is not a retry");
        firstHook.TryGetProperty("lastFailureOn", out _).Should().BeFalse("nothing has failed before the first attempt");

        using var retry = JsonDocument.Parse(deliveries[1].Body);
        var retryHook = retry.RootElement.GetProperty("webhook");
        retryHook.GetProperty("retryCount").GetInt32().Should().Be(1);
        retryHook.GetProperty("lastFailureOn").GetString().Should().NotBeNullOrEmpty();
        retryHook.GetProperty("lastFailureContent").GetString().Should().Contain("405");
    }

    [Fact]
    public async Task Delivery_TargetAlwaysFails_IsGivenUpAfterTheLastRetry()
    {
        // Arrange
        var receiver = CreateReceiver(500);
        var subscription = await CreateSubscriptionAsync(receiver);

        // Act
        await FireEventAsync();

        // Assert
        var record = await WaitForRecordAsync(subscription.Id, r => r.Attempts >= AttemptsInAll && r.NextAttemptOn is null, timeoutSeconds: 120);

        record.Attempts.Should().Be(AttemptsInAll);
        record.NextAttemptOn.Should().BeNull("the retries have run out");
        record.Delivery.Should().BeNull();
        record.Status.Should().Be(500);

        receiver.GetDeliveries().Should().HaveCount(AttemptsInAll);

        await AssertSubscriptionStaysAsync(subscription.Id, c => c.Enabled, "a subscription is only disabled once it has gone days without a success");
    }

    [Fact]
    public async Task Delivery_TargetAnswers410_RemovesTheSubscription()
    {
        // Arrange
        var receiver = CreateReceiver(410);
        var subscription = await CreateSubscriptionAsync(receiver);

        // Act
        await FireEventAsync();

        // Assert
        await receiver.WaitForDeliveriesAsync(1);

        var deadline = DateTime.UtcNow.AddSeconds(30);
        WebhooksConfigDto? config;

        while ((config = await GetSubscriptionAsync(subscription.Id)) is not null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(500, TestContext.Current.CancellationToken);
        }

        config.Should().BeNull("410 Gone tells the portal the subscriber is gone for good");
        receiver.GetDeliveries().Should().ContainSingle("a removed subscription is not retried");
    }

    [Fact]
    public async Task Delivery_SubscriptionDisabledWhileRetrying_StopsTheRetries()
    {
        // Arrange: a delivery whose first attempt failed, with its retry held a day ahead. It is planted on a
        // delivered record: a real failure would be retried half a second later, before the test could step in
        var receiver = CreateReceiver();
        var subscription = await CreateSubscriptionAsync(receiver);
        await FireEventAsync();
        var failed = await WaitForRecordAsync(subscription.Id, r => r.Delivery is not null);
        DateTime? nextAttemptOn = DateTime.UtcNow.AddDays(1);
        await UpdateDeliveryRecordAsync(failed.Id, setters => setters
            .SetProperty(record => record.Status, 500)
            .SetProperty(record => record.Delivery, (DateTime?)null)
            .SetProperty(record => record.NextAttemptOn, nextAttemptOn));

        await _webApiClient.Authenticate(Owner);
        await _webhooksApi.EnableWebhookAsync(new UpdateWebhooksConfigRequestDto(subscription.Id)
        {
            Name = subscription.Name,
            Uri = subscription.Uri,
            SecretKey = subscription.SecretKey,
            Enabled = false
        }, TestContext.Current.CancellationToken);

        // Act: the retry comes due
        await MakeDueAsync(failed.Id);

        // Assert: the sender drops it instead of sending it
        var record = await WaitForRecordAsync(subscription.Id, r => r.NextAttemptOn is null);

        record.NextAttemptOn.Should().BeNull();
        record.Attempts.Should().Be(1, "the retry was cancelled, not attempted");
        // an attempt was made, so the record keeps the target's last answer rather than a note over it; the note goes
        // only into a record nothing was sent for
        record.ResponsePayload.Should().Be(failed.ResponsePayload, "the target's last answer is not overwritten by the reason the retry stopped");
        record.ResponsePayload.Should().NotBe(ASC.Webhooks.Core.DbWorker.SubscriptionDisabledNote);

        // The receiver records a request as it arrives, before the sender writes its outcome, and a record without a
        // next attempt is never claimed again: no pause is needed to know that nothing more will come
        receiver.GetDeliveries().Should().ContainSingle("only the attempt before the switch-off went out");
    }

    [Fact]
    public async Task Delivery_RetryAfterAnEarlierSuccess_CarriesLastSuccessOnInUtc()
    {
        // Arrange: the first event is delivered at once, which records the success on the subscription
        var receiver = WebhookReceiver.CreateSequence(200, 500, 200);
        var subscription = await CreateSubscriptionAsync(receiver);

        await FireEventAsync();
        (await WaitForRecordAsync(subscription.Id, r => r.Delivery is not null)).Delivery.Should().NotBeNull("the first event is delivered at once");

        // Act: the second event fails once and is retried
        await FireEventAsync();

        // Assert
        var deliveries = await receiver.WaitForDeliveriesAsync(3);

        deliveries.Should().HaveCount(3);

        RetryCountOf(deliveries[2].Body).Should().Be(1);

        // a date-time without an offset is rejected by the Java, Kotlin and Go SDKs, which drops the whole delivery; the
        // format on the wire is what counts here, and a parsed DateTime no longer shows it
        using var retry = JsonDocument.Parse(deliveries[2].Body);
        var lastSuccessOn = retry.RootElement.GetProperty("webhook").GetProperty("lastSuccessOn").GetString();
        lastSuccessOn.Should().MatchRegex(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$", "every timestamp goes out in UTC, in whole seconds");
        DateTimeOffset.Parse(lastSuccessOn!, CultureInfo.InvariantCulture).Should()
            .BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5), "it is the time of the first delivery, in UTC");
    }
}
