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
/// The audit trail entries of the plugin operations, read through GET /api/2.0/security/audit/events/filter.
/// Audit events are written after the request returns, so the read is polled. The calls on the plugins of members
/// and the read of their entries are raw HTTP: the pinned SDK package has none of the <c>personalwebplugins</c>
/// operations, and its <c>MessageAction</c> does not know the actions 6130 and 6131 yet.
/// </summary>
[Trait("Category", "Settings")]
public class WebPluginAuditTests(
    AspireAppFixture fixture)
    : WebPluginTestBase(fixture)
{
    private static readonly MessageAction[] _pluginActions =
        [MessageAction.WebpluginUploaded, MessageAction.WebpluginUpdated, MessageAction.WebpluginDeleted];

    private async Task<List<AuditEventDto>> PollPluginEventsAsync(int expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);

        while (true)
        {
            var events = (await _auditTrailDataApi.GetAuditEventsByFilterAsync(count: 100, cancellationToken: TestContext.Current.CancellationToken)).Response
                .Where(e => e.ActionId.HasValue && _pluginActions.Contains(e.ActionId.Value))
                .ToList();

            if (events.Count >= expected || DateTime.UtcNow >= deadline)
            {
                return events;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task PluginLifecycle_WritesOneEntryPerChange_WithNameAndVersionAsTarget_AndNoneForReads()
    {
        // Arrange
        await UploadAsOwnerAsync("audit-plugin", "3.1.0");
        var target = $"{WebPluginsTestData.JsName("audit-plugin")}3.1.0";

        // Act: reads and a refresh in between must not be audited
        await GetPluginAsync("audit-plugin");
        await ListPluginsAsync();
        using (var refresh = await _webApiClient.PutAsync("api/2.0/settings/webplugins/audit-plugin/refresh", null, TestContext.Current.CancellationToken))
        {
            refresh.IsSuccessStatusCode.Should().BeTrue();
        }

        await UpdatePluginAsync("audit-plugin", false);
        await _webpluginsApi.DeleteWebPluginWithHttpInfoAsync("audit-plugin", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var events = await PollPluginEventsAsync(3);
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        events = await PollPluginEventsAsync(3);

        events.Select(e => e.ActionId!.Value).Should().BeEquivalentTo(_pluginActions);
        events.Should().OnlyContain(e => e.Target != null && e.Target.Contains(target));
        events.Should().OnlyContain(e => e.UserId == Owner.Id);
    }

    [Fact]
    public async Task SetMemberWebPlugin_SameStateTwice_WritesOneEntryPerChange()
    {
        // Arrange
        const string pluginName = "audit-member-same-state";
        var member = await InviteMember(EmployeeType.User);
        await UploadPersonalAsync(member, pluginName);
        await _webApiClient.Authenticate(Owner);

        // Act
        foreach (var enabled in new[] { false, false, true })
        {
            using var response = await _webApiClient.PutAsJsonAsync(
                $"api/2.0/settings/personalwebplugins/plugins/{member.Id}/{pluginName}", new { enabled }, TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
        }

        using (var delete = await _webApiClient.DeleteAsync(
            $"api/2.0/settings/personalwebplugins/plugins/{member.Id}/{pluginName}", TestContext.Current.CancellationToken))
        {
            delete.EnsureSuccessStatusCode();
        }

        var actions = await PollMemberPluginActionsAsync(member.Id);

        // Assert
        actions.Should().BeEquivalentTo([PersonalWebPluginUpdated, PersonalWebPluginUpdated, PersonalWebPluginDeleted]);
    }

    private const int PersonalWebPluginUpdated = 6130;

    private const int PersonalWebPluginDeleted = 6131;

    private static int ActionOf(JsonElement actionId)
    {
        return actionId.ValueKind == JsonValueKind.Number
            ? actionId.GetInt32()
            : actionId.GetString() switch
            {
                "PersonalWebPluginUpdated" => PersonalWebPluginUpdated,
                "PersonalWebPluginDeleted" => PersonalWebPluginDeleted,
                _ => 0
            };
    }

    private async Task<List<int>> PollMemberPluginActionsAsync(Guid memberId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);

        while (true)
        {
            using var response = await _webApiClient.GetAsync("api/2.0/security/audit/events/filter?count=100", TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
            var events = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("response");

            var actions = events.EnumerateArray()
                .Where(e => e.TryGetProperty("target", out var target) && target.ValueKind == JsonValueKind.Array &&
                    target.EnumerateArray().Any(item => item.ToString().Contains(memberId.ToString(), StringComparison.OrdinalIgnoreCase)))
                .Select(e => ActionOf(e.GetProperty("actionId")))
                .Where(action => action is PersonalWebPluginUpdated or PersonalWebPluginDeleted)
                .ToList();

            if (actions.Contains(PersonalWebPluginDeleted) || DateTime.UtcNow >= deadline)
            {
                return actions;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
