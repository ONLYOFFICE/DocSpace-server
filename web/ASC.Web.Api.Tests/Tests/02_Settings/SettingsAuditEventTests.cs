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

namespace ASC.Web.Api.Tests.Tests._02_Settings;

/// <summary>
/// A change of a portal setting is written to the audit trail with its own <see cref="MessageAction"/>. One case per
/// action that no other suite of its feature checks, ported from the "... records an X audit event" tests of the TS
/// suite. The events are written by Web.Studio's consumer after the request returned, so they are polled
/// (<see cref="SettingsAudit"/>). Cookie, default start page, DNS and trusted mail domain settings are checked in
/// their own feature folders.
/// </summary>
[Trait("Category", "Settings")]
public class SettingsAuditEventTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task SavePortalColorTheme_SelectBuiltIn_RecordsColorThemeChanged()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act: a fresh portal has built-in theme 1 selected
        var saved = await _commonSettingsApi.SavePortalColorThemeAsync(
            new CustomColorThemesSettingsRequestDto(selected: 2), TestContext.Current.CancellationToken);

        // Assert
        saved.Response.Selected.Should().Be(2);
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.ColorThemeChanged)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task SaveGreetingSettings_Saved_RecordsGreetingSettingsUpdated()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        await _greetingSettingsApi.SaveGreetingSettingsAsync(
            new GreetingSettingsRequestDto($"Autotest greeting {Guid.NewGuid():N}"[..24]), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.GreetingSettingsUpdated)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task UpdateIpRestrictionsSettings_Saved_RecordsIpRestrictionsSettingsUpdated()
    {
        // Arrange: the save repeats the current value (disabled), because turning the restrictions on would lock the caller out
        await _webApiClient.Authenticate(Owner);

        // Act
        await _ipRestrictionsApi.UpdateIpRestrictionsSettingsAsync(
            new IpRestrictionsDto([], false), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.IPRestrictionsSettingsUpdated)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task UpdateLoginSettings_Saved_RecordsLoginSettingsUpdated()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        await _loginSettingsApi.UpdateLoginSettingsAsync(
            new LoginSettingsRequestDto(attemptCount: 3, blockTime: 15, checkPeriod: 60), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.LoginSettingsUpdated)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task EnableAdminMessageSettings_Toggled_RecordsAdministratorMessageSettingsUpdated()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        await _messagesApi.EnableAdminMessageSettingsAsync(
            new TurnOnAdminMessageSettingsRequestDto(true), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.AdministratorMessageSettingsUpdated)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task SendAdminMail_Sent_RecordsContactAdminMailSent()
    {
        // Arrange: the endpoint is served only while the administrator-message feature is on
        await _webApiClient.Authenticate(Owner);
        await _messagesApi.EnableAdminMessageSettingsAsync(
            new TurnOnAdminMessageSettingsRequestDto(true), TestContext.Current.CancellationToken);

        // Act
        var sent = await _messagesApi.SendAdminMailAsync(
            new AdminMessageSettingsRequestDto(message: "Autotest admin message", email: "autotest@example.com"), TestContext.Current.CancellationToken);

        // Assert
        sent.StatusCode.Should().Be(200);
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.ContactAdminMailSent)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task SaveAuthKeys_Saved_RecordsAuthorizationKeysSetting()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        await _settingsAuthorizationApi.SaveAuthKeysAsync(
            Authorization.AuthorizationTestData.CreateS3AuthService(), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.AuthorizationKeysSetting)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task SaveRoomQuotaSettings_Enabled_RecordsQuotaPerRoomChanged()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        await _settingsQuotaApi.SaveRoomQuotaSettingsAsync(
            new QuotaSettingsRequestDto(true, new QuotaSettingsRequestDtoDefaultQuota(1073741824)), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.QuotaPerRoomChanged)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task SaveAiAgentQuotaSettings_Enabled_RecordsQuotaPerAiAgentChanged()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        await _settingsQuotaApi.SaveAiAgentQuotaSettingsAsync(
            new QuotaSettingsRequestDto(true, new QuotaSettingsRequestDtoDefaultQuota(1073741824)), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.QuotaPerAiAgentChanged)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task SetTenantDevToolsAccessSettings_Changed_RecordsDevToolsAccessSettingsChanged()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        await _securityAccessToDevToolsApi.SetTenantDevToolsAccessSettingsAsync(
            new TenantDevToolsAccessSettingsRequestDto(limitedAccessForUsers: true), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.DevToolsAccessSettingsChanged)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task SendSuspendInstructions_Sent_RecordsOwnerSentPortalDeactivationInstructions()
    {
        // Arrange: the call only e-mails the owner, the portal is not deactivated
        await _webApiClient.Authenticate(Owner);

        // Act
        await _portalSettingsApi.SendSuspendInstructionsAsync(TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.OwnerSentPortalDeactivationInstructions)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task CreateWebhook_Created_RecordsWebhookCreatedWithItsId()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        var created = await _webhooksApi.CreateWebhookAsync(Webhooks.WebhooksTestData.CreateAcceptedWebhookDto(), TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.WebhookCreated, created.Response.Id.ToString(CultureInfo.InvariantCulture)))
            .Should().NotBeEmpty();
    }

    [Fact]
    public async Task UpdateWebhook_Updated_RecordsWebhookUpdatedWithItsId()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        var dto = Webhooks.WebhooksTestData.CreateAcceptedWebhookDto();
        var created = await _webhooksApi.CreateWebhookAsync(dto, TestContext.Current.CancellationToken);

        // Act
        await _webhooksApi.UpdateWebhookAsync(
            new UpdateWebhooksConfigRequestDto(created.Response.Id) { Name = dto.Name, Uri = dto.Uri, SecretKey = dto.SecretKey, Enabled = false },
            TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.WebhookUpdated, created.Response.Id.ToString(CultureInfo.InvariantCulture)))
            .Should().NotBeEmpty();
    }

    [Fact]
    public async Task RemoveWebhook_Removed_RecordsWebhookDeletedWithItsId()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        var created = await _webhooksApi.CreateWebhookAsync(Webhooks.WebhooksTestData.CreateAcceptedWebhookDto(), TestContext.Current.CancellationToken);

        // Act
        await _webhooksApi.RemoveWebhookAsync(created.Response.Id, TestContext.Current.CancellationToken);

        // Assert
        (await SettingsAudit.PollAsync(_auditTrailDataApi, MessageAction.WebhookDeleted, created.Response.Id.ToString(CultureInfo.InvariantCulture)))
            .Should().NotBeEmpty();
    }
}
