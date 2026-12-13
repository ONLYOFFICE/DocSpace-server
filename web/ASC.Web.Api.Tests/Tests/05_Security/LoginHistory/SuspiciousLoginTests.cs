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

namespace ASC.Web.Api.Tests.Tests._05_Security.LoginHistory;

/// <summary>
/// The check that follows a successful sign-in (openspec history-and-audit, "Suspicious-login notification"): the
/// new login event is compared with the account's previous successful sign-ins, and two signs out of three write a
/// <c>SuspiciousLoginDetected</c> event, which is stored in the audit trail, not in the login history. The check
/// runs after the sign-in request has answered, so the test reads both lists on a deadline. All sign-ins of the test
/// come from one address, so the country sign never holds here: the two signs are the new device and the failed
/// attempts.
/// </summary>
[Trait("Category", "Security")]
public class SuspiciousLoginTests(
    AspireAppFixture fixture)
    : LoginHistoryTestBase(fixture)
{
    private const int SuspiciousLoginDetected = 7005;
    private const string LoginHistory = "api/2.0/security/audit/login/last";
    private const string AuditTrail = "api/2.0/security/audit/events/last";
    private const string Chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
    private const string Firefox = "Mozilla/5.0 (X11; Linux x86_64; rv:121.0) Gecko/20100101 Firefox/121.0";

    [Fact]
    public async Task SignIn_NewDeviceAfterThreeFailedAttempts_RecordsSuspiciousLoginForThatAccountOnly()
    {
        // Arrange - an account with one sign only: two devices and no failed attempt.
        var quiet = await InviteContact(EmployeeType.User);
        (await SignInAsync(quiet.Email, quiet.Password, Chrome)).Should().Be(HttpStatusCode.OK);
        (await SignInAsync(quiet.Email, quiet.Password, Firefox)).Should().Be(HttpStatusCode.OK);

        // An account with two signs: a known device, three failed attempts, then another device.
        var member = await InviteContact(EmployeeType.User);
        (await SignInAsync(member.Email, member.Password, Chrome)).Should().Be(HttpStatusCode.OK);

        for (var i = 0; i < 3; i++)
        {
            (await SignInAsync(member.Email, "wrong-" + member.Password, Chrome)).Should().Be(HttpStatusCode.Unauthorized);
        }

        // The failed attempts reach the history after their requests have answered, and the check counts only the
        // ones recorded before the sign-in it judges.
        var before = await PollAsync(LoginHistory, events => events.Count(e => IsFailedAttempt(e, member.Email)) >= 3);
        before.Count(e => IsFailedAttempt(e, member.Email)).Should().Be(3, "three sign-ins with a wrong password were sent");

        // Act
        (await SignInAsync(member.Email, member.Password, Firefox)).Should().Be(HttpStatusCode.OK);

        // Assert
        var events = await PollAsync(AuditTrail, history => history.Any(e => IsSuspicious(e, member.Id)));

        events.Count(e => IsSuspicious(e, member.Id)).Should().Be(1, "a new device and three failed attempts are two signs");
        events.Should().NotContain(e => IsSuspicious(e, quiet.Id), "a new device alone is one sign");
    }

    private static bool IsSuspicious(JsonNode loginEvent, Guid userId)
    {
        return loginEvent["actionId"]!.GetValue<int>() == SuspiciousLoginDetected
               && loginEvent["userId"]!.GetValue<Guid>() == userId;
    }

    private static bool IsFailedAttempt(JsonNode loginEvent, string email)
    {
        return loginEvent["actionId"]!.GetValue<int>() == (int)MessageAction.LoginFailViaApi
               && string.Equals(loginEvent["login"]?.GetValue<string>(), email, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<HttpStatusCode> SignInAsync(string email, string password, string userAgent)
    {
        await _webApiClient.Authenticate(null);

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/2.0/authentication");
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        request.Content = JsonContent.Create(new { userName = email, password });

        using var response = await _webApiClient.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private async Task<List<JsonNode>> PollAsync(string path, Func<List<JsonNode>, bool> until)
    {
        await _webApiClient.Authenticate(Owner);

        var deadline = DateTime.UtcNow.AddSeconds(20);

        while (true)
        {
            using var response = await _webApi.GetAsync(path, TestContext.Current.CancellationToken);
            var events = (await _webApi.ReadAsync<JsonArray>(response, TestContext.Current.CancellationToken)).Select(e => e!).ToList();

            if (until(events) || DateTime.UtcNow >= deadline)
            {
                return events;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }
}
