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

namespace ASC.Core.Common.Tests;

/// <summary>
/// An answer of the identity service with an error: 500 and above is a failure of the service, reported as 502 with
/// a fixed text; below 500 it is a refusal of the request, reported as 403 through
/// <see cref="InvalidOperationException"/>. The texts of deleteMember, removeUsers and deletePortal promise the 502.
/// </summary>
public class IdentityClientAnswerTests
{
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public void ServerError_IsBadGatewayWithFixedText(HttpStatusCode status)
    {
        using var response = new HttpResponseMessage(status) { ReasonPhrase = "Upstream 10.0.0.5:8080 failed" };

        var act = () => ASC.Core.Common.Identity.IdentityClient.ThrowIfFailed(response);

        var exception = act.Should().Throw<CustomHttpException>().Which;
        exception.StatusCode.Should().Be((int)HttpStatusCode.BadGateway);
        exception.Message.Should().Be("The OAuth service failed");
    }

    [Theory]
    [InlineData((HttpStatusCode)499)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    public void ClientError_IsRefusal(HttpStatusCode status)
    {
        using var response = new HttpResponseMessage(status);

        var act = () => ASC.Core.Common.Identity.IdentityClient.ThrowIfFailed(response);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Success_DoesNotThrow()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK);

        var act = () => ASC.Core.Common.Identity.IdentityClient.ThrowIfFailed(response);

        act.Should().NotThrow();
    }

    /// <summary>
    /// The identity service refuses a signature whose user name is blank with 403. An invited member who has not
    /// signed up has no name, and deleting them failed with 403 until the email took its place.
    /// </summary>
    [Theory]
    [InlineData("", "invited@example.com", "invited@example.com")]
    [InlineData(" ", "invited@example.com", "invited@example.com")]
    [InlineData(null, "invited@example.com", "invited@example.com")]
    [InlineData("Jane Doe", "jane@example.com", "Jane Doe")]
    public void SignatureUserName_FallsBackToTheEmailWhenTheNameIsBlank(string? userName, string email, string expected)
    {
        ASC.Core.Common.Identity.IdentityClient.GetSignatureUserName(userName!, email).Should().Be(expected);
    }
}
