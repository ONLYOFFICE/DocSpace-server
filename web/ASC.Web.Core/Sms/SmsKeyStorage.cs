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

namespace ASC.Web.Core.Sms;

[Scope]
public class SmsKeyStorage
{
    private readonly int _keyLength;
    public readonly TimeSpan StoreInterval;
    private readonly int _attemptCount;
    private static readonly SemaphoreSlim _semaphore = new(1);

    private readonly IFusionCache _hybridCache;
    private readonly TenantManager _tenantManager;
    private readonly byte[] _machineKey;

    public SmsKeyStorage(TenantManager tenantManager, IConfiguration configuration, IFusionCache hybridCache, MachinePseudoKeys machinePseudoKeys)
    {
        _hybridCache = hybridCache;
        _tenantManager = tenantManager;
        _machineKey = machinePseudoKeys.GetMachineConstant();
        if (!int.TryParse(configuration["sms:keylength"], out _keyLength))
        {
            _keyLength = 6;
        }

        if (!int.TryParse(configuration["sms:keystore"], out var store))
        {
            store = 10;
        }
        StoreInterval = TimeSpan.FromMinutes(store);

        if (!int.TryParse(configuration["sms:keycount"], out _attemptCount))
        {
            _attemptCount = 5;
        }
    }

    private string BuildCacheKey(string phone)
    {
        var tenant = _tenantManager.GetCurrentTenant(false);
        var tenantCache = tenant?.Id ?? Tenant.DefaultTenant;
        return "smskey" + phone + tenantCache;
    }

    // The cache holds a keyed hash of each key sent, not the key: the keys are in a cache the processes share, and
    // what is read from it does not open a check.
    private string HashKey(string cacheKey, string key)
    {
        return Convert.ToBase64String(HMACSHA256.HashData(_machineKey, Encoding.UTF8.GetBytes("sms-key\n" + cacheKey + "\n" + key)));
    }

    public async Task<(bool, string)> GenerateKeyAsync(string phone)
    {
        ArgumentException.ThrowIfNullOrEmpty(phone);

        try
        {
            await _semaphore.WaitAsync();
            var cacheKey = BuildCacheKey(phone);
            var phoneKeys = (await _hybridCache.TryGetSharedAsync<Dictionary<string, DateTime>>(cacheKey)).GetValueOrDefault() ?? new Dictionary<string, DateTime>();
            if (phoneKeys.Count > _attemptCount)
            {
                return (false, null);
            }

            var key = RandomNumberGenerator.GetInt32((int)Math.Pow(10, _keyLength - 1), (int)Math.Pow(10, _keyLength)).ToString(CultureInfo.InvariantCulture);
            phoneKeys[HashKey(cacheKey, key)] = DateTime.UtcNow;

            await _hybridCache.SetSharedAsync(cacheKey, phoneKeys, StoreInterval);
            return (true, key);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<bool> ExistsKeyAsync(string phone)
    {
        if (string.IsNullOrEmpty(phone))
        {
            return false;
        }

        try
        {
            await _semaphore.WaitAsync();
            var cacheKey = BuildCacheKey(phone);
            var phoneKeys = (await _hybridCache.TryGetSharedAsync<Dictionary<string, DateTime>>(cacheKey)).GetValueOrDefault();
            return phoneKeys != null;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<Result> ValidateKeyAsync(string phone, string key)
    {
        key = (key ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(phone) || string.IsNullOrEmpty(key))
        {
            return Result.Empty;
        }

        var cacheCheck = BuildCacheKey("check" + phone);
        var counter = (await _hybridCache.TryGetSharedAsync<int>(cacheCheck)).GetValueOrDefault();
        if (++counter > _attemptCount)
        {
            return Result.TooMuch;
        }

        await _hybridCache.SetSharedAsync(cacheCheck, counter, StoreInterval);

        try
        {
            await _semaphore.WaitAsync();
            var cacheKey = BuildCacheKey(phone);
            var phoneKeys = (await _hybridCache.TryGetSharedAsync<Dictionary<string, DateTime>>(cacheKey)).GetValueOrDefault();
            if (phoneKeys == null)
            {
                return Result.Timeout;
            }

            if (!phoneKeys.TryGetValue(HashKey(cacheKey, key), out var createDate))
            {
                return Result.Invalide;
            }

            await _hybridCache.RemoveSharedAsync(cacheKey);
            if (createDate.Add(StoreInterval) < DateTime.UtcNow)
            {
                return Result.Timeout;
            }

            await _hybridCache.SetSharedAsync(cacheCheck, counter - 1, StoreInterval);
            return Result.Ok;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public enum Result
    {
        Ok,
        Invalide,
        Empty,
        TooMuch,
        Timeout
    }
}