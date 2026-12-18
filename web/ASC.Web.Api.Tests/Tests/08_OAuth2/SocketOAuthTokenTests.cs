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

namespace ASC.Web.Api.Tests.Tests._08_OAuth2;

/// <summary>
/// The socket hub on an OAuth access token, which the client sends from a frame opened with <c>auth=oauth</c>: whose
/// token opens a socket and which rooms that socket joins. The stack does not validate the token's signature, issuer
/// and audience (<c>core:oidc:disableValidateToken</c>), so these tests do not cover that validation.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "OAuth2/Socket")]
public class SocketOAuthTokenTests(AspireAppFixture fixture) : OAuth2TestBase(fixture)
{
    private const string ModifyFolder = "s:modify-folder";
    private const string AddUser = "s:add-user";

    // Web.Studio serves the hub, Files sends the folder events.
    protected override bool NeedsLazyResources => true;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("files:read")]
    [InlineData("files:write")]
    public async Task FilesScopeToken_ReceivesTheEventsOfAFolder(string scope)
    {
        // Arrange
        await using var socket = await ConnectAsync($"bearer {await IssueTokenAsync(scope)}");
        await _filesClient.Authenticate(Owner);
        var myDocuments = (await _foldersApi.GetMyFolderAsync(cancellationToken: Ct)).Response.Current.Id;
        await socket.SubscribeAsync(true, Ct, $"DIR-{myDocuments}");

        // Act
        var folder = (await _foldersApi.CreateFolderAsync(myDocuments, new CreateFolderRequest("Autotest oauth folder"), Ct)).Response;

        // Assert
        await socket.WaitForAsync(ModifyFolder, payload => IsCreated(payload, folder.Id), cancellationToken: Ct);
    }

    [Fact]
    public async Task FilesScopeToken_DoesNotReceiveTheEventsOfUsers()
    {
        // Arrange: the same user, once with a session and once with the token
        var token = await IssueTokenAsync("files:read");
        await using var session = await Clients.ConnectSocketAsync(Owner, Ct);
        await using var socket = await ConnectAsync($"bearer {token}");
        await session.SubscribeAsync(false, Ct, "users");
        await socket.SubscribeAsync(false, Ct, "users");

        // Act
        var user = await InviteContact(EmployeeType.User);

        // Assert
        bool IsInvited(JsonElement payload) => payload.GetProperty("id").GetString() == user.Id.ToString();
        await session.WaitForAsync(AddUser, IsInvited, cancellationToken: Ct);
        (await socket.ArrivesWithinAsync(AddUser, IsInvited, TimeSpan.FromSeconds(2), Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task FilesScopeToken_IsNotWrittenToTheLog()
    {
        // Arrange
        var token = await IssueTokenAsync("files:read");

        // Act: "bearer", as the client sends it, which the JWT scheme of the API does not read
        await using var socket = await ConnectAsync($"bearer {token}");

        // Assert: once the line of this connection is in the log, whatever the handshake wrote before it is there too
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!await Fixture.WebStudioLogContainsAsync($"connected: user {Owner.Id}"))
        {
            DateTime.UtcNow.Should().BeBefore(deadline, "the connection of the owner is logged");
            await Task.Delay(200, Ct);
        }

        (await Fixture.WebStudioLogContainsAsync(token)).Should().BeFalse("a log holds no tokens");
    }

    [Fact]
    public async Task TokenWithoutAFilesScope_IsRefused()
    {
        var token = await IssueTokenAsync("accounts:read");

        await AssertRefusedAsync($"bearer {token}");
    }

    [Fact]
    public async Task ApiKey_IsRefused()
    {
        await _peopleClient.Authenticate(Owner);
        var key = (await _apiKeysApi.CreateApiKeyAsync(new CreateApiKeyRequestDto("Autotest socket key", ["files:read"]), Ct)).Response.Key;

        await AssertRefusedAsync($"Bearer {key}");
    }

    private static bool IsCreated(JsonElement payload, int folderId)
    {
        return payload.GetProperty("cmd").GetString() == "create"
               && payload.GetProperty("type").GetString() == "folder"
               && payload.GetProperty("id").GetRawText() == folderId.ToString(CultureInfo.InvariantCulture);
    }

    private async Task<PortalSocket> ConnectAsync(string authorization)
    {
        await Fixture.WaitForSocketHubAsync().WaitAsync(Ct);

        return await PortalSocket.ConnectWithHeaderAsync(PortalName, authorization, Ct);
    }

    /// <summary>The hub refuses the header, while a session of the same user connects.</summary>
    private async Task AssertRefusedAsync(string authorization)
    {
        await using (await Clients.ConnectSocketAsync(Owner, Ct))
        {
        }

        await Assert.ThrowsAsync<ConnectionException>(async () =>
        {
            await using var socket = await ConnectAsync(authorization);
        });
    }

    /// <summary>
    /// Registers an application of the owner that holds exactly <paramref name="scope"/> and returns the owner's access
    /// token for it, by the <c>personal_access_token</c> grant of the portal's "generate token" dialog.
    /// </summary>
    private async Task<string> IssueTokenAsync(string scope)
    {
        await Fixture.WaitForRouterAsync().WaitAsync(Ct);

        var signature = await GetSignatureAsync();
        ApplySignature(signature);

        var application = await _clientManagementApi.CreateClientAsync(
            new CreateClientRequest(
                name: "Autotest socket application",
                logo: OAuthLogo,
                websiteUrl: "https://example.com",
                termsUrl: "https://example.com/terms",
                policyUrl: "https://example.com/policy",
                redirectUris: ["https://example.com/callback"],
                allowedOrigins: ["https://example.com"],
                logoutRedirectUri: "https://example.com/logout",
                scopes: [scope]),
            Ct);

        // Raw: the SDK's exchangeToken has no scope parameter, and the grant reads the user's signature from a header
        using var request = new HttpRequestMessage(HttpMethod.Post, "/oauth2/token");
        request.Headers.TryAddWithoutValidation("x-signature", signature);
        request.Headers.TryAddWithoutValidation("X-Disable-Redirect", "true");
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "personal_access_token",
            ["client_id"] = application.ClientId,
            ["client_secret"] = application.ClientSecret,
            ["scope"] = scope
        });

        using var response = await Clients.IdentityAuthorizationHttpClient.SendAsync(request, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, "the token endpoint answered: {0}", body);

        using var json = JsonDocument.Parse(body);

        return json.RootElement.GetProperty("access_token").GetString()!;
    }
}
