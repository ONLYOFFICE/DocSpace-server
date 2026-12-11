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

namespace ASC.Data.Backup.Core.Tests;

/// <summary>
/// The scheduler reserves a backup through a Polly retry. These tests run the real strategy with the scheduler's
/// options, only without the delay between the attempts.
/// </summary>
public class BackupSchedulerRetryTests
{
    [Fact]
    public async Task ServiceNotSold_IsTriedOnce()
    {
        var calls = 0;

        ValueTask<Session> Reserve(CancellationToken _)
        {
            calls++;
            throw new AccountingServiceNotFoundException();
        }

        var act = async () => await CreatePipeline().ExecuteAsync(Reserve, TestContext.Current.CancellationToken);

        await act.Should().ThrowExactlyAsync<AccountingServiceNotFoundException>();
        calls.Should().Be(1);
    }

    [Fact]
    public async Task RefusedRequest_IsTriedOnce()
    {
        var calls = 0;

        ValueTask<Session> Reserve(CancellationToken _)
        {
            calls++;
            throw new AccountingException("Accounting request failed with status code BadRequest") { RequestRefused = true };
        }

        var act = async () => await CreatePipeline().ExecuteAsync(Reserve, TestContext.Current.CancellationToken);

        await act.Should().ThrowExactlyAsync<AccountingException>();
        calls.Should().Be(1);
    }

    [Fact]
    public async Task FailedService_IsTriedFourTimes()
    {
        var calls = 0;

        ValueTask<Session> Reserve(CancellationToken _)
        {
            calls++;
            throw new AccountingException("The accounting service did not answer") { ServiceFailed = true };
        }

        var act = async () => await CreatePipeline().ExecuteAsync(Reserve, TestContext.Current.CancellationToken);

        await act.Should().ThrowExactlyAsync<AccountingException>();
        calls.Should().Be(4);
    }

    public static TheoryData<Exception, ScheduledBackupFailure> Failures => new()
    {
        { new TenantQuotaException("The free backups of the month are used up"), ScheduledBackupFailure.Remove },
        { new BillingException("The option is not allowed"), ScheduledBackupFailure.Remove },
        { new AccountingPaymentRequiredException(), ScheduledBackupFailure.Remove },
        { new AccountingCustomerNotFoundException(), ScheduledBackupFailure.Remove },
        { new AccountingServiceLimitExceededException("Service limit exceeded for customer"), ScheduledBackupFailure.Remove },
        { new AccountingServiceNotFoundException(), ScheduledBackupFailure.Skip },
        // A 400 "not found" without the code of a missing customer or of a service that is not sold.
        { new AccountingException("Accounting request failed with status code BadRequest") { RequestRefused = true }, ScheduledBackupFailure.Skip },
        // A 401, a 408 or a 429: an answer, but not one that refuses the request for good.
        { new AccountingException("Accounting request failed with status code TooManyRequests"), ScheduledBackupFailure.TryNextPass },
        { new AccountingNotFoundException(), ScheduledBackupFailure.TryNextPass },
        { new AccountingNotConfiguredException(), ScheduledBackupFailure.TryNextPass },
        { new AccountingException("The accounting service did not answer") { ServiceFailed = true }, ScheduledBackupFailure.TryNextPass },
        { new InvalidOperationException("The lock could not be taken"), ScheduledBackupFailure.TryNextPass }
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void Failure_DecidesWhatHappensToTheSchedule(Exception failure, ScheduledBackupFailure expected)
    {
        BackupSchedulerRetry.OutcomeOf(failure).Should().Be(expected);
    }

    private static ResiliencePipeline<Session> CreatePipeline()
    {
        var options = BackupSchedulerRetry.CreateOptions();
        options.Delay = TimeSpan.Zero;

        return new ResiliencePipelineBuilder<Session>().AddRetry(options).Build();
    }
}
