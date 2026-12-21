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

namespace ASC.Files.Tests.ApiFactories;

/// <summary>
/// One portal for all the tests of a class, with what they prepare once and only read afterwards. A class asks for it
/// with <c>IClassFixture&lt;SharedPortal&gt;</c> and hands it to <c>BaseTest.Shared</c>; the tests of a class run one
/// after another, so they never use it at the same time.
/// </summary>
/// <remarks>
/// For a class whose tests leave the portal as the next one expects it: each creates the entries it acts on and
/// changes no setting, quota or member of the portal. A test that counts what the portal holds, expects a title to be
/// free or an empty section, or changes a shared member keeps the portal of its own.
/// </remarks>
public sealed class SharedPortal(AspireAppFixture fixture) : IAsyncLifetime
{
    private readonly Dictionary<string, object> _prepared = [];
    private readonly List<(HttpClient Client, System.Net.Http.Headers.AuthenticationHeaderValue? Authorization)> _handedOut = [];

    public PortalClients Clients { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Clients = await fixture.CreatePortalAsync(TestContext.Current.CancellationToken);

        foreach (var client in (HttpClient[])[Clients.FilesHttpClient, Clients.PeopleHttpClient, Clients.WebApiHttpClient, Clients.StudioHttpClient])
        {
            _handedOut.Add((client, client.DefaultRequestHeaders.Authorization));
        }
    }

    /// <summary>
    /// Puts the clients back as the portal handed them out, whoever the previous test signed in on them and whatever
    /// link token it sent: a test starts from the state a portal of its own gives it.
    /// </summary>
    public void ResetClients()
    {
        foreach (var (client, authorization) in _handedOut)
        {
            client.DefaultRequestHeaders.Authorization = authorization;
            client.DefaultRequestHeaders.Remove(HttpRequestExtensions.RequestTokenHeader);
        }
    }

    public ValueTask DisposeAsync()
    {
        Clients.Dispose();

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// What the first test that asks for <paramref name="key"/> prepared. A preparation that failed is not kept, so
    /// the next test prepares it again and fails for the same reason.
    /// </summary>
    public async Task<T> OnceAsync<T>(string key, Func<Task<T>> prepare) where T : notnull
    {
        if (_prepared.TryGetValue(key, out var prepared))
        {
            return (T)prepared;
        }

        var created = await prepare();
        _prepared[key] = created;

        return created;
    }
}
