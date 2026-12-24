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

namespace ASC.Web.Api.Billing.Tests.Tests.Rebranding;

/// <summary>
/// The logo saves past their plan gate: the portal pays for the "admin" plan, whose quota includes the customization
/// option, so the calls store the logos they are sent.
/// </summary>
/// <remarks>
/// The <c>integration-test</c> stack gives every portal the free plan, which has no customization option, so there the
/// saves stop at 402 before they store anything.
/// </remarks>
public abstract class WhiteLabelLogosTestBase(AspireAppFixture fixture) : BaseTest(fixture)
{
    /// <summary>A 1x1 transparent PNG.</summary>
    protected const string PngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    protected const string PngImage = "data:image/png;base64," + PngBase64;

    protected RebrandingApi Rebranding => field ??= new RebrandingApi(
        _webApiClient,
        new Configuration { BasePath = _webApiClient.BaseAddress!.ToString().TrimEnd('/') });

    /// <summary>Puts the portal on the paid "admin" plan, whose quota has the customization option.</summary>
    protected async Task PayForCustomizationAsync()
    {
        Payments.Paid(Plans.AdminProductId, quantity: 1, DateTime.UtcNow.Date.AddYears(1), Owner.Email).Customer(Owner.Email);

        (await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken)).Response.State.Should().Be(TariffState.Paid);
    }

    /// <summary>Whether each logo slot still holds the built-in image, by slot name.</summary>
    protected async Task<Dictionary<string, bool>> GetIsDefaultBySlotAsync()
    {
        return (await Rebranding.GetIsDefaultWhiteLabelLogosAsync(cancellationToken: TestContext.Current.CancellationToken))
            .Response.ToDictionary(r => r.Name, r => r.Default);
    }
}
