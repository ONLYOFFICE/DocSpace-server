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

namespace ASC.Files.Tests.Tests._07_Settings.Editor;

/// <summary>
/// The caller's own files settings that write an audit record - the new file name, the file extensions, the quick
/// actions and the deep link handling mode - show up in the audit trail, with the text of their action. An action the
/// audit trail does not map is left out of its list, so a record written but not mapped fails here too.
/// </summary>
/// <remarks>The deep link handling mode is set over raw HTTP: the generated SDK (4.1.0) predates that endpoint. The
/// events are asserted by their text: the generated <c>MessageAction</c> of the SDK predates the deep link action.</remarks>
[Trait("Category", "Settings")]
public class PersonalSettingsAuditTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private static readonly string[] _texts =
    [
        "New file name settings updated",
        "File extension display settings updated",
        "Quick actions settings updated",
        "Mobile file opening settings updated"
    ];

    [Fact]
    public async Task PersonalSettingsChanged_AreListedInTheAuditTrail()
    {
        await _filesClient.Authenticate(Owner);
        // the audit trail is read through the Web.Api client, which carries its own credentials
        await _webApiClient.Authenticate(Owner);

        // each call moves its setting away from the default, so each one changes something and is audited
        await _filesSettingsApi.KeepNewFileNameAsync(new SettingsRequestDto { Set = true }, TestContext.Current.CancellationToken);
        await _filesSettingsApi.DisplayFileExtensionAsync(new SettingsRequestDto { Set = true }, TestContext.Current.CancellationToken);
        await _filesSettingsApi.ShowQuickActionsAsync(new SettingsRequestDto { Set = false }, TestContext.Current.CancellationToken);
        using var response = await new RawApiClient(_filesClient).PutAsync(
            "api/2.0/files/deepLinkHandlingMode", new { handlingMode = (int)DeepLinkHandlingMode.App }, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        // the events are written by the audit service behind the message bus, after the requests return, in any order
        var actions = (await PollLastAuditEventsAsync(e => _texts.All(t => e.Any(x => x.Action == t)))).Select(e => e.Action).ToList();

        actions.Should().Contain(_texts);
    }

    private async Task<List<AuditEventDto>> PollLastAuditEventsAsync(Func<List<AuditEventDto>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var events = (await _auditTrailDataApi.GetLastAuditEventsAsync(TestContext.Current.CancellationToken)).Response ?? [];

            if (until(events) || DateTime.UtcNow >= deadline)
            {
                return events;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }
}
