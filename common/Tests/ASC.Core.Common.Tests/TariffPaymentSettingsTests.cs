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

namespace ASC.Core.Common.Tests;

/// <summary>
/// <c>TariffPaymentSettings</c>: the values of <c>core:payment</c> the tariff calculation uses, for a key that is
/// missing, unreadable or out of its bounds. Each case gives the documented value and, except for a missing key, one
/// warning; none of them stops the settings from being created, nor the billing client from being registered, which
/// binds the connection settings of the same section.
/// </summary>
public class TariffPaymentSettingsTests
{
    public static TheoryData<string?, int, bool> Delays => new()
    {
        { null, 0, false },
        { "", 0, false },
        { "15", 15, false },
        { "0", 0, false },
        { "3650", TariffService.MaxDelayedPaymentMethodGraceDays, false },
        { "soon", 0, true },
        { "1.5", 0, true },
        // a negative delay is kept, as it was before the value had bounds
        { "-1", -1, false },
        { "-3650", -TariffService.MaxDelayedPaymentMethodGraceDays, false },
        { "-3651", -TariffService.MaxDelayedPaymentMethodGraceDays, true },
        { "3651", TariffService.MaxDelayedPaymentMethodGraceDays, true },
        { "99999999999", 0, true }
    };

    [Theory]
    [MemberData(nameof(Delays))]
    public void Delay_IsTheConfiguredDaysWithinTheBounds(string? configured, int expected, bool warned)
    {
        var logger = new RecordingLogger<TariffPaymentSettings>();

        var settings = new TariffPaymentSettings(Configuration(TariffPaymentSettings.DelayKey, configured), logger);

        settings.Delay.Should().Be(expected);
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    public static TheoryData<string?, bool, bool> TrialFlags => new()
    {
        { null, false, false },
        { "", false, false },
        { "true", true, false },
        { "True", true, false },
        { "false", false, false },
        { "1", true, false },
        { "enabled", false, true }
    };

    [Theory]
    [MemberData(nameof(TrialFlags))]
    public void TrialEnabled_IsTheConfiguredFlag(string? configured, bool expected, bool warned)
    {
        var logger = new RecordingLogger<TariffPaymentSettings>();

        var settings = new TariffPaymentSettings(Configuration(TariffPaymentSettings.TrialEnabledKey, configured), logger);

        settings.TrialEnabled.Should().Be(expected);
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    public static TheoryData<string?, int?, bool> DefaultQuotas => new()
    {
        { null, null, false },
        { "", null, false },
        { "-3", -3, false },
        { "0", 0, false },
        { "7", 7, false },
        { "2147483647", int.MaxValue, false },
        { "-2147483648", null, false },
        { "startup", null, true },
        { "99999999999", null, true }
    };

    [Theory]
    [MemberData(nameof(DefaultQuotas))]
    public void DefaultQuota_IsTheConfiguredIdOrNone(string? configured, int? expected, bool warned)
    {
        var logger = new RecordingLogger<TariffPaymentSettings>();

        var settings = new TariffPaymentSettings(Configuration(TariffPaymentSettings.DefaultQuotaKey, configured), logger);

        settings.DefaultQuota.Should().Be(expected);
        logger.Warnings.Should().HaveCount(warned ? 1 : 0);
    }

    [Fact]
    public void Settings_EveryValueUnreadable_AreStillCreatedWithTheDefaults()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [TariffPaymentSettings.DelayKey] = "two weeks",
                [TariffPaymentSettings.TrialEnabledKey] = "maybe",
                [TariffPaymentSettings.DefaultQuotaKey] = "the first one"
            })
            .Build();

        var settings = new TariffPaymentSettings(configuration, new RecordingLogger<TariffPaymentSettings>());

        settings.Delay.Should().Be(0);
        settings.TrialEnabled.Should().BeFalse();
        settings.DefaultQuota.Should().BeNull();
    }

    [Theory]
    [InlineData(TariffPaymentSettings.DelayKey)]
    [InlineData(TariffPaymentSettings.TrialEnabledKey)]
    [InlineData(TariffPaymentSettings.DefaultQuotaKey)]
    public void BillingClientRegistration_TariffValueUnreadable_DoesNotThrow(string key)
    {
        var services = new ServiceCollection();

        var register = () => services.AddBillingHttpClient(Configuration(key, "soon"));

        register.Should().NotThrow();
    }

    private static IConfiguration Configuration(string key, string? value)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [key] = value })
            .Build();
    }
}
