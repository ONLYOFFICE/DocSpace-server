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
/// Shared by the suites that need a webhook really delivered: subscriptions pointed at a
/// <see cref="WebhookReceiver"/>, events that publish to them, and polling of the delivery records.
/// </summary>
public abstract class WebhookDeliveryTestBase(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private readonly AspireAppFixture _fixture = fixture;

    // Web.Studio sends the deliveries, and Files publishes the file events
    protected override bool NeedsLazyResources => true;

    /// <summary>
    /// The automatic retries the integration-test profile configures: <see cref="ProfileRetryCount"/> of them,
    /// <see cref="ProfileRetryInterval"/> apart, instead of the production schedule of minutes to hours. The values are
    /// the ones the AppHost passes to the services (<c>webhooks:retryIntervals</c>), read from the same constants.
    /// </summary>
    protected const int ProfileRetryCount = ASC.AppHost.Configuration.Constants.WebhookTestRetryCount;

    /// <inheritdoc cref="ProfileRetryCount"/>
    protected static TimeSpan ProfileRetryInterval => ASC.AppHost.Configuration.Constants.WebhookTestRetryInterval;

    /// <summary>
    /// How long one attempt waits for the target in the integration-test profile (<c>webhooks:requestTimeout</c>, the
    /// constant the AppHost passes to the services), instead of the production 30 seconds.
    /// </summary>
    protected static TimeSpan ProfileRequestTimeout => ASC.AppHost.Configuration.Constants.WebhookTestRequestTimeout;

    /// <summary>
    /// How long the sender in Web.Studio sleeps between two polls when nothing is due: a due retry can wait that long
    /// before it is claimed. A copy of <c>WorkerService._waitingPeriod</c> (web/ASC.Web.Studio/WebHooks/Services), a
    /// private field of a service the test project does not reference and not a setting of the profile, so it cannot
    /// be shared; keep the two in step.
    /// </summary>
    protected static TimeSpan SenderPollPeriod { get; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A <c>next_attempt_on</c> that is already due: the sender claims such a record at its next poll, at most
    /// <see cref="SenderPollPeriod"/> later.
    /// </summary>
    protected static DateTime DueNow => DateTime.UtcNow.AddSeconds(-1);

    /// <summary>
    /// A receiver endpoint of this test's own that answers every delivery with <paramref name="status"/> and
    /// <paramref name="body"/> (<c>ok</c> by default).
    /// </summary>
    protected static WebhookReceiver CreateReceiver(int status = 200, int delayMilliseconds = 0, string? body = null)
    {
        return WebhookReceiver.Create(status, delayMilliseconds, body);
    }

    /// <summary>
    /// Creates an enabled subscription to <paramref name="receiver"/> as <paramref name="creator"/> (the
    /// owner by default), for <paramref name="triggers"/> or every event. Leaves the Web.Api client
    /// signed in as the creator.
    /// </summary>
    protected async Task<WebhookSubscription> CreateSubscriptionAsync(
        WebhookReceiver receiver, WebhookTrigger? triggers = null, User? creator = null)
    {
        await _webApiClient.Authenticate(creator ?? Owner);

        var dto = WebhooksTestData.CreateWebhookDto(enabled: true, triggers: triggers);
        dto.Uri = receiver.TargetUri;

        var config = await _webhooksApi.CreateWebhookAsync(dto, TestContext.Current.CancellationToken);

        return new WebhookSubscription(config.Response.Id, dto.Name, dto.Uri, dto.SecretKey);
    }

    /// <summary>
    /// Creates an enabled catch-all subscription as the owner, to a receiver that answers 200, and
    /// returns its id.
    /// </summary>
    protected async Task<int> CreateSubscriptionAsync()
    {
        var receiver = CreateReceiver();

        return (await CreateSubscriptionAsync(receiver)).Id;
    }

    /// <summary>
    /// Adds a member, which publishes <c>user.created</c> to every subscription of the portal.
    /// </summary>
    protected async Task FireEventAsync()
    {
        await InviteContact(EmployeeType.User);
    }

    /// <summary>
    /// The delivery log of one subscription as the generated SDK reads it, as the owner, newest first, retry fields
    /// (<c>attempts</c>, <c>nextAttemptOn</c>, <c>eventId</c>, <c>retriedBy</c>) included.
    /// </summary>
    protected async Task<List<WebhooksLogDto>> GetLogAsync(int configId)
    {
        await _webApiClient.Authenticate(Owner);

        return (await _webhooksApi.GetWebhooksLogsAsync(
            configId: configId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    /// <summary>
    /// Polls the delivery log of one subscription until it holds <paramref name="count"/> records that have
    /// each been attempted (a non-zero status), and returns the last observed records either way.
    /// </summary>
    protected async Task<List<WebhooksLogDto>> WaitForAttemptedDeliveriesAsync(int configId, int count = 1)
    {
        var deadline = DateTime.UtcNow.AddSeconds(90);

        while (true)
        {
            var logs = await GetLogAsync(configId);

            if (logs.Count(l => l.Status != 0) >= count || DateTime.UtcNow >= deadline)
            {
                return logs;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Polls one delivery record as the owner until it has been attempted (a non-zero status), and returns the last
    /// observed state either way; fails when the record is not in the log at all. The <c>eventId</c> filter given the
    /// id of the event's first record returns it with every manual retry of it, so the record is picked out of them
    /// by its own id.
    /// </summary>
    protected async Task<WebhooksLogDto> WaitForAttemptAsync(int eventId, int deliveryId)
    {
        await _webApiClient.Authenticate(Owner);

        var deadline = DateTime.UtcNow.AddSeconds(90);

        while (true)
        {
            var record = (await _webhooksApi.GetWebhooksLogsAsync(
                eventId: eventId, cancellationToken: TestContext.Current.CancellationToken)).Response.FirstOrDefault(r => r.Id == deliveryId);

            if (record is { Status: not 0 } || DateTime.UtcNow >= deadline)
            {
                record.Should().NotBeNull("delivery record {0} should be in the log", deliveryId);

                return record!;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// One attempted delivery of a fresh subscription, read as the owner.
    /// </summary>
    protected async Task<WebhooksLogDto> CreateAttemptedDeliveryAsync()
    {
        var configId = await CreateSubscriptionAsync();
        await FireEventAsync();

        var attempted = (await WaitForAttemptedDeliveriesAsync(configId)).Where(l => l.Status != 0).ToList();

        attempted.Should().ContainSingle("the sender should have attempted the delivery by now");

        return attempted[0];
    }

    /// <summary>
    /// Polls the delivery records of one subscription until there is exactly one and it satisfies
    /// <paramref name="until"/>, and returns that record, or the only record there is at the deadline whether it
    /// satisfies <paramref name="until"/> or not, so the caller asserts what it waited for. Fails with the records it
    /// saw when the subscription has none or more than one by the deadline.
    /// </summary>
    protected async Task<WebhooksLogDto> WaitForRecordAsync(int configId, Func<WebhooksLogDto, bool> until, int timeoutSeconds = 90)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);

        while (true)
        {
            var records = await GetLogAsync(configId);

            if (records is [var record] && until(record))
            {
                return record;
            }

            if (DateTime.UtcNow >= deadline)
            {
                return records.Should().ContainSingle("subscription {0} should have exactly one delivery record", configId).Subject;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Polls the delivery log of one subscription until one record carries a payload that satisfies
    /// <paramref name="match"/>, and returns that payload, or null when none did by the deadline. The record
    /// holds the body as published until it is sent and as sent afterwards; the payload is the same in both.
    /// </summary>
    protected Task<DeliveredPayload<T>?> WaitForPayloadAsync<T>(int configId, Func<T, bool> match, int timeoutSeconds = 30)
        where T : class
    {
        return WaitForDeliveredPayloadAsync(configId, null, match, timeoutSeconds);
    }

    /// <summary>
    /// Polls the delivery log of one subscription until one record was published for <paramref name="trigger"/>, named
    /// as it appears in <c>event.trigger</c>, with a payload that satisfies <paramref name="match"/>, and returns that
    /// payload, or null when none did by the deadline. Matching the name rather than the subscription's trigger
    /// bits lets a catch-all subscription stand in for the triggers the pinned SDK enum does not list yet (agent.*).
    /// </summary>
    protected Task<DeliveredPayload<T>?> WaitForEventPayloadAsync<T>(int configId, string trigger, Func<T, bool> match, int timeoutSeconds = 30)
        where T : class
    {
        return WaitForDeliveredPayloadAsync(configId, trigger, match, timeoutSeconds);
    }

    private async Task<DeliveredPayload<T>?> WaitForDeliveredPayloadAsync<T>(int configId, string? trigger, Func<T, bool> match, int timeoutSeconds)
        where T : class
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);

        while (true)
        {
            foreach (var record in await GetLogAsync(configId))
            {
                var webhook = WebhookParser.Parse(record.RequestPayload);

                if ((trigger is null || webhook.Trigger == trigger) && PayloadOf<T>(webhook) is { } payload && match(payload))
                {
                    return new DeliveredPayload<T>(payload, PayloadOf(record.RequestPayload));
                }
            }

            if (DateTime.UtcNow >= deadline)
            {
                return null;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// The payload of a delivery as <typeparamref name="T"/>. The pinned webhook SDK leaves the payload of a trigger
    /// added after it was built untyped (skillSet.*, knowledgeBase.*), so such a payload is read from its JSON into
    /// the model of its family.
    /// </summary>
    protected static T? PayloadOf<T>(DocSpaceWebhook webhook)
        where T : class
    {
        return webhook.PayloadAs<T>() ?? (webhook.IsKnownTrigger ? null : Newtonsoft.Json.JsonConvert.DeserializeObject<T>(webhook.RawPayloadJson));
    }

    /// <summary>
    /// Asserts that <paramref name="url"/> is an absolute http(s) URL: a receiver has no portal address to resolve a
    /// relative one against.
    /// </summary>
    protected static void ShouldBeAbsoluteUrl(string? url, string because)
    {
        Uri.TryCreate(url, UriKind.Absolute, out var uri).Should().BeTrue(because);
        uri!.Scheme.Should().BeOneOf([Uri.UriSchemeHttp, Uri.UriSchemeHttps], because);
    }

    /// <summary>The subscription as the owner reads it, or null once it is gone.</summary>
    protected async Task<WebhooksConfigDto?> GetSubscriptionAsync(int configId)
    {
        await _webApiClient.Authenticate(Owner);

        var list = await _webhooksApi.GetTenantWebhooksAsync(TestContext.Current.CancellationToken);

        return list.Response.SingleOrDefault(w => w.Configs.Id == configId)?.Configs;
    }

    /// <summary>
    /// The number of the attempt a delivery body belongs to, from 0: <c>webhook.retryCount</c>, which is left out of
    /// the first attempt.
    /// </summary>
    protected static int RetryCountOf(string body)
    {
        return WebhookParser.Parse(body).Webhook!.RetryCount ?? 0;
    }

    /// <summary>The <c>payload</c> of a delivery body as it went out.</summary>
    private static JsonElement PayloadOf(string body)
    {
        using var document = JsonDocument.Parse(body);

        return document.RootElement.GetProperty("payload").Clone();
    }

    /// <summary>
    /// Changes a delivery record in the stack's database directly, for the states no API call can produce on demand: a
    /// record taken over by another sender, or one put back to unsent. <paramref name="where"/> narrows the record
    /// further (a state it must still be in). Returns the number of records changed.
    /// </summary>
    protected async Task<int> UpdateDeliveryRecordAsync(
        int recordId,
        Action<UpdateSettersBuilder<DbWebhooksLog>> setters,
        System.Linq.Expressions.Expression<Func<DbWebhooksLog, bool>>? where = null)
    {
        await using var db = await _fixture.CreateDbContextAsync<WebhooksDbContext>(TestContext.Current.CancellationToken);

        var records = db.WebhooksLogs.Where(record => record.Id == recordId);

        if (where is not null)
        {
            records = records.Where(where);
        }

        return await records.ExecuteUpdateAsync(setters, TestContext.Current.CancellationToken);
    }

    /// <summary>Changes every delivery record of a subscription, as <see cref="UpdateDeliveryRecordAsync"/> changes one.</summary>
    protected async Task<int> UpdateDeliveryRecordsOfAsync(int configId, Action<UpdateSettersBuilder<DbWebhooksLog>> setters)
    {
        await using var db = await _fixture.CreateDbContextAsync<WebhooksDbContext>(TestContext.Current.CancellationToken);

        return await db.WebhooksLogs.Where(record => record.ConfigId == configId).ExecuteUpdateAsync(setters, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Changes a subscription in the stack's database directly, for the states no API call can produce on demand: a
    /// subscription that has been failing for days, or one whose stored address or trigger the API would refuse.
    /// Returns the number of subscriptions changed.
    /// </summary>
    protected async Task<int> UpdateSubscriptionAsync(int configId, Action<UpdateSettersBuilder<DbWebhooksConfig>> setters)
    {
        await using var db = await _fixture.CreateDbContextAsync<WebhooksDbContext>(TestContext.Current.CancellationToken);

        return await db.WebhooksConfigs.Where(config => config.Id == configId).ExecuteUpdateAsync(setters, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The delivery records of a subscription in the stack's database, for what no API call reports: the records left
    /// of a removed subscription.
    /// </summary>
    protected async Task<long> CountDeliveryRecordsAsync(int configId)
    {
        await using var db = await _fixture.CreateDbContextAsync<WebhooksDbContext>(TestContext.Current.CancellationToken);

        return await db.WebhooksLogs.LongCountAsync(record => record.ConfigId == configId, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Polls a subscription as the owner reads it until <paramref name="until"/> holds, and returns the last observed
    /// state either way; null once the subscription is gone.
    /// </summary>
    protected async Task<WebhooksConfigDto?> WaitForSubscriptionAsync(int configId, Func<WebhooksConfigDto?, bool> until, int timeoutSeconds = 60)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);

        while (true)
        {
            var config = await GetSubscriptionAsync(configId);

            if (until(config) || DateTime.UtcNow >= deadline)
            {
                return config;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Asserts that a subscription keeps satisfying <paramref name="stays"/> for a while, on every read. The sender
    /// writes the delivery record first and only then the subscription's bookkeeping (its last failure, and the switch
    /// that disables it), so a state that must NOT change — "stays enabled" above all — cannot be read once right after
    /// the record shows up: a wrong switch would land after that read and the test would still pass. It is watched for
    /// <see cref="SenderPollPeriod"/> plus a margin, longer than those steps of the attempt can take.
    /// </summary>
    protected async Task AssertSubscriptionStaysAsync(int configId, Func<WebhooksConfigDto, bool> stays, string because)
    {
        var deadline = DateTime.UtcNow + SenderPollPeriod + TimeSpan.FromSeconds(3);

        while (true)
        {
            var config = await GetSubscriptionAsync(configId);

            config.Should().NotBeNull("the subscription must still exist");
            stays(config!).Should().BeTrue(because);

            if (DateTime.UtcNow >= deadline)
            {
                return;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Makes a settled delivery record look like one a sender is sending right now: leased, with the lease running
    /// for a day. No sender holds it, so nothing ever finishes it; the record stays "in flight" for the test.
    /// </summary>
    protected Task PlantInFlightAsync(int recordId)
    {
        Guid? leaseId = Guid.NewGuid();
        DateTime? nextAttemptOn = DateTime.UtcNow.AddDays(1);

        return UpdateDeliveryRecordAsync(recordId, setters => setters
            .SetProperty(record => record.LeaseId, leaseId)
            .SetProperty(record => record.NextAttemptOn, nextAttemptOn));
    }

    /// <summary>
    /// Puts a settled delivery record back to the state of an event just published and never attempted, due at the
    /// next poll of the sender (<paramref name="due"/>), or a day ahead so that the test decides when it becomes due
    /// (<see cref="MakeDueAsync"/>). The receiver and the subscription stay as they are.
    /// </summary>
    protected Task RequeueAsUnsentAsync(int recordId, bool due = true)
    {
        DateTime? nextAttemptOn = due ? DueNow : DateTime.UtcNow.AddDays(1);

        return UpdateDeliveryRecordAsync(recordId, setters => setters
            .SetProperty(record => record.Status, 0)
            .SetProperty(record => record.Delivery, (DateTime?)null)
            .SetProperty(record => record.Attempts, 0)
            .SetProperty(record => record.LeaseId, (Guid?)null)
            .SetProperty(record => record.ResponsePayload, (string?)null)
            .SetProperty(record => record.NextAttemptOn, nextAttemptOn));
    }

    /// <summary>Makes a delivery record due at the next poll of the sender, keeping its other columns.</summary>
    protected Task MakeDueAsync(int recordId)
    {
        DateTime? nextAttemptOn = DueNow;

        return UpdateDeliveryRecordAsync(recordId, setters => setters.SetProperty(record => record.NextAttemptOn, nextAttemptOn));
    }

    /// <summary>
    /// Changes the type of <paramref name="member"/> as the owner and waits until the change is done: a demotion
    /// from <c>RoomAdmin</c> runs as a background task (<c>startUserTypeUpdate</c>), reported through its progress.
    /// </summary>
    protected async Task ChangeTypeAsync(User member, EmployeeType type)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await _peopleClient.Authenticate(Owner);
        await _userTypeApi.StartUserTypeUpdateAsync(new StartUpdateUserTypeDto(type, member.Id), cancellationToken);

        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            var progress = (await _userTypeApi.GetUserTypeUpdateProgressAsync(member.Id, cancellationToken)).Response;

            if (progress.IsCompleted || DateTime.UtcNow >= deadline)
            {
                progress.IsCompleted.Should().BeTrue("the type change of the member must have finished");
                progress.Error.Should().BeNullOrEmpty();

                return;
            }

            await Task.Delay(500, cancellationToken);
        }
    }

    /// <summary>Disables (terminates) <paramref name="member"/> as the owner.</summary>
    protected async Task TerminateAsync(User member)
    {
        await _peopleClient.Authenticate(Owner);
        await _userStatusApi.UpdateUserStatusAsync(
            EmployeeStatus.Terminated, new UpdateMembersRequestDto([member.Id], false), TestContext.Current.CancellationToken);
    }

    /// <summary>Plants an AI model profile of this test's portal, <see cref="AspireHostFixture{TClients}.PlantAiProfileAsync"/>.</summary>
    protected Task<Guid> PlantAiProfileAsync()
    {
        return _fixture.PlantAiProfileAsync(TenantId, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// A room created by the owner, shared for reading with <paramref name="readers"/> and with nobody else.
    /// </summary>
    protected async Task<int> CreateRoomAsync(params User[] readers)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await _filesClient.Authenticate(Owner);

        var room = (await _roomsApi.CreateRoomAsync(
            new CreateRoomRequestDto(title: $"room-{Guid.NewGuid():N}", roomType: RoomType.CustomRoom), cancellationToken)).Response;

        if (readers.Length > 0)
        {
            await _roomsApi.SetRoomSecurityAsync(
                room.Id,
                new RoomInvitationRequest(
                    invitations: readers.Select(r => new RoomInvitation(r.Id, DocSpace.API.SDK.Model.FileShare.Read)).ToList(),
                    notify: false),
                cancellationToken);
        }

        return room.Id;
    }

    /// <summary>
    /// Creates an empty document with a fresh title in <paramref name="folderId"/> as the owner, which publishes
    /// <c>file.created</c>, and returns its id and title.
    /// </summary>
    protected async Task<(int Id, string Title)> CreateFileAsync(int folderId)
    {
        var title = $"file-{Guid.NewGuid():N}.docx";

        await _filesClient.Authenticate(Owner);

        var file = await _filesApi.CreateFileAsync(folderId, new CreateFileRequest(title), TestContext.Current.CancellationToken);

        return (file.Response.Id, title);
    }

    /// <summary>
    /// <paramref name="subject"/> renames themselves, which publishes <c>user.updated</c>, and returns the new first
    /// name. Only the user themselves can change the name: the same call made by the owner leaves it as it is and
    /// publishes nothing.
    /// </summary>
    protected async Task<string> RenameAsync(User subject)
    {
        var firstName = $"Renamed{Initializer.Faker.Random.String2(8, "abcdefghijklmnopqrstuvwxyz")}";

        await _peopleClient.Authenticate(subject);
        await _profilesApi.UpdateMemberAsync(
            subject.Id.ToString(), new UpdateMemberRequestDto { FirstName = firstName }, TestContext.Current.CancellationToken);

        return firstName;
    }

}

public sealed record WebhookSubscription(int Id, string Name, string Uri, string SecretKey);

/// <summary>
/// A payload read from a delivery record through the webhook SDK. <paramref name="Json"/> is the same payload as it
/// went out, for what a model cannot say: that a field no model declares is not there, and how a value looks on the
/// wire.
/// </summary>
public sealed record DeliveredPayload<T>(T Model, JsonElement Json);
