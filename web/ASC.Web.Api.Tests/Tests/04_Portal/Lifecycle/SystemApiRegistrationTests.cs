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
/// POST apisystem/portal/register on a server installation: the answer of a registration, the name it keeps or
/// generates, and the refusals of the body. Every registration here creates a portal of its own; the suite's
/// owner address is the installation's test address, so neither the throttling nor reCAPTCHA applies.
/// </summary>
[Trait("Category", "Portal")]
public class SystemApiRegistrationTests(AspireAppFixture fixture) : PortalLifecycleTestBase(fixture)
{
    private static TenantModel Registration(string? portalName, string? password = null, string firstName = "Portal", string lastName = "Owner")
    {
        return new TenantModel
        {
            PortalName = portalName!,
            FirstName = firstName,
            LastName = lastName,
            Email = Initializer.OwnerEmail,
            Password = password ?? Initializer.OwnerPassword,
            Language = "en-US",
            TimeZoneName = "UTC",
            SkipWelcome = true
        };
    }

    private Task<PortalRegistrationResponseDto> RegisterAsync(TenantModel registration)
    {
        return ApiSystemAsync(api => api.RegisterAsync(registration, TestContext.Current.CancellationToken));
    }

    private Task<JsonElement> RefusedRegistrationAsync(TenantModel registration)
    {
        return ApiSystemRefusalAsync(HttpStatusCode.BadRequest, api => api.RegisterAsync(registration, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Register_RequestedName_ReturnsTheTenantUnderThatName()
    {
        var portalName = FreePortalName();

        var answer = await RegisterAsync(Registration(portalName));

        answer.Reference.Should().NotBeNullOrEmpty();

        var tenant = answer.Tenant;
        tenant.TenantId.Should().BePositive();
        tenant.PortalName.Should().Be(portalName, "a server installation keeps the requested name");
        tenant.Domain.Should().StartWith(portalName);
        tenant.Status.Should().Be("Active");
        tenant.OwnerId.Should().NotBeEmpty();
        tenant.Language.Should().Be("en-US");
    }

    [Fact]
    public async Task Register_SkipWelcome_ReturnsTheWelcomeAddressSeparately()
    {
        var answer = await RegisterAsync(Registration(FreePortalName()));

        answer.ReferenceWelcome.Should().NotBeNullOrEmpty("a skipped welcome is handed back to the caller");
    }

    [Fact]
    public async Task Register_NoName_GeneratesOneWithThePrefixAndSixCharacters()
    {
        var answer = await RegisterAsync(Registration(null));

        answer.Tenant.PortalName.Should().MatchRegex("^docspace-[a-z0-9]{6}$");
    }

    [Fact]
    public async Task Register_WeakPassword_ReturnsPasswordPolicyError()
    {
        var body = await RefusedRegistrationAsync(Registration(FreePortalName(), password: "1"));

        body.GetProperty("error").GetString().Should().Be("passPolicyError");
    }

    [Fact]
    public async Task Register_EmptyNames_ReturnsNameIsRequired()
    {
        var body = await RefusedRegistrationAsync(Registration(FreePortalName(), firstName: "", lastName: ""));

        body.GetProperty("message").GetString().Should().Be("name is required");
    }

    [Fact]
    public async Task Register_InvalidName_ReturnsNameIsIncorrect()
    {
        var body = await RefusedRegistrationAsync(Registration(FreePortalName(), firstName: "<script>", lastName: "!!!"));

        body.GetProperty("message").GetString().Should().Be("name is incorrect");
    }

    [Fact]
    public async Task Register_TakenName_ReturnsPortalNameExist()
    {
        // A server installation checks the requested name before it creates the tenant and refuses a taken one with
        // the 400 of validateportalname; before that check the insert failed on the unique alias with a 500. A name
        // taken between the check and the insert is a race the stand cannot produce: that decision has a unit test.
        var body = await RefusedRegistrationAsync(Registration(Clients.PortalName));

        body.GetProperty("error").GetString().Should().Be("portalNameExist");
        body.GetProperty("message").GetString().Should().Be("Portal already exists");
    }
}
