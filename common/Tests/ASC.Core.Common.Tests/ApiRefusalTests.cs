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
/// A route that reports the refusal of one item of a list answers it as the exception handler answers the same
/// exception for a single call: the same status and the same message.
/// </summary>
public class ApiRefusalTests
{
    public static TheoryData<Exception> Refusals => new()
    {
        new ItemNotFoundException("No such entry"),
        new FileNotFoundException("No such file"),
        new DirectoryNotFoundException("No such folder"),
        new ArgumentException(null, "privateKeyEnc"),
        new System.Security.SecurityException("Not allowed"),
        new UnauthorizedAccessException("Not allowed"),
        new AuthorizingException(ASC.Core.Configuration.Constants.Guest, ASC.Core.Users.Constants.Action_EditUser, null, null),
        new InvalidOperationException("You don't have enough permission to perform the operation"),
        new CustomHttpException(HttpStatusCode.Conflict, "Already there")
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task ARefusal_HasTheStatusAndMessageTheHandlerAnswers(Exception exception)
    {
        var (status, message) = await Handle(exception);

        ApiRefusal.Of(exception).Should().Be((status, message!));
    }

    public static TheoryData<Exception> Faults => new()
    {
        new Exception("Broken"),
        new CustomHttpException(HttpStatusCode.InternalServerError, "Broken")
    };

    [Theory]
    [MemberData(nameof(Faults))]
    public async Task AFault_IsNoRefusal(Exception exception)
    {
        var (status, _) = await Handle(exception);

        status.Should().Be(500);
        ApiRefusal.Of(exception).Should().BeNull();
    }

    private static async Task<(int Status, string? Message)> Handle(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await new CustomExceptionHandler(NullLogger<CustomExceptionHandler>.Instance).TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestContext.Current.CancellationToken);

        return (context.Response.StatusCode, body.RootElement.GetProperty("error").GetProperty("message").GetString());
    }
}
