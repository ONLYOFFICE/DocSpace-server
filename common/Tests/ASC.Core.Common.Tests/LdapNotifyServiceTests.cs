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

using ASC.ActiveDirectory.Base;

namespace ASC.Core.Common.Tests;

/// <summary>
/// <see cref="LdapNotifyService.ApplySchedules"/> makes the schedules of this process equal to the stored ones, which
/// another replica may have changed. The scheduler reads the methods registered in the engine, so they are checked there.
/// </summary>
public sealed class LdapNotifyServiceTests : IDisposable
{
    private const string Hourly = "0 0 * ? * *";
    private const string Daily = "0 0 3 ? * *";

    private readonly NotifyEngine _engine = new(new Context(), NullLoggerFactory.Instance);
    private readonly RecordingLogger<LdapNotifyService> _logger = new();
    private readonly LdapNotifyService _service;

    public LdapNotifyServiceTests()
    {
        var workContext = new WorkContext(null!, null!, _engine, null!, null!, null!, null!, null!, null!, null!, null!);

        _service = new LdapNotifyService(null!, workContext, null!, null!, _logger);
    }

    public void Dispose()
    {
        _service.Dispose();
    }

    [Fact]
    public void ApplySchedules_StoredByAnotherReplica_AreRegistered()
    {
        _service.ApplySchedules([Schedule(1, Hourly), Schedule(2, Daily)]);

        _engine.SendMethods.Should().HaveCount(2);
    }

    [Fact]
    public void ApplySchedules_Unchanged_KeepsTheRegisteredMethod()
    {
        _service.ApplySchedules([Schedule(1, Hourly)]);
        var registered = _engine.SendMethods.Single();

        _service.ApplySchedules([Schedule(1, Hourly)]);

        _engine.SendMethods.Should().ContainSingle().Which.Should().BeSameAs(registered);
    }

    [Fact]
    public void ApplySchedules_Changed_ReplacesTheRegisteredMethod()
    {
        _service.ApplySchedules([Schedule(1, Hourly)]);
        var registered = _engine.SendMethods.Single();

        _service.ApplySchedules([Schedule(1, Daily)]);

        _engine.SendMethods.Should().ContainSingle().Which.Should().NotBeSameAs(registered);
    }

    [Fact]
    public void ApplySchedules_NoLongerStored_DropsOnlyThatTenant()
    {
        _service.ApplySchedules([Schedule(1, Hourly), Schedule(2, Hourly)]);
        var second = _engine.SendMethods[1];

        _service.ApplySchedules([Schedule(2, Hourly)]);

        _engine.SendMethods.Should().ContainSingle().Which.Should().BeSameAs(second);
    }

    [Fact]
    public void ApplySchedules_UnreadableExpression_IsReportedOnceAndLeavesTheOthers()
    {
        LdapSyncSchedule[] schedules = [Schedule(1, "not a cron"), Schedule(2, Hourly)];

        _service.ApplySchedules(schedules);
        _service.ApplySchedules(schedules);

        _engine.SendMethods.Should().ContainSingle();
        _logger.Errors.Should().ContainSingle();
    }

    private static LdapSyncSchedule Schedule(int tenantId, string cron)
    {
        return new LdapSyncSchedule(new Tenant { Id = tenantId }, cron);
    }
}
