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

namespace ASC.Web.Api.Tests.Tests._06_ApiKeys;

/// <summary>
/// Creating, updating and deleting an API key is written to the audit trail with the key id as its target
/// (<c>ApiKeyCreated</c>, <c>ApiKeyUpdated</c>, <c>ApiKeyDeleted</c>). The keys are on the People service, the audit
/// trail on Web.Api, so the owner is signed in on both clients.
/// </summary>
[Trait("Category", "ApiKeys")]
public class ApiKeyAuditTests(
    AspireAppFixture fixture)
    : ApiKeysTestBase(fixture)
{
    [Fact]
    public async Task CreateApiKey_Created_RecordsApiKeyCreatedWithTheKeyId()
    {
        // Arrange
        await AuthenticateOwnerOnBothAsync();

        // Act
        var key = await _apiKeysApi.CreateApiKeyAsync(new CreateApiKeyRequestDto("Autotest audit create"), TestContext.Current.CancellationToken);

        // Assert
        (await _02_Settings.SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.ApiKeyCreated, key.Response.Id.ToString())).Should().NotBeEmpty();
    }

    [Fact]
    public async Task UpdateApiKey_Updated_RecordsApiKeyUpdatedWithTheKeyId()
    {
        // Arrange
        await AuthenticateOwnerOnBothAsync();
        var key = await _apiKeysApi.CreateApiKeyAsync(new CreateApiKeyRequestDto("Autotest audit update"), TestContext.Current.CancellationToken);

        // Act
        await _apiKeysApi.UpdateApiKeyAsync(
            key.Response.Id, new UpdateApiKeyRequest(name: "Autotest audit update 2"), TestContext.Current.CancellationToken);

        // Assert
        (await _02_Settings.SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.ApiKeyUpdated, key.Response.Id.ToString())).Should().NotBeEmpty();
    }

    [Fact]
    public async Task DeleteApiKey_Deleted_RecordsApiKeyDeletedWithTheKeyId()
    {
        // Arrange
        await AuthenticateOwnerOnBothAsync();
        var key = await _apiKeysApi.CreateApiKeyAsync(new CreateApiKeyRequestDto("Autotest audit delete"), TestContext.Current.CancellationToken);

        // Act
        await _apiKeysApi.DeleteApiKeyAsync(key.Response.Id, TestContext.Current.CancellationToken);

        // Assert
        (await _02_Settings.SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.ApiKeyDeleted, key.Response.Id.ToString())).Should().NotBeEmpty();
    }

    private async Task AuthenticateOwnerOnBothAsync()
    {
        await _peopleClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
    }
}
