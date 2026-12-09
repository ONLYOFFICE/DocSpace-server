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

namespace ASC.AI.Tests.Tests.ScopeTests;

/// <summary>
/// Shared setup of the scope suites: an API key of a User holding exactly the scopes under test, and a client that
/// sends it. A key reaches the same scope check as an OAuth token (both arrive as <c>scope</c> claims), so the
/// scenarios run on keys; <see cref="AiScopeOAuthTokenTests"/> repeats the public ones with a token.
/// </summary>
public abstract class ScopeTestBase(AspireAppFixture fixture) : BaseTest(fixture)
{
    /// <summary>
    /// Invites a User: the lowest type that may use the AI routes, so no answer here rests on an admin's rights.
    /// </summary>
    protected Task<User> InviteKeyOwnerAsync() => InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);

    /// <summary>Creates an API key of <paramref name="creator"/> holding exactly <paramref name="scopes"/>; returns its secret.</summary>
    protected async Task<string> CreateKeyAsync(User creator, params string[] scopes)
    {
        await PeopleHttpClient.Authenticate(creator);

        var key = await ApiKeysApi.CreateApiKeyAsync(
            new CreateApiKeyRequestDto("Autotest AI scope key", [.. scopes]),
            TestContext.Current.CancellationToken);

        return key.Response.Key;
    }

    /// <summary>
    /// Makes <paramref name="client"/> send the key or the OAuth access token instead of a session. The clients belong
    /// to this test alone, so nothing is restored; a test that reads the state afterwards authenticates the client as
    /// a user again.
    /// </summary>
    protected static void SignInWithBearer(HttpClient client, string keyOrToken)
    {
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", keyOrToken);
    }
}
