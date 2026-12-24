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

namespace ASC.Web.Api.Tests.Tests._04_Portal.Lifecycle;

/// <summary>
/// What the lifecycle classes share: calls of the system API through its SDK client, and polling of an
/// answer that changes once Web.Api sees a status saved by another process through its tenant cache.
/// </summary>
public abstract class PortalLifecycleTestBase(AspireAppFixture fixture) : BaseTest(fixture)
{
    /// <summary>
    /// Calls the system API. <paramref name="signedIn"/> sends the call as this test's portal with the sign-in of its
    /// Web.Api client, which the server-only methods require; without it the call is anonymous.
    /// </summary>
    protected async Task<T> ApiSystemAsync<T>(Func<ApiSystemPortalApi, Task<T>> call, bool signedIn = false)
    {
        // Once: a suspended portal refuses the sign-in itself, and the token taken before keeps working.
        if (signedIn && _webApiClient.DefaultRequestHeaders.Authorization is null)
        {
            await _webApiClient.Authenticate(Owner);
        }

        using var client = Fixture.CreateApiSystemClient(signedIn ? Clients : null);

        return await call(new ApiSystemPortalApi(client, Fixture.ApiSystemConfiguration));
    }

    /// <summary>
    /// Calls the system API as <see cref="ApiSystemAsync{T}"/> does, expects it to refuse with
    /// <paramref name="expected"/> and returns the JSON body of the refusal: the SDK has no model for it.
    /// </summary>
    protected async Task<JsonElement> ApiSystemRefusalAsync<T>(HttpStatusCode expected, Func<ApiSystemPortalApi, Task<T>> call, bool signedIn = false)
    {
        var exception = await Assert.ThrowsAsync<ApiException>(() => ApiSystemAsync(call, signedIn));

        exception.ErrorCode.Should().Be((int)expected);

        using var body = JsonDocument.Parse(exception.ErrorContent!.ToString()!);

        return body.RootElement.Clone();
    }

    /// <summary>Asks the system API whether <paramref name="portalName"/> can be registered; the name has to be free.</summary>
    protected Task<PortalNameValidationResponseDto> ValidatePortalNameAsync(string portalName)
    {
        return ApiSystemAsync(api => api.CheckExistingNamePortalAsync(new TenantModel(portalName: portalName), TestContext.Current.CancellationToken));
    }

    /// <summary>The body of the 400 the system API refuses <paramref name="portalName"/> with.</summary>
    protected Task<JsonElement> RefusedPortalNameAsync(string portalName)
    {
        return ApiSystemRefusalAsync(HttpStatusCode.BadRequest,
            api => api.CheckExistingNamePortalAsync(new TenantModel(portalName: portalName), TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Repeats <paramref name="request"/> until it answers <paramref name="expected"/> or 15 seconds pass, and
    /// returns the status of the last answer - the SDK's for a success, its <see cref="ApiException"/>'s otherwise.
    /// </summary>
    protected static async Task<HttpStatusCode> PollAsync(Func<Task> request, HttpStatusCode expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);

        while (true)
        {
            HttpStatusCode status;

            try
            {
                await request();
                status = HttpStatusCode.OK;
            }
            catch (ApiException exception)
            {
                status = (HttpStatusCode)exception.ErrorCode;
            }

            if (status == expected || DateTime.UtcNow >= deadline)
            {
                return status;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>A portal name nobody has: lower-case, starts with a letter, 13 characters.</summary>
    protected static string FreePortalName()
    {
        return "t" + Guid.NewGuid().ToString("N")[..12];
    }
}
