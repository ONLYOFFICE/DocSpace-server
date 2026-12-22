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

namespace ASC.Web.Api.Billing.Tests.Tests.ServiceLimits;

/// <summary>
/// The lifecycle of the spending limits in the audit trail: a limit created, updated and deleted, personal limits set
/// for users and switched off all together each write their own event.
/// </summary>
public class ServiceLimitAuditTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    [Fact]
    public async Task CreateServiceLimit_Custom_RecordsACustomerServiceLimitCreatedEvent()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m);
        var user = await InviteMember(EmployeeType.User);

        // Act
        await _paymentApi.CreateServiceLimitAsync(
            new CreateServiceLimitRequestDto(ServiceLimitScope.Custom, userId: user.Id, amountValue: 1, period: ServiceLimitPeriod.Week),
            TestContext.Current.CancellationToken);

        // Assert
        (await PollAuditAsync(MessageAction.CustomerServiceLimitCreated)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task UpdateServiceLimit_OwnLimit_RecordsACustomerServiceLimitUpdatedEvent()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m);
        var user = await InviteMember(EmployeeType.User);
        var created = (await _paymentApi.CreateServiceLimitAsync(
            new CreateServiceLimitRequestDto(ServiceLimitScope.Custom, userId: user.Id, amountValue: 1, period: ServiceLimitPeriod.Week),
            TestContext.Current.CancellationToken)).Response;

        // Act
        await _paymentApi.UpdateServiceLimitAsync(new UpdateServiceLimitRequestDto(created.Id, amountValue: 2), TestContext.Current.CancellationToken);

        // Assert
        (await PollAuditAsync(MessageAction.CustomerServiceLimitUpdated)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task DeleteServiceLimit_OwnLimit_RecordsACustomerServiceLimitDeletedEvent()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m);
        var user = await InviteMember(EmployeeType.User);
        var created = (await _paymentApi.CreateServiceLimitAsync(
            new CreateServiceLimitRequestDto(ServiceLimitScope.Custom, userId: user.Id, amountValue: 1, period: ServiceLimitPeriod.Week),
            TestContext.Current.CancellationToken)).Response;

        // Act
        await _paymentApi.DeleteServiceLimitAsync(created.Id, TestContext.Current.CancellationToken);

        // Assert
        (await PollAuditAsync(MessageAction.CustomerServiceLimitDeleted)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task SetParticipantServiceLimits_Users_RecordsACustomerServiceLimitsSetEventNamingThem()
    {
        // Arrange
        Payments.Customer(Owner.Email).Balance(10m);
        var first = await InviteMember(EmployeeType.User);
        var second = await InviteMember(EmployeeType.User);

        // Act
        await _paymentApi.SetParticipantServiceLimitsAsync(
            new SetParticipantServiceLimitsRequestDto([first.Id, second.Id], amountValue: 2.5, period: ServiceLimitPeriod.Week),
            TestContext.Current.CancellationToken);

        // Assert
        (await PollAuditAsync(MessageAction.CustomerServiceLimitsSet, first.Id)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task DisableParticipantServiceLimits_LimitsSet_RecordsACustomerServiceLimitsDisabledEvent()
    {
        // Arrange: limits first, so there is something to switch off.
        Payments.Customer(Owner.Email).Balance(10m);
        var first = await InviteMember(EmployeeType.User);
        var second = await InviteMember(EmployeeType.User);
        await _paymentApi.SetParticipantServiceLimitsAsync(
            new SetParticipantServiceLimitsRequestDto([first.Id, second.Id], amountValue: 2.5, period: ServiceLimitPeriod.Week),
            TestContext.Current.CancellationToken);

        // Act
        await _paymentApi.DisableParticipantServiceLimitsAsync(TestContext.Current.CancellationToken);

        // Assert
        (await PollAuditAsync(MessageAction.CustomerServiceLimitsDisabled)).Should().NotBeEmpty();
    }
}
