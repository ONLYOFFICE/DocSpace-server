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

namespace ASC.Web.Api.Tests.Tests._04_Portal.Payments;

/// <summary>
/// GET /api/2.0/portal/payment/quota — the used values of the two member counters, which are also the numbers the
/// limit on new members is checked against. "manager" counts the members that are neither guests nor users (the
/// owner, portal and room administrators), "users" counts the guests; a disabled or deleted member is in neither.
/// Each value is read right after a member was saved, which is when the server has no list of the members at hand.
/// </summary>
[Trait("Category", "Portal")]
public class PaymentQuotaUsedCountsTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetQuotaPaymentInformation_MembersOfEveryType_AreCountedByTypeAndStatus()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        (await GetUsedAsync()).Should().Be((1, 0), "a new portal has its owner only");

        // Act, Assert: every type lands in its counter
        await InviteMember(EmployeeType.DocSpaceAdmin);
        (await GetUsedAsync()).Should().Be((2, 0));

        await InviteMember(EmployeeType.RoomAdmin);
        var disabledRoomAdmin = await InviteMember(EmployeeType.RoomAdmin);
        (await GetUsedAsync()).Should().Be((4, 0));

        var user = await InviteMember(EmployeeType.User);
        var disabledUser = await InviteMember(EmployeeType.User);
        (await GetUsedAsync()).Should().Be((4, 0), "a user is neither a manager nor a guest");

        await InviteMember(EmployeeType.Guest);
        var deletedGuest = await InviteMember(EmployeeType.Guest);
        (await GetUsedAsync()).Should().Be((4, 2));

        // a disabled member leaves its counter
        await _peopleClient.Authenticate(Owner);
        await _userStatusApi.UpdateUserStatusAsync(
            EmployeeStatus.Terminated, new UpdateMembersRequestDto([disabledRoomAdmin.Id, disabledUser.Id, deletedGuest.Id], false), ct);
        (await GetUsedAsync()).Should().Be((3, 1));

        // and a deleted one stays out
        await _peopleClient.Authenticate(Owner);
        await _profilesApi.DeleteMemberAsync(deletedGuest.Id.ToString(), ct);
        (await GetUsedAsync()).Should().Be((3, 1));

        // an enabled member is counted again
        await _peopleClient.Authenticate(Owner);
        await _userStatusApi.UpdateUserStatusAsync(
            EmployeeStatus.Active, new UpdateMembersRequestDto([disabledRoomAdmin.Id, disabledUser.Id], false), ct);
        (await GetUsedAsync()).Should().Be((4, 1));

        // a user made a room administrator moves into the managers
        await _peopleClient.Authenticate(Owner);
        await _userTypeApi.UpdateUserTypeAsync(EmployeeType.RoomAdmin, new UpdateMembersRequestDto([user.Id]), ct);
        (await GetUsedAsync()).Should().Be((5, 1));
    }

    private async Task<(int Managers, int Guests)> GetUsedAsync()
    {
        await _webApiClient.Authenticate(Owner);

        var features = (await _paymentApi.GetQuotaPaymentInformationAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Features;

        return (Used(features, "manager"), Used(features, "users"));
    }

    private static int Used(List<TenantQuotaFeatureDto> features, string id)
    {
        var feature = features.FirstOrDefault(f => f.Id == id);
        feature.Should().NotBeNull($"the owner is shown the \"{id}\" counter");

        return Convert.ToInt32(feature!.Used.Value);
    }
}
