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

namespace ASC.Web.Api.Tests.Tests._05_Security.Smtp;

/// <summary>
/// What the saved SMTP settings keep and give back: the password is never returned, a missing port is stored as 25,
/// and the credentials and <c>useNtlm</c> are stored only while authentication is on.
/// </summary>
[Trait("Category", "Security")]
public class SmtpStoredSettingsTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task SaveSmtpSettings_WithPassword_NeverReturnsThePassword()
    {
        await _webApiClient.Authenticate(Owner);

        var saved = await _smtpSettingsApi.SaveSmtpSettingsAsync(SmtpSettingsTestData.CreateValid(), TestContext.Current.CancellationToken);
        var read = await _smtpSettingsApi.GetSmtpSettingsAsync(TestContext.Current.CancellationToken);

        saved.Response.CredentialsUserPassword.Should().BeNullOrEmpty();
        read.Response.CredentialsUserPassword.Should().BeNullOrEmpty();
        read.Response.CredentialsUserName.Should().Be("notify@example.com");
    }

    /// <summary>
    /// A caller without EditPortalSettings learns nothing and changes nothing: both of its calls are refused and the
    /// owner's settings read back exactly as saved. Every field of the refused save differs from the saved one, so a
    /// partial change shows. The stored password has no oracle (the read returns it empty by contract), so it is not
    /// proved unchanged.
    /// </summary>
    [Theory]
    [InlineData(EmployeeType.RoomAdmin)]
    [InlineData(EmployeeType.User)]
    public async Task SmtpSettings_MemberWithoutThePermission_IsRefusedAndTheOwnersSettingsStay(EmployeeType employeeType)
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        var saved = SmtpSettingsTestData.CreateValid(
            host: "smtp.saved.invalid", port: 587, senderAddress: "saved@example.com", senderDisplayName: "Saved",
            credentialsUserName: "saved-user", credentialsUserPassword: "Sx-saved-secret", enableSsl: true);
        await _smtpSettingsApi.SaveSmtpSettingsAsync(saved, TestContext.Current.CancellationToken);
        var before = (await _smtpSettingsApi.GetSmtpSettingsAsync(TestContext.Current.CancellationToken)).Response;
        before.Host.Should().Be("smtp.saved.invalid", "the owner reads what was saved");

        var member = await InviteContact(employeeType);
        await _webApiClient.Authenticate(member);

        // Act
        var read = await Assert.ThrowsAsync<ApiException>(
            async () => await _smtpSettingsApi.GetSmtpSettingsAsync(TestContext.Current.CancellationToken));
        var write = await Assert.ThrowsAsync<ApiException>(
            async () => await _smtpSettingsApi.SaveSmtpSettingsAsync(
                SmtpSettingsTestData.CreateValid(
                    host: "smtp.refused.invalid", port: 2525, senderAddress: "refused@example.com", senderDisplayName: "Refused",
                    credentialsUserName: "refused-user", credentialsUserPassword: "Sx-refused-secret", enableSsl: false),
                TestContext.Current.CancellationToken));

        // Assert
        read.ErrorCode.Should().Be(403);
        write.ErrorCode.Should().Be(403);
        foreach (var body in new[] { read.ErrorContent!.ToString(), write.ErrorContent!.ToString() })
        {
            body.Should().NotContain("smtp.saved").And.NotContain("saved-user").And.NotContain("Sx-").And.NotContain("smtp.refused");
        }

        await _webApiClient.Authenticate(Owner);
        var after = (await _smtpSettingsApi.GetSmtpSettingsAsync(TestContext.Current.CancellationToken)).Response;
        after.Should().BeEquivalentTo(before);
        after.CredentialsUserPassword.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task SaveSmtpSettings_NoPort_StoresPort25()
    {
        await _webApiClient.Authenticate(Owner);

        var dto = SmtpSettingsTestData.CreateValid();
        dto.Port = null;

        await _smtpSettingsApi.SaveSmtpSettingsAsync(dto, TestContext.Current.CancellationToken);
        var read = await _smtpSettingsApi.GetSmtpSettingsAsync(TestContext.Current.CancellationToken);

        read.Response.Port.Should().Be(25);
    }

    [Fact]
    public async Task SaveSmtpSettings_AuthenticationOff_DropsTheCredentials()
    {
        await _webApiClient.Authenticate(Owner);

        await _smtpSettingsApi.SaveSmtpSettingsAsync(SmtpSettingsTestData.CreateValid(enableAuth: false), TestContext.Current.CancellationToken);
        var read = await _smtpSettingsApi.GetSmtpSettingsAsync(TestContext.Current.CancellationToken);

        read.Response.EnableAuth.Should().BeFalse();
        read.Response.CredentialsUserName.Should().BeNullOrEmpty();
    }

    /// <summary>
    /// Bug 86008: the save left <c>useNtlm</c> out of the stored settings, so the answer and the next read
    /// always said <c>false</c> and the portal never signed in with NTLM. The flag is now stored with the
    /// credentials and comes back as it was sent.
    /// </summary>
    [Theory]
    [Trait("Bug", "86008")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveSmtpSettings_UseNtlmWithAuthentication_StoresTheFlag(bool useNtlm)
    {
        await _webApiClient.Authenticate(Owner);

        var saved = await _smtpSettingsApi.SaveSmtpSettingsAsync(SmtpSettingsTestData.CreateValid(useNtlm: useNtlm), TestContext.Current.CancellationToken);
        var read = await _smtpSettingsApi.GetSmtpSettingsAsync(TestContext.Current.CancellationToken);

        saved.Response.UseNtlm.Should().Be(useNtlm);
        read.Response.UseNtlm.Should().Be(useNtlm);
    }

    [Fact]
    public async Task SaveSmtpSettings_UseNtlmWithAuthenticationOff_StoresFalse()
    {
        await _webApiClient.Authenticate(Owner);

        var saved = await _smtpSettingsApi.SaveSmtpSettingsAsync(SmtpSettingsTestData.CreateValid(enableAuth: false, useNtlm: true), TestContext.Current.CancellationToken);
        var read = await _smtpSettingsApi.GetSmtpSettingsAsync(TestContext.Current.CancellationToken);

        saved.Response.UseNtlm.Should().BeFalse();
        read.Response.UseNtlm.Should().BeFalse();
    }
}
