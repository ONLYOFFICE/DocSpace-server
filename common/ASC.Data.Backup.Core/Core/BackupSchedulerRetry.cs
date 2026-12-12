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

namespace ASC.Data.Backup;

/// <summary>
/// What the scheduler does with a schedule whose run could not be reserved.
/// </summary>
public enum ScheduledBackupFailure
{
    /// <summary>The portal may not make the backup: the schedule is deleted and its admins get the failure letter.</summary>
    Remove,

    /// <summary>The accounting service does not sell the service or answered 400: this run is skipped, the schedule is kept.</summary>
    Skip,

    /// <summary>Anything else, a service that did not answer, a 408 or a 429 among it: the schedule stays due for the next pass.</summary>
    TryNextPass
}

/// <summary>
/// The retries of the step that reserves a scheduled backup: the free allowance check and, beyond the allowance,
/// the paid session; and what a failure of that step means for the schedule.
/// </summary>
public static class BackupSchedulerRetry
{
    public static ScheduledBackupFailure OutcomeOf(Exception exception)
    {
        return exception switch
        {
            // A spending limit of the portal refuses the charge as a missing payment does.
            TenantQuotaException or BillingException or AccountingPaymentRequiredException or AccountingCustomerNotFoundException
                or AccountingServiceLimitExceededException
                => ScheduledBackupFailure.Remove,
            // The service is not sold, or the request is refused as it was sent. Left due, the schedule would be
            // tried on every pass.
            AccountingServiceNotFoundException or AccountingException { RequestRefused: true } => ScheduledBackupFailure.Skip,
            _ => ScheduledBackupFailure.TryNextPass
        };
    }

    public static RetryStrategyOptions<Session> CreateOptions()
    {
        return new RetryStrategyOptions<Session>
        {
            MaxRetryAttempts = 3,
            Delay = TimeSpan.FromSeconds(1),
            BackoffType = DelayBackoffType.Exponential,
            // A run to skip is not tried again within the pass either.
            ShouldHandle = new PredicateBuilder<Session>()
                .Handle<Exception>(exception => OutcomeOf(exception) != ScheduledBackupFailure.Skip)
                .HandleResult(result => result == null)
        };
    }
}
