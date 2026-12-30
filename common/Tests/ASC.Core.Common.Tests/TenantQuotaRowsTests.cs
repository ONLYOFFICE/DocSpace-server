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
/// The quota rows of one change (the portal's and the owner's) are added in one call of the quota service, and only a
/// row that is not stored yet goes the single-row way, which takes the lock and adds the row.
/// </summary>
public sealed class TenantQuotaRowsTests
{
    [Fact]
    public async Task AddToTenantQuotaRowsAsync_RowsAreStored_WritesNoRowAlone()
    {
        var quota = new RecordingQuotaService();
        var manager = CreateManager(quota);
        var rows = CreateRows();

        await manager.AddToTenantQuotaRowsAsync(rows);

        quota.Added.Should().ContainSingle().Which.Should().Equal(rows);
        quota.SetAlone.Should().BeEmpty();
    }

    [Fact]
    public async Task AddToTenantQuotaRowsAsync_RowNotStoredYet_GoesTheSingleRowWayAsAnAddition()
    {
        var rows = CreateRows();
        var quota = new RecordingQuotaService { NotStored = [rows[1]] };
        var manager = CreateManager(quota);

        await manager.AddToTenantQuotaRowsAsync(rows);

        quota.SetAlone.Should().ContainSingle().Which.Should().Be((rows[1], true));
    }

    [Fact]
    public void InLockOrder_ThePortalRowIsUpdatedLastAndTheOthersKeepTheirOrder()
    {
        var first = new TenantQuotaRow { TenantId = 7, Path = "/files/", Counter = 10, UserId = Guid.NewGuid() };
        var second = new TenantQuotaRow { TenantId = 7, Path = "/files/", Counter = 10, UserId = Guid.NewGuid() };
        var portal = new TenantQuotaRow { TenantId = 7, Path = "/files/", Counter = 10, UserId = Guid.Empty };

        DbQuotaService.InLockOrder([portal, first, second]).Should().Equal(first, second, portal);
        DbQuotaService.InLockOrder([first, portal, second]).Should().Equal(first, second, portal);
    }

    private static List<TenantQuotaRow> CreateRows()
    {
        return
        [
            new TenantQuotaRow { TenantId = 7, Path = "/files/", Counter = 10, UserId = Guid.Empty },
            new TenantQuotaRow { TenantId = 7, Path = "/files/", Counter = 10, UserId = Guid.NewGuid() }
        ];
    }

    private static TenantManager CreateManager(IQuotaService quota)
    {
        // the two methods under test use the quota service and the lock provider only
        return new TenantManager(null!, quota, null!, null!, null!, null!, new InMemoryLockProvider());
    }

    private sealed class RecordingQuotaService : IQuotaService
    {
        public List<TenantQuotaRow> NotStored { get; init; } = [];
        public List<IReadOnlyList<TenantQuotaRow>> Added { get; } = [];
        public List<(TenantQuotaRow Row, bool Exchange)> SetAlone { get; } = [];

        public Task<List<TenantQuotaRow>> AddToTenantQuotaRowsAsync(IReadOnlyList<TenantQuotaRow> rows)
        {
            Added.Add(rows);

            return Task.FromResult(NotStored);
        }

        public Task SetTenantQuotaRowAsync(TenantQuotaRow row, bool exchange)
        {
            SetAlone.Add((row, exchange));

            return Task.CompletedTask;
        }

        public Task<IEnumerable<TenantQuota>> GetTenantQuotasAsync()
        {
            throw new NotSupportedException();
        }

        public Task<IEnumerable<TenantQuotaRow>> FindTenantQuotaRowsAsync(int tenantId)
        {
            throw new NotSupportedException();
        }

        public Task<IEnumerable<TenantQuotaRow>> FindUserQuotaRowsAsync(int tenantId, Guid userId)
        {
            throw new NotSupportedException();
        }

        public Task<TenantQuota> GetTenantQuotaAsync(int id)
        {
            throw new NotSupportedException();
        }

        public Task<TenantQuota> SaveTenantQuotaAsync(TenantQuota quota)
        {
            throw new NotSupportedException();
        }
    }
}
