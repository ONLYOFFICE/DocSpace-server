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

namespace ASC.Web.Api.Tests.Tests._05_Security.ActiveConnections;

/// <summary>
/// PUT /api/2.0/security/activeconnections/logoutallchangepassword returns the password change link, built the way
/// the link of the password reminder letter is. The link has to lead to the portal: whoever sends the request
/// chooses its <c>origin</c> query parameter, its <c>Host</c> and its <c>X-Forwarded-Host</c>, and a link to another
/// host hands the confirmation key to that host (bug 86456).
/// </summary>
[Trait("Category", "Security")]
[Trait("Bug", "86456")]
public class LogOutAllChangePasswordLinkAddressTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const string Path = "api/2.0/security/activeconnections/logoutallchangepassword";
    private const string ForeignHost = "another.example.net";

    [Fact]
    public async Task LogOutAllActiveConnectionsChangePassword_OriginQueryOfAHostThePortalDoesNotKeep_LinkLeadsToThePortal()
    {
        // Arrange
        var member = await InviteMember(EmployeeType.User);
        var portalAddress = await GetLinkAddressAsync(member, Path, _ => { });

        // Act
        var address = await GetLinkAddressAsync(member, $"{Path}?origin=http://{ForeignHost}", _ => { });

        // Assert
        address.Should().Be(portalAddress);
    }

    /// <summary>
    /// The origin parameter names an address only in a callback the editing service signed. In any other request
    /// it does not choose the port of the link either, also when it names the portal's own host.
    /// </summary>
    [Fact]
    public async Task LogOutAllActiveConnectionsChangePassword_OriginQueryOfThePortalWithAPort_PortIsNotTaken()
    {
        // Arrange
        var member = await InviteMember(EmployeeType.User);
        var portalAddress = new Uri(await GetLinkAddressAsync(member, Path, _ => { }));
        var withoutOrigin = await GetLinkAddressAsync(member, Path, request => request.Headers.Host = ForeignHost);

        // Act
        var address = await GetLinkAddressAsync(member, $"{Path}?origin={portalAddress.Scheme}://{portalAddress.Host}:8443", request => request.Headers.Host = ForeignHost);

        // Assert
        address.Should().Be(withoutOrigin);
    }

    [Fact]
    public async Task LogOutAllActiveConnectionsChangePassword_HostOfAHostThePortalDoesNotKeep_LinkLeadsToThePortal()
    {
        // Arrange
        var member = await InviteMember(EmployeeType.User);
        var portalAddress = await GetLinkAddressAsync(member, Path, _ => { });

        // Act
        var address = await GetLinkAddressAsync(member, Path, request => request.Headers.Host = ForeignHost);

        // Assert: the port came with the Host too, so only the host is the portal's to give
        new Uri(address).Host.Should().Be(new Uri(portalAddress).Host);
    }

    [Fact]
    public async Task LogOutAllActiveConnectionsChangePassword_ForwardedHostOfAHostThePortalDoesNotKeep_LinkLeadsToThePortal()
    {
        // Arrange
        var member = await InviteMember(EmployeeType.User);
        var portalAddress = await GetLinkAddressAsync(member, Path, _ => { });

        // Act
        var address = await GetLinkAddressAsync(member, Path, request => request.Headers.TryAddWithoutValidation("X-Forwarded-Host", ForeignHost));

        // Assert: the port came with the forwarded host too, so only the host is the portal's to give
        new Uri(address).Host.Should().Be(new Uri(portalAddress).Host);
    }

    /// <summary>
    /// The case next to the defect that has to keep working: a request by the portal's own host keeps the port it
    /// came by, as a portal published on a port of its own needs.
    /// </summary>
    [Fact]
    public async Task LogOutAllActiveConnectionsChangePassword_HostOfThePortalWithAPort_LinkKeepsThePort()
    {
        // Arrange
        var member = await InviteMember(EmployeeType.User);
        var portalAddress = new Uri(await GetLinkAddressAsync(member, Path, _ => { }));
        var portalHost = $"{portalAddress.Host}:8443";

        // Act
        var address = await GetLinkAddressAsync(member, Path, request => request.Headers.Host = portalHost);

        // Assert
        address.Should().Be($"{portalAddress.Scheme}://{portalHost}");
    }

    /// <summary>
    /// A page without an origin of its own (a sandboxed frame, a file opened from disk) sends "Origin: null". It
    /// names no portal; the request is still answered, by the portal of its host.
    /// </summary>
    [Fact]
    public async Task LogOutAllActiveConnectionsChangePassword_OriginHeaderNull_IsAnswered()
    {
        // Arrange
        var member = await InviteMember(EmployeeType.User);
        var portalAddress = new Uri(await GetLinkAddressAsync(member, Path, _ => { }));
        await _webApiClient.Authenticate(member, forceRefresh: true);

        using var request = new HttpRequestMessage(HttpMethod.Put, Path);
        request.Headers.Remove("Origin");
        request.Headers.TryAddWithoutValidation("Origin", "null");
        request.Headers.Host = portalAddress.Authority;

        // Act
        using var response = await _webApiClient.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Signs in as <paramref name="member"/> (the call ends every connection of the caller, so each call needs a new
    /// one, with a token of its own), sends the request and returns scheme, host and port of the link it answers with.
    /// </summary>
    private async Task<string> GetLinkAddressAsync(User member, string path, Action<HttpRequestMessage> configure)
    {
        await _webApiClient.Authenticate(member, forceRefresh: true);

        // Raw HTTP: the generated client can send neither a query parameter the operation does not declare nor a Host.
        using var request = new HttpRequestMessage(HttpMethod.Put, path);
        configure(request);

        using var response = await _webApiClient.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var link = await _webApi.ReadAsync<string>(response, TestContext.Current.CancellationToken);
        link.Should().Contain("/confirm/PasswordChange");

        return new Uri(link).GetLeftPart(UriPartial.Authority);
    }
}
