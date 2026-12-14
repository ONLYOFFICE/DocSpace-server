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

namespace ASC.Core.Billing;

/// <summary>
/// The values of the <c>core:payment</c> section that the tariff calculation uses, read once for the process.
/// </summary>
/// <remarks>
/// A tariff is calculated for every request. A value that cannot be read gives its default and a warning, and a delay
/// outside its bounds the nearest bound.
/// </remarks>
[Singleton]
public class TariffPaymentSettings(IConfiguration configuration, ILogger<TariffPaymentSettings> logger)
{
    internal const string DelayKey = "core:payment:delay";
    internal const string TrialEnabledKey = "core:payment:trialEnabled";
    internal const string DefaultQuotaKey = "core:payment:defaultquota";

    /// <summary>
    /// Whole days a portal keeps working after its tariff ended, e.g. <c>15</c>. Not set: 0. The value is held
    /// between minus and plus <see cref="TariffService.MaxDelayedPaymentMethodGraceDays"/>. A negative one is kept,
    /// as it was before the value had bounds: it gives no grace period and ends a tariff that many days before its
    /// end date.
    /// </summary>
    public int Delay { get; } = configuration.ReadInt(DelayKey, 0, -TariffService.MaxDelayedPaymentMethodGraceDays, TariffService.MaxDelayedPaymentMethodGraceDays, logger);

    /// <summary>
    /// Whether a portal on a trial quota is in the trial state, e.g. <c>true</c>. Not set: <c>false</c>.
    /// </summary>
    public bool TrialEnabled { get; } = configuration.ReadBool(TrialEnabledKey, false, logger);

    /// <summary>
    /// The id of the quota a portal without a quota gets, e.g. <c>-3</c>. Not set or not a number: none.
    /// </summary>
    public int? DefaultQuota { get; } = ReadDefaultQuota(configuration, logger);

    private static int? ReadDefaultQuota(IConfiguration configuration, ILogger logger)
    {
        // Any 32-bit number can be the id of a quota, so the id has no bounds of its own; the smallest one stands
        // for "no default quota"
        var id = configuration.ReadInt(DefaultQuotaKey, int.MinValue, int.MinValue, int.MaxValue, logger);

        return id == int.MinValue ? null : id;
    }
}
