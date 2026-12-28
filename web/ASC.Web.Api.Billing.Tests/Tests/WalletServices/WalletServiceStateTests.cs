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

namespace ASC.Web.Api.Billing.Tests.Tests.WalletServices;

/// <summary>
/// Switching a wallet service on for the portal (<c>POST payment/servicestate</c>).
/// </summary>
public class WalletServiceStateTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    // The switch takes every member of the service enum, the administrators plans included.
    [Theory]
    [InlineData(TenantWalletService.Admin)]
    [InlineData(TenantWalletService.AdminYear)]
    public async Task ChangeTenantWalletServiceState_AdministratorsPlan_IsStoredAsEnabled(TenantWalletService plan)
    {
        // Arrange
        Payments.Customer(Owner.Email);

        // Act
        var settings = (await _paymentApi.ChangeTenantWalletServiceStateAsync(
            new ChangeWalletServiceStateRequestDto(plan, true), TestContext.Current.CancellationToken)).Response;

        // Assert
        settings.EnabledServices.Select(service => (int)service).Should().Contain((int)plan);
    }

    // AI search cannot be switched on without AI tools, whose own switch sends the first event.
    [Fact]
    public async Task ChangeTenantWalletServiceState_AiSearch_TellsTheClientsOfThePortal()
    {
        // Arrange
        Payments.Customer(Owner.Email);
        await using var socket = await ConnectSocket(Owner);
        await socket.SubscribeAsync(false, TestContext.Current.CancellationToken, "quota");
        await SwitchAsync(TenantWalletService.AITools, true);
        await WaitForAiConfigEventsAsync(socket, 1);

        // Act & Assert
        await SwitchAsync(TenantWalletService.AISearch, true);
        await WaitForAiConfigEventsAsync(socket, 2);

        await SwitchAsync(TenantWalletService.AISearch, false);
        await WaitForAiConfigEventsAsync(socket, 3);
    }

    private Task SwitchAsync(TenantWalletService service, bool enabled)
    {
        return _paymentApi.ChangeTenantWalletServiceStateAsync(new ChangeWalletServiceStateRequestDto(service, enabled), TestContext.Current.CancellationToken);
    }

    private static Task WaitForAiConfigEventsAsync(PortalSocket socket, int count)
    {
        return socket.WaitForCountAsync("s:change-ai-config", _ => true, count, cancellationToken: TestContext.Current.CancellationToken);
    }
}
