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


namespace ASC.Web.Api.Billing.Tests.Tests.RecoveryKey;

/// <summary>
/// The recovery key of private rooms exists on a self-hosted installation only: on SaaS its routes answer 403 to the
/// portal owner and <c>getFilesSettings</c> never reports it. This stack is the only SaaS one, so the files service
/// runs here as a lazy resource. The routes and the field go over raw HTTP: the pinned DocSpace.API.SDK does not have
/// them yet. shortcut: raw until the SDK is regenerated, then move to the SDK.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeySaasTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private async Task<HttpClient> FilesAsOwner()
    {
        await Fixture.WaitForLazyResourcesAsync().WaitAsync(TestContext.Current.CancellationToken);
        await _filesClient.Authenticate(Owner);

        return _filesClient;
    }

    [Fact]
    public async Task CreatingTheKey_Is403ForThePortalOwner_AndTheSettingsHaveNoField()
    {
        var files = await FilesAsOwner();
        var raw = new RawApiClient(files);
        var publicKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        using (var created = await raw.PostAsync("api/2.0/privacyroom/recoveryKey", new { publicKey }, TestContext.Current.CancellationToken))
        {
            ((int)created.StatusCode).Should().Be(403);
        }

        using var response = await raw.GetAsync("api/2.0/files/settings", TestContext.Current.CancellationToken);
        var settings = await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
        settings.TryGetProperty("extsDocument", out _).Should().BeTrue("the owner reads the settings");
        settings.TryGetProperty("recoveryKey", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("PUT", "api/2.0/files/access", "[]")]
    [InlineData("POST", "api/2.0/files/access/own", "{\"fileIds\":[]}")]
    public async Task TheBatchRoutes_Are403ForThePortalOwner(string method, string path, string body)
    {
        var files = await FilesAsOwner();
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        using var response = await files.SendAsync(request, TestContext.Current.CancellationToken);

        ((int)response.StatusCode).Should().Be(403);
    }
}
