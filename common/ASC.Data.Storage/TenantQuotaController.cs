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

namespace ASC.Data.Storage;

[Singleton]
public class TenantQuotaConfig(IConfiguration configuration)
{
    // Same config key/default as SetupInfo.AvailableFileSize (ASC.Web.Core is not referenceable from this layer).
    public long AvailableFileSize { get; } = long.TryParse(configuration["web:available-file-size"], out var value)
        ? value
        : Constants.DefaultAvailableFileSize;
}

[Transient]
public class TenantQuotaController(TenantManager tenantManager, AuthContext authContext, SettingsManager settingsManager, QuotaSocketManager quotaSocketManager,
        TenantQuotaFeatureChecker<MaxFileSizeFeature, long> maxFileSizeChecker,
        TenantQuotaFeatureChecker<MaxTotalSizeFeature, long> maxTotalSizeChecker,
        TenantQuotaConfig tenantQuotaConfig)
    : IQuotaController
{
    // The running total is shared by every QuotaUsed*/QuotaUser* call, which may come from several threads.
    private QuotaRunningTotal _currentSize;

    private int _tenant;
    public string ExcludePattern { get; set; }

    public void Init(int tenant, string excludePattern = null)
    {
        _tenant = tenant;
        _currentSize = new QuotaRunningTotal(async () => (await tenantManager.FindTenantQuotaRowsAsync(tenant))
            .Where(r => UsedInQuota(r.Tag))
            .Sum(r => r.Counter));
        ExcludePattern = excludePattern;
    }
    public async Task QuotaUserUsedAddAsync(string module, string domain, string dataTag, long size, Guid ownerId, bool quotaCheckFileSize = true, bool allowQuotaGrace = false)
    {
        size = Math.Abs(size);
        if (UsedInQuota(dataTag))
        {
            var result = await QuotaUsedCheckAsync(size, quotaCheckFileSize, ownerId, allowQuotaGrace);
            await _currentSize.AddAsync(size);
            if (result == QuotaCheckResult.QuotaExceeded)
            {
                await quotaSocketManager.TenantQuotaExceededAsync();
            }
        }
        await SetTenantQuotaRowAsync(module, domain, size, dataTag, true, ownerId != Guid.Empty ? ownerId : authContext.CurrentAccount.ID);

    }
    public async Task QuotaUsedAddAsync(string module, string domain, string dataTag, long size, Guid ownerId, bool quotaCheckFileSize = true, bool allowQuotaGrace = false)
    {
        size = Math.Abs(size);
        if (UsedInQuota(dataTag))
        {
            var result = await QuotaUsedCheckAsync(size, quotaCheckFileSize, ownerId, allowQuotaGrace);
            await _currentSize.AddAsync(size);
            if (result == QuotaCheckResult.QuotaExceeded)
            {
                await quotaSocketManager.TenantQuotaExceededAsync();
            }
        }

        await AddToTenantQuotaRowsAsync(module, domain, size, dataTag, ownerId);
    }

    public async Task QuotaUsedDeleteAsync(string module, string domain, string dataTag, long size, Guid ownerId)
    {
        size = -Math.Abs(size);
        if (UsedInQuota(dataTag))
        {
            await _currentSize.AddAsync(size);
        }

        await AddToTenantQuotaRowsAsync(module, domain, size, dataTag, ownerId);
    }

    public async Task QuotaUserUsedDeleteAsync(string module, string domain, string dataTag, long size, Guid ownerId)
    {
        size = -Math.Abs(size);
        if (UsedInQuota(dataTag))
        {
            await _currentSize.AddAsync(size);
        }
        await SetTenantQuotaRowAsync(module, domain, size, dataTag, true, ownerId != Guid.Empty ? ownerId : authContext.CurrentAccount.ID);

    }

    public async Task QuotaUsedCheckAsync(long size, Guid ownedId, bool allowQuotaGrace = false)
    {
        await QuotaUsedCheckAsync(size, true, ownedId, allowQuotaGrace);
    }

    public async Task<QuotaCheckResult> QuotaUsedCheckAsync(long size, bool quotaCheckFileSize, Guid ownerId, bool allowQuotaGrace = false)
    {
        var result = QuotaCheckResult.Ok;

        var quota = await tenantManager.GetTenantQuotaAsync(_tenant);
        if (quota != null)
        {
            if (quota.MaxFileSize != 0 && quotaCheckFileSize)
            {
                await maxFileSizeChecker.CheckAddAsync(_tenant, size);
            }

            if (quota.MaxTotalSize != 0)
            {
                var sizeNow = await _currentSize.GetAsync();

                result = await CheckMaxTotalSizeAsync(quota, sizeNow, sizeNow + size, allowQuotaGrace);
            }
        }
        var tenantQuotaSetting = await settingsManager.LoadAsync<TenantQuotaSettings>();
        if (!tenantQuotaSetting.EnableQuota)
        {
            return result;
        }

        var currentSize = await _currentSize.GetAsync();

        if ((currentSize + size > 2 * tenantQuotaSetting.Quota )
                || currentSize > tenantQuotaSetting.Quota)
        {
            throw new TenantQuotaException(
                maxTotalSizeChecker.GetExceptionMessage(tenantQuotaSetting.Quota));
        }

        if (currentSize + size > tenantQuotaSetting.Quota)
        {
            return QuotaCheckResult.QuotaExceeded;
        }

        return result;
    }

    // Enforces the portal (tariff) MaxTotalSize quota. Throws on a hard failure; otherwise returns whether
    // the write is a soft overshoot within the grace (QuotaExceeded) or fits (Ok).
    // Strict for non-file-save writes (avatars, thumbnails, backups, ...); editor saves (allowQuotaGrace)
    // may overshoot within tenantQuotaConfig.AvailableFileSize, but only once - hard-fail once already over
    // the limit or beyond the grace.
    private async Task<QuotaCheckResult> CheckMaxTotalSizeAsync(TenantQuota quota, long currentSize, long newTotal, bool allowQuotaGrace)
    {
        if (!allowQuotaGrace || currentSize > quota.MaxTotalSize || newTotal > quota.MaxTotalSize + tenantQuotaConfig.AvailableFileSize)
        {
            await maxTotalSizeChecker.CheckAddAsync(_tenant, newTotal); // throws when newTotal exceeds MaxTotalSize
            return QuotaCheckResult.Ok;
        }

        // soft overshoot within grace: caller fires the socket notification. The file-save path passes
        // allowQuotaGrace and serializes this via a tenant-scoped lock (see
        // FileDao.TryAllowTenantQuotaGraceAsync) so it is consumed once.
        return newTotal > quota.MaxTotalSize ? QuotaCheckResult.QuotaExceeded : QuotaCheckResult.Ok;
    }

    public enum QuotaCheckResult
    {
        Ok,
        QuotaExceeded
    }
    /// <summary>
    /// Adds the size to the row of the portal and, unless the owner is the system account, to the row of the owner
    /// (of the current account when no owner is given). The rows that are stored already are added to in one
    /// transaction; a row that is not stored yet is written apart from it, under its own lock
    /// (<see cref="TenantManager.AddToTenantQuotaRowsAsync"/>).
    /// </summary>
    private async Task AddToTenantQuotaRowsAsync(string module, string domain, long size, string dataTag, Guid ownerId)
    {
        List<TenantQuotaRow> rows = [CreateRow(module, domain, size, dataTag, Guid.Empty)];

        if (ownerId != Core.Configuration.Constants.CoreSystem.ID)
        {
            rows.Add(CreateRow(module, domain, size, dataTag, ownerId != Guid.Empty ? ownerId : authContext.CurrentAccount.ID));
        }

        await tenantManager.AddToTenantQuotaRowsAsync(rows);
    }

    private TenantQuotaRow CreateRow(string module, string domain, long size, string dataTag, Guid userId)
    {
        return new TenantQuotaRow { TenantId = _tenant, Path = $"/{module}/{domain}", Counter = size, Tag = dataTag, UserId = userId, LastModified = DateTime.UtcNow };
    }

    private async Task SetTenantQuotaRowAsync(string module, string domain, long size, string dataTag, bool exchange, Guid userId)
    {
        await tenantManager.SetTenantQuotaRowAsync(
            new TenantQuotaRow { TenantId = _tenant, Path = $"/{module}/{domain}", Counter = size, Tag = dataTag, UserId = userId, LastModified = DateTime.UtcNow },
            exchange);

    }

    private bool UsedInQuota(string tag)
    {
        return !string.IsNullOrEmpty(tag) && new Guid(tag) != Guid.Empty;
    }
}
