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

namespace ASC.Files.Tests.Tests._03_Rooms.KnowledgeBaseFromRoom;

/// <summary>
/// The audit records and the webhooks of a job: those of a created Knowledge room and of a file copy. Both journals
/// are read from the database, by the numbers of the actions and triggers: the pinned SDK predates the Knowledge room
/// ones.
/// </summary>
[Trait("Category", "Rooms")]
[Trait("Feature", "KnowledgeBaseFromRoom")]
public class KnowledgeBaseSideEffectsTests(AspireAppFixture fixture) : KnowledgeBaseFromRoomTestBase(fixture)
{
    private const int KnowledgeBaseCreatedAction = 5170;
    private const int FileCopiedAction = 5013;
    private const long KnowledgeBaseCreatedTrigger = 1L << 39;
    private const long FileCopiedTrigger = 8192;
    [Fact]
    public async Task Job_WritesTheAuditRecordsOfACreatedKnowledgeRoomAndOfEachFileCopy()
    {
        await SetUpVectorizationAsync();
        var room = await CreateCustomRoom("Autotest KB audit");
        await CreateFile("one.docx", room.Id);
        await CreateFile("two.docx", room.Id);

        var status = await RunJobAsync(room.Id, "Autotest KB audit base");

        status.Should().BeEquivalentTo(new { Error = (string?)null, CopiedCount = 2 });
        // a copy between two sections is recorded twice, for the source and for the target, as any file copy is
        var records = await PollCountsAsync(AuditCountsAsync, KnowledgeBaseCreatedAction, FileCopiedAction, 4);
        records.Should().BeEquivalentTo(new Dictionary<long, long> { [KnowledgeBaseCreatedAction] = 1, [FileCopiedAction] = 4 });
    }

    [Fact]
    public async Task Job_RaisesTheWebhooksOfACreatedKnowledgeRoomAndOfEachFileCopy()
    {
        await SetUpVectorizationAsync();
        var configId = await SubscribeToAllAsync();
        var room = await CreateCustomRoom("Autotest KB webhooks");
        await CreateFile("one.docx", room.Id);
        await CreateFile("two.docx", room.Id);

        var status = await RunJobAsync(room.Id, "Autotest KB webhooks base");

        status.Should().BeEquivalentTo(new { Error = (string?)null, CopiedCount = 2 });
        var deliveries = await PollCountsAsync(() => DeliveryCountsAsync(configId), KnowledgeBaseCreatedTrigger, FileCopiedTrigger, 2);
        deliveries.Should().BeEquivalentTo(new Dictionary<long, long> { [KnowledgeBaseCreatedTrigger] = 1, [FileCopiedTrigger] = 2 });
    }

    private async Task<int> SubscribeToAllAsync()
    {
        await _webApiClient.Authenticate(Owner);

        var config = await _webhooksApi.CreateWebhookAsync(WebhookTarget.Subscription(WebhookTrigger.All), TestContext.Current.CancellationToken);

        return config.Response.Id;
    }

    /// <summary>The audit records of this portal per action, of the two actions of a job.</summary>
    private async Task<Dictionary<long, long>> AuditCountsAsync()
    {
        await using var db = await Fixture.CreateDbContextAsync<MessagesContext>(TestContext.Current.CancellationToken);

        return await db.AuditEvents
            .Where(record => record.TenantId == TenantId && (record.Action == KnowledgeBaseCreatedAction || record.Action == FileCopiedAction))
            .GroupBy(record => record.Action!.Value)
            .Select(group => new { Action = group.Key, Count = group.LongCount() })
            .ToDictionaryAsync(row => (long)row.Action, row => row.Count, TestContext.Current.CancellationToken);
    }

    /// <summary>The deliveries of a subscription of this portal per trigger, of the two triggers of a job.</summary>
    private async Task<Dictionary<long, long>> DeliveryCountsAsync(int configId)
    {
        await using var db = await Fixture.CreateDbContextAsync<WebhooksDbContext>(TestContext.Current.CancellationToken);

        return await db.WebhooksLogs
            .Where(record => record.TenantId == TenantId && record.ConfigId == configId
                             && (record.Trigger == (CoreWebhookTrigger)KnowledgeBaseCreatedTrigger || record.Trigger == (CoreWebhookTrigger)FileCopiedTrigger))
            .GroupBy(record => record.Trigger)
            .Select(group => new { Trigger = group.Key, Count = group.LongCount() })
            .ToDictionaryAsync(row => (long)row.Trigger, row => row.Count, TestContext.Current.CancellationToken);
    }

    /// <summary>The rows per key, read until the first key is there and the second has its rows, or 30 seconds pass.</summary>
    private static async Task<Dictionary<long, long>> PollCountsAsync(Func<Task<Dictionary<long, long>>> read, long first, long second, int secondCount)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var counts = await read();

            if ((counts.ContainsKey(first) && counts.GetValueOrDefault(second) >= secondCount) || DateTime.UtcNow >= deadline)
            {
                return counts;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
