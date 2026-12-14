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

namespace ASC.Web.Api.Tests.Tests._03_Authentication;

/// <summary>
/// POST /api/2.0/authentication with the id of the user in <c>userName</c>. The server then looks the user up by
/// the id together with the stored password hash, where a sign-in by email reads the users with the email first.
/// </summary>
[Trait("Category", "Authentication")]
public class AuthenticateByUserIdTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task AuthenticateMe_UserIdAndPassword_ReturnsToken()
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);
        await _webApiClient.Authenticate(null);

        // Act
        var result = await _authenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: member.Id.ToString(), password: member.Password),
            TestContext.Current.CancellationToken);

        // Assert
        result.Response.Token.Should().NotBeNullOrEmpty();
        result.Response.Tfa.Should().BeFalse();
    }

    [Fact]
    public async Task AuthenticateMe_UserIdAndWrongPassword_ThrowsUnauthorized()
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);
        await _webApiClient.Authenticate(null);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _authenticationApi.AuthenticateMeAsync(
                new AuthRequestDto(userName: member.Id.ToString(), password: member.Password + "x"),
                TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
        exception.ErrorContent!.ToString().Should().Contain("User authentication failed");
    }

    [Fact]
    public async Task AuthenticateMe_UserIdAndPasswordOfAnotherMember_ThrowsUnauthorized()
    {
        // Arrange
        var member = await InviteContact(EmployeeType.User);
        var another = await InviteContact(EmployeeType.User);
        await _webApiClient.Authenticate(null);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _authenticationApi.AuthenticateMeAsync(
                new AuthRequestDto(userName: member.Id.ToString(), password: another.Password),
                TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
        exception.ErrorContent!.ToString().Should().Contain("User authentication failed");
    }

    [Fact]
    public async Task AuthenticateMe_UserIdAndPasswordOfAnotherPortalsMember_ThrowsUnauthorized()
    {
        // Arrange
        using var anotherPortal = await Fixture.CreatePortalAsync(TestContext.Current.CancellationToken);
        await anotherPortal.PeopleHttpClient.Authenticate(anotherPortal.Owner);
        var stranger = Initializer.FakerMember.Generate();
        var strangerId = (await anotherPortal.ProfilesApi.AddMemberWithHttpInfoAsync(new MemberRequestDto
        {
            CultureName = "en-US",
            Spam = false,
            Email = stranger.Email,
            Password = stranger.Password,
            FirstName = stranger.FirstName,
            LastName = stranger.LastName,
            Type = EmployeeType.User
        }, TestContext.Current.CancellationToken)).Data.Response.Id;
        await anotherPortal.WebApiHttpClient.Authenticate(null);
        await _webApiClient.Authenticate(null);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _authenticationApi.AuthenticateMeAsync(
                new AuthRequestDto(userName: strangerId.ToString(), password: stranger.Password),
                TestContext.Current.CancellationToken));
        var onItsOwnPortal = await anotherPortal.AuthenticationApi.AuthenticateMeAsync(
            new AuthRequestDto(userName: strangerId.ToString(), password: stranger.Password),
            TestContext.Current.CancellationToken);

        // Assert
        exception.ErrorCode.Should().Be(401);
        exception.ErrorContent!.ToString().Should().Contain("User authentication failed");
        onItsOwnPortal.Response.Token.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task AuthenticateMe_UnknownUserId_ThrowsUnauthorized()
    {
        // Arrange
        await _webApiClient.Authenticate(null);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _authenticationApi.AuthenticateMeAsync(
                new AuthRequestDto(userName: Guid.NewGuid().ToString(), password: Owner.Password),
                TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(401);
        exception.ErrorContent!.ToString().Should().Contain("User authentication failed");
    }
}
