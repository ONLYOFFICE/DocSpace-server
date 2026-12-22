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
        const string audit = "SELECT action, COUNT(*) FROM audit_events WHERE tenant_id = @tenant AND action IN (@first, @second) GROUP BY action;";
        // a copy between two sections is recorded twice, for the source and for the target, as any file copy is
        var records = await PollCountsAsync(audit, 0, KnowledgeBaseCreatedAction, FileCopiedAction, 4);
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
        const string journal = "SELECT `trigger`, COUNT(*) FROM webhooks_logs WHERE tenant_id = @tenant AND config_id = @config AND `trigger` IN (@first, @second) GROUP BY `trigger`;";
        var deliveries = await PollCountsAsync(journal, configId, KnowledgeBaseCreatedTrigger, FileCopiedTrigger, 2);
        deliveries.Should().BeEquivalentTo(new Dictionary<long, long> { [KnowledgeBaseCreatedTrigger] = 1, [FileCopiedTrigger] = 2 });
    }

    private async Task<int> SubscribeToAllAsync()
    {
        await _webApiClient.Authenticate(Owner);

        var config = await _webhooksApi.CreateWebhookAsync(WebhookTarget.Subscription(WebhookTrigger.All), TestContext.Current.CancellationToken);

        return config.Response.Id;
    }

    /// <summary>The rows per key, read until the first key is there and the second has its rows, or 30 seconds pass.</summary>
    private async Task<Dictionary<long, long>> PollCountsAsync(string sql, int configId, long first, long second, int secondCount)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var counts = new Dictionary<long, long>();

            await using (var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken))
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                command.Parameters.AddWithValue("@tenant", TenantId);
                command.Parameters.AddWithValue("@config", configId);
                command.Parameters.AddWithValue("@first", first);
                command.Parameters.AddWithValue("@second", second);

                await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
                while (await reader.ReadAsync(TestContext.Current.CancellationToken))
                {
                    counts[reader.GetInt64(0)] = reader.GetInt64(1);
                }
            }

            if ((counts.ContainsKey(first) && counts.GetValueOrDefault(second) >= secondCount) || DateTime.UtcNow >= deadline)
            {
                return counts;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
