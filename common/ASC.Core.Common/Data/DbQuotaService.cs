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

namespace ASC.Core.Data;

[Scope]
internal class DbQuotaService(IDbContextFactory<CoreDbContext> dbContextManager, TenantQuotaMapper tenantQuotaMapper, TenantQuotaRowCombiner combiner) : IQuotaService
{
    public async Task<IEnumerable<TenantQuota>> GetTenantQuotasAsync()
    {
        await using var coreDbContext = await dbContextManager.CreateDbContextAsync();
        var res = await coreDbContext.AllQuotasAsync().ToListAsync();
        return await tenantQuotaMapper.MapDbQuotaToTenantQuota(res);
    }

    public async Task<TenantQuota> GetTenantQuotaAsync(int id)
    {
        await using var coreDbContext = await dbContextManager.CreateDbContextAsync();

        return await tenantQuotaMapper.MapDbQuotaToTenantQuota(await coreDbContext.Quotas.SingleOrDefaultAsync(r => r.TenantId == id));
    }

    public async Task<TenantQuota> SaveTenantQuotaAsync(TenantQuota quota)
    {
        ArgumentNullException.ThrowIfNull(quota);

        try
        {
            await using var coreDbContext = await dbContextManager.CreateDbContextAsync();
            await coreDbContext.AddOrUpdateAsync(q => q.Quotas, tenantQuotaMapper.Map(quota));
            await coreDbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            await using var coreDbContext = await dbContextManager.CreateDbContextAsync();
            var fromDb = await coreDbContext.QuotaAsync(quota.TenantId);
            if (fromDb != null)
            {
                return await tenantQuotaMapper.MapDbQuotaToTenantQuota(fromDb);
            }
        }


        return quota;
    }


    public async Task SetTenantQuotaRowAsync(TenantQuotaRow row, bool exchange)
    {
        ArgumentNullException.ThrowIfNull(row);

        await using var coreDbContext = await dbContextManager.CreateDbContextAsync();
        var dbTenantQuotaRow = row.Map();
        dbTenantQuotaRow.UserId = row.UserId;

        // the update goes first; the lookup that decides between an insert and an update runs only when no row
        // took it (a path that has no row yet)
        if (exchange && await coreDbContext.UpdateCounterAsync(row.TenantId, row.UserId, row.Path, row.Counter) > 0)
        {
            return;
        }

        var exist = await coreDbContext.QuotaRows.FindAsync(dbTenantQuotaRow.TenantId, dbTenantQuotaRow.UserId, dbTenantQuotaRow.Path);

        if (exist == null)
        {
            await coreDbContext.QuotaRows.AddAsync(dbTenantQuotaRow);
            await coreDbContext.SaveChangesAsync();
        }
        else
        {
            if (exchange)
            {
                await coreDbContext.UpdateCounterAsync(row.TenantId, row.UserId, row.Path, row.Counter);
            }
            else
            {
                await coreDbContext.AddOrUpdateAsync(q => q.QuotaRows, dbTenantQuotaRow);
                await coreDbContext.SaveChangesAsync();
            }
        }
    }

    /// <summary>
    /// The rows in the order their counters are updated in one transaction: the row of the portal last, the others as
    /// given. Every write of the portal adds to the portal's row, and the lock an update takes on a row is held until
    /// the commit: taken first, it would be held over the updates of the other rows too, and every other write of the
    /// portal would wait for them.
    /// </summary>
    internal static IEnumerable<TenantQuotaRow> InLockOrder(IReadOnlyList<TenantQuotaRow> rows)
    {
        return rows.OrderBy(r => r.UserId == Guid.Empty);
    }

    public Task<List<TenantQuotaRow>> AddToTenantQuotaRowsAsync(IReadOnlyList<TenantQuotaRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // the additions of one portal that arrive while one is being written share the next write
        return combiner.AddAsync(rows, WriteCountersAsync);
    }

    private async Task<List<TenantQuotaRow>> WriteCountersAsync(IReadOnlyList<TenantQuotaRow> rows)
    {
        await using var coreDbContext = await dbContextManager.CreateDbContextAsync();
        var strategy = coreDbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            List<TenantQuotaRow> notStored = [];

            // one transaction: the rows of one change (the portal's and the owner's) cost one commit, and a failure
            // between them leaves none of them written
            await using var tx = await coreDbContext.Database.BeginTransactionAsync();

            foreach (var row in InLockOrder(rows))
            {
                if (await coreDbContext.UpdateCounterAsync(row.TenantId, row.UserId, row.Path, row.Counter) == 0)
                {
                    notStored.Add(row);
                }
            }

            await tx.CommitAsync();

            return notStored;
        });
    }

    public async Task<IEnumerable<TenantQuotaRow>> FindTenantQuotaRowsAsync(int tenantId)
    {
        return await FindUserQuotaRowsAsync(tenantId, Guid.Empty);
    }

    public async Task<IEnumerable<TenantQuotaRow>> FindUserQuotaRowsAsync(int tenantId, Guid userId)
    {
        await using var coreDbContext = await dbContextManager.CreateDbContextAsync();
        var q = coreDbContext.QuotaRows.Where(r => r.UserId == userId);

        if (tenantId != Tenant.DefaultTenant)
        {
            q = q.Where(r => r.TenantId == tenantId);
        }

        return await q.Project().ToListAsync();
    }
}
