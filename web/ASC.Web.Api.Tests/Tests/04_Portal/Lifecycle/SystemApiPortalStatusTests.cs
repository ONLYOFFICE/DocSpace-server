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
/// The server-only methods of the system API on this test's own portal: PUT portal/status, GET portal/get and
/// DELETE portal/remove, signed in as the portal's owner. Nothing here touches another portal than the ones the
/// test registers itself.
/// </summary>
[Trait("Category", "Portal")]
public class SystemApiPortalStatusTests(AspireAppFixture fixture) : PortalLifecycleTestBase(fixture)
{
    private Task<HttpStatusCode> PortalInformationStatusAsync(HttpStatusCode expected)
    {
        return PollAsync(() => _portalSettingsApi.GetPortalInformationAsync(TestContext.Current.CancellationToken), expected);
    }

    private async Task<string> ChangeStatusAsync(TenantStatus status)
    {
        var answer = await ApiSystemAsync(api => api.ChangeStatusAsync(new TenantModel(tenantId: TenantId, status: status), TestContext.Current.CancellationToken), signedIn: true);

        return answer.Tenant.Status;
    }

    private async Task<List<TenantResponseDto>> GetPortalsAsync(int tenantId, bool? statistics = null)
    {
        var answer = await ApiSystemAsync(api => api.GetPortalsAsync(tenantId: tenantId, statistics: statistics, cancellationToken: TestContext.Current.CancellationToken), signedIn: true);

        return answer.Tenants;
    }

    private Task<PortalRemovalResponseDto> RemoveAsync(int tenantId)
    {
        return ApiSystemAsync(api => api.RemoveAsync(tenantId: tenantId, cancellationToken: TestContext.Current.CancellationToken), signedIn: true);
    }

    [Fact]
    public async Task ChangeStatus_Suspended_StopsThePortal_AndActiveBringsItBack()
    {
        (await ChangeStatusAsync(TenantStatus.Suspended)).Should().Be("Suspended");

        (await PortalInformationStatusAsync(HttpStatusCode.NotFound)).Should().Be(HttpStatusCode.NotFound, "a suspended portal answers 404 to getPortalInformation");

        (await PollAsync(() => _commonSettingsApi.GetPortalColorThemeAsync(TestContext.Current.CancellationToken), HttpStatusCode.OK))
            .Should().Be(HttpStatusCode.OK, "the colour theme is allowed while suspended");

        (await ChangeStatusAsync(TenantStatus.Active)).Should().Be("Active");

        (await PortalInformationStatusAsync(HttpStatusCode.OK)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ChangeStatus_AnyOtherValue_IsSavedAsSuspended()
    {
        (await ChangeStatusAsync(TenantStatus.Blocked)).Should().Be("Suspended", "the method switches Active and Suspended only");

        await ChangeStatusAsync(TenantStatus.Active);
    }

    [Fact]
    public async Task ChangeStatus_NoPortal_ReturnsPortalNameEmpty()
    {
        var body = await ApiSystemRefusalAsync(HttpStatusCode.BadRequest,
            api => api.ChangeStatusAsync(new TenantModel(status: TenantStatus.Suspended), TestContext.Current.CancellationToken), signedIn: true);

        body.GetProperty("error").GetString().Should().Be("portalNameEmpty");
    }

    [Fact]
    public async Task GetPortals_WithStatistics_ListsTheActivePortalWithOwnerAndWizard()
    {
        var tenant = (await GetPortalsAsync(TenantId, statistics: true)).Should().ContainSingle().Subject;

        tenant.TenantId.Should().Be(TenantId);
        tenant.Owner.Id.Should().Be(Owner.Id);
        tenant.Owner.Email.Should().Be(Owner.Email);
        tenant.QuotaUsage.Should().NotBeNull();
        tenant.WizardSettings.Completed.Should().BeTrue();
    }

    [Fact]
    public async Task GetPortals_SuspendedPortal_IsNotListed()
    {
        await ChangeStatusAsync(TenantStatus.Suspended);

        (await GetPortalsAsync(TenantId)).Should().NotContain(t => t.TenantId == TenantId, "only active portals are listed");

        await ChangeStatusAsync(TenantStatus.Active);
    }

    [Fact]
    public async Task Remove_NoPortal_ReturnsPortalNameEmpty()
    {
        var body = await ApiSystemRefusalAsync(HttpStatusCode.BadRequest,
            api => api.RemoveAsync(cancellationToken: TestContext.Current.CancellationToken), signedIn: true);

        body.GetProperty("error").GetString().Should().Be("portalNameEmpty");
    }

    [Fact]
    public async Task Remove_UnknownPortal_ReturnsPortalNameNotFound()
    {
        var body = await ApiSystemRefusalAsync(HttpStatusCode.BadRequest,
            api => api.RemoveAsync(tenantId: 2000000000, cancellationToken: TestContext.Current.CancellationToken), signedIn: true);

        body.GetProperty("error").GetString().Should().Be("portalNameNotFound");
    }

    [Fact]
    public async Task Remove_PortalWithCompletedWizard_OnlySendsTheInstructions()
    {
        (await RemoveAsync(TenantId)).Removed.Should().BeFalse("the owner has to confirm the removal through the mailed link");

        (await PortalInformationStatusAsync(HttpStatusCode.OK)).Should().Be(HttpStatusCode.OK, "the portal is still there");
    }

    [Fact]
    public async Task Remove_PortalWithPendingWizard_IsRemovedAtOnce()
    {
        using var wizardPortal = await Fixture.CreatePortalAsync(model => model.Password = null!, TestContext.Current.CancellationToken);

        (await RemoveAsync(wizardPortal.TenantId)).Removed.Should().BeTrue("a portal whose wizard was never completed goes without confirmation");

        // Not through Web.Api: a server installation answers an unknown address as its default portal.
        (await GetPortalsAsync(wizardPortal.TenantId)).Should().NotContain(t => t.TenantId == wizardPortal.TenantId, "the removed portal is no longer active");
    }
}
