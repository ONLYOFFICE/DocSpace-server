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

namespace ASC.AI.Tests.Tests.WebSearchTests;

/// <summary>
/// The AI configuration event the clients of a portal get when its web-search configuration changes: what a member may
/// do in a Knowledge room (<c>security.CreateWebsite</c>) depends on it.
/// </summary>
[Trait("Category", "Functional")]
[Trait("Feature", "AI/WebSearch")]
public class WebSearchEventsTests(AspireAppFixture fixture) : WebSearchTestBase(fixture)
{
    private const string ChangeAiConfig = "s:change-ai-config";

    [Fact]
    public async Task StoredAndClearedConfig_EachTellsTheClientsOfThePortal()
    {
        using var stub = new WebSearchProviderStub();
        await using var socket = await ConnectSocket(Owner);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "quota");

        await StoreStubAsync(stub);
        await socket.WaitForCountAsync(ChangeAiConfig, _ => true, 1, cancellationToken: TestContext.Current.CancellationToken);

        var cleared = await ClearAsync();

        cleared.Status.Should().Be(200, cleared.ToString());
        await socket.WaitForCountAsync(ChangeAiConfig, _ => true, 2, cancellationToken: TestContext.Current.CancellationToken);
    }
}
