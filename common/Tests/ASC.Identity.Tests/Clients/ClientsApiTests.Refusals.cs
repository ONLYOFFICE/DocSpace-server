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

namespace ASC.Identity.Tests.Clients;

public partial class ClientsApiTests
{
    /// <summary>
    /// The id without its hyphens is the same client, as for the other operations: the consent goes, and the record
    /// names the client by the id the service writes. What is no id revokes nothing and still answers 200.
    /// </summary>
    [Fact]
    public async Task Revoke_WithAnotherSpellingOfTheId_RevokesTheConsent()
    {
        SkipWithoutStores();
        var owner = NewUser();
        var member = NewUser();
        var (id, _) = await CreateAsync(owner);
        await ConsentAsync(member, id, new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), _scope);
        _audit.Clear();

        using var notAnId = await Send(HttpMethod.Delete, $"{Clients}/not-an-id/revoke", member);
        using var before = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", member);
        using var response = await Send(HttpMethod.Delete, $"{Clients}/{Guid.Parse(id):N}/revoke", member);
        using var after = await Send(HttpMethod.Get, $"{Clients}/consents?limit=50", member);

        notAnId.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(before)).GetProperty("data").GetArrayLength().Should().Be(1);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Json(after)).GetProperty("data").GetArrayLength().Should().Be(0);
        _audit.Records.Select(r => (r.Action, r.ClientId)).Should().Equal((MessageAction.RevokeUserClient, id));
    }

    /// <summary>Twelve addresses of 6 000 characters do not fit their column: the answer is a 400 that names the fields, not a 500.</summary>
    [Fact]
    public async Task AddressesTooLongToStore_Answer400WithTheirFields()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(user);
        HashSet<string> huge = [.. Enumerable.Range(0, 12).Select(i => $"https://app{i}.example.com/" + new string('a', 6000))];
        var body = Body();
        body.RedirectUris = huge;
        body.AllowedOrigins = huge;
        var update = Update();
        update.RedirectUris = huge;

        using var created = await Send(HttpMethod.Post, Clients, user, body: body);
        using var updated = await Send(HttpMethod.Put, $"{Clients}/{id}", user, body: update);

        created.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Fields(await Json(created)).Should().BeEquivalentTo(["redirect_uris", "allowed_origins"]);
        updated.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Fields(await Json(updated)).Should().Equal("redirect_uris");
    }

    /// <summary>An address OpenIddict does not save is refused like any other invalid field: with the errors array and the field.</summary>
    [Fact]
    public async Task CallbackWithAFragment_Answers400WithItsField_OnCreateAndUpdate()
    {
        SkipWithoutStores();
        var user = NewUser();
        var (id, _) = await CreateAsync(user);
        var redirect = Body();
        redirect.RedirectUris = ["https://app.example.com/callback#state"];
        var logout = Body();
        logout.LogoutRedirectUri = "https://app.example.com/logout#state";
        var update = Update();
        update.RedirectUris = ["https://app.example.com/callback?iss=https://other.example.com"];

        using var createdRedirect = await Send(HttpMethod.Post, Clients, user, body: redirect);
        using var createdLogout = await Send(HttpMethod.Post, Clients, user, body: logout);
        using var updated = await Send(HttpMethod.Put, $"{Clients}/{id}", user, body: update);

        new[] { createdRedirect, createdLogout, updated }.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.BadRequest);
        Fields(await Json(createdRedirect)).Should().Equal("redirect_uris");
        Fields(await Json(createdLogout)).Should().Equal("logout_redirect_uri");
        Fields(await Json(updated)).Should().Equal("redirect_uris");
    }

    private static List<string?> Fields(JsonElement problem)
    {
        problem.GetProperty("detail").GetString().Should().Be("Validation failed");

        return [.. problem.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString())];
    }
}
