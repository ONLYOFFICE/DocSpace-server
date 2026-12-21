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
/// Saving and restoring the white-label wordmark or logos writes the same audit action each time, so a restore adds a
/// second event. The events reach the trail after the request returned, so the count is polled.
/// </summary>
public class WhiteLabelAuditTests(AspireAppFixture fixture) : WhiteLabelLogosTestBase(fixture)
{
    [Fact]
    public async Task RestoreWhiteLabelLogoText_AfterSave_RecordsASecondLogoTextUpdatedEvent()
    {
        // Arrange
        await PayForCustomizationAsync();
        await Rebranding.SaveWhiteLabelLogoTextAsync(
            whiteLabelRequestDto: new WhiteLabelRequestDto(logoText: "Autotest Brand"), cancellationToken: TestContext.Current.CancellationToken);
        (await RecordedAsync(MessageAction.WhiteLabelSettingsLogoTextUpdated, 1)).Should().Be(1, "the save is recorded");

        // Act
        await Rebranding.RestoreWhiteLabelLogoTextAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        (await Rebranding.GetIsDefaultWhiteLabelLogoTextAsync(cancellationToken: TestContext.Current.CancellationToken)).Response.Default.Should().BeTrue();
        (await RecordedAsync(MessageAction.WhiteLabelSettingsLogoTextUpdated, 2)).Should().Be(2, "the restore is recorded as well");
    }

    [Fact]
    public async Task RestoreWhiteLabelLogos_AfterSave_RecordsASecondLogosUpdatedEvent()
    {
        // Arrange
        await PayForCustomizationAsync();
        await Rebranding.SaveWhiteLabelSettingsAsync(
            whiteLabelRequestDto: new WhiteLabelRequestDto(logo: [new ItemKeyValuePairStringLogoRequestDto("1", new LogoRequestDto(light: PngImage, dark: ""))]),
            cancellationToken: TestContext.Current.CancellationToken);
        (await RecordedAsync(MessageAction.WhiteLabelSettingsLogosUpdated, 1)).Should().Be(1, "the save is recorded");

        // Act
        await Rebranding.RestoreWhiteLabelLogosAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        (await GetIsDefaultBySlotAsync())["LightSmall"].Should().BeTrue();
        (await RecordedAsync(MessageAction.WhiteLabelSettingsLogosUpdated, 2)).Should().Be(2, "the restore is recorded as well");
    }

    /// <summary>The number of audit events with <paramref name="action"/>, polled until it reaches <paramref name="expected"/> or 30 s pass.</summary>
    private async Task<int> RecordedAsync(MessageAction action, int expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var count = ((await _auditTrailDataApi.GetAuditEventsByFilterAsync(action: action, count: 100, cancellationToken: TestContext.Current.CancellationToken)).Response ?? [])
                .Count(e => e.ActionId == action);

            if (count >= expected || DateTime.UtcNow >= deadline)
            {
                return count;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }
}
