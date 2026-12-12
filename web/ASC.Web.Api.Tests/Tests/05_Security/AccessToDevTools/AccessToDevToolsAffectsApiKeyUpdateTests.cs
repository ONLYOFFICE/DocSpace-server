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
namespace ASC.Web.Api.Tests.Tests._05_Security.AccessToDevTools;

[Trait("Category", "Security")]
public class AccessToDevToolsAffectsApiKeyUpdateTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const string KeyName = "Autotest Limited Update Key";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DocSpace.API.SDK.Api.ApiKeys.ApiKeysApi CreateApiKeysApi()
    {
        return new(_peopleClient, new Configuration { BasePath = _peopleClient.BaseAddress!.ToString().TrimEnd('/') });
    }

    private async Task SetLimitedAccessForUsersAsync(bool limitedAccessForUsers)
    {
        await _webApiClient.Authenticate(Owner);
        await _securityAccessToDevToolsApi.SetTenantDevToolsAccessSettingsAsync(
            new TenantDevToolsAccessSettingsRequestDto(limitedAccessForUsers), Ct);
    }

    private async Task<(User Member, Guid KeyId)> CreateKeyBeforeTheLimitAsync(EmployeeType memberType)
    {
        await SetLimitedAccessForUsersAsync(false);
        var member = await InviteContact(memberType);
        await _peopleClient.Authenticate(member);
        var created = await CreateApiKeysApi().CreateApiKeyAsync(new CreateApiKeyRequestDto(KeyName, ["files:read"]), Ct);
        await SetLimitedAccessForUsersAsync(true);

        return (member, created.Response.Id);
    }

    public static TheoryData<EmployeeType, string> MemberChanges => new()
    {
        { EmployeeType.RoomAdmin, "rename" },
        { EmployeeType.RoomAdmin, "rescope" },
        { EmployeeType.RoomAdmin, "switchOff" },
        { EmployeeType.User, "rename" },
        { EmployeeType.User, "rescope" },
        { EmployeeType.User, "switchOff" }
    };

    [Theory]
    [MemberData(nameof(MemberChanges))]
    public async Task UpdateApiKey_OwnKeyWhileLimited_ForbiddenAndKeyUnchangedButDeletable(EmployeeType memberType, string change)
    {
        // Arrange
        var (member, keyId) = await CreateKeyBeforeTheLimitAsync(memberType);
        await _peopleClient.Authenticate(member);
        var apiKeysApi = CreateApiKeysApi();
        var request = change switch
        {
            "rename" => new UpdateApiKeyRequest(name: "Autotest Widened Key"),
            "rescope" => new UpdateApiKeyRequest(permissions: ["*"]),
            _ => new UpdateApiKeyRequest(isActive: false)
        };

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await apiKeysApi.UpdateApiKeyAsync(keyId, request, Ct));
        var key = (await apiKeysApi.GetApiKeysAsync(Ct)).Response.Single(k => k.Id == keyId);
        var deleted = await apiKeysApi.DeleteApiKeyWithHttpInfoAsync(keyId, Ct);
        var keysAfterDelete = (await apiKeysApi.GetApiKeysAsync(Ct)).Response;

        // Assert
        exception.ErrorCode.Should().Be(403);
        exception.ErrorContent!.ToString().Should().Contain("Access denied");
        key.Name.Should().Be(KeyName);
        key.Permissions.Should().Equal("files:read");
        key.IsActive.Should().BeTrue();
        deleted.StatusCode.Should().Be(HttpStatusCode.OK);
        keysAfterDelete.Should().NotContain(k => k.Id == keyId);
    }

    [Fact]
    public async Task UpdateApiKey_DocSpaceAdminSwitchesOffAUsersKeyWhileLimited_KeyOff()
    {
        // Arrange
        var (_, keyId) = await CreateKeyBeforeTheLimitAsync(EmployeeType.User);
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _peopleClient.Authenticate(admin);
        var apiKeysApi = CreateApiKeysApi();

        // Act
        var result = await apiKeysApi.UpdateApiKeyWithHttpInfoAsync(keyId, new UpdateApiKeyRequest(isActive: false), Ct);
        var key = (await apiKeysApi.GetApiKeysAsync(Ct)).Response.Single(k => k.Id == keyId);

        // Assert
        result.StatusCode.Should().Be(HttpStatusCode.OK);
        key.IsActive.Should().BeFalse();
    }
}
