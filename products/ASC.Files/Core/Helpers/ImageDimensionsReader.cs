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

namespace ASC.Files.Core.Helpers;

/// <summary>
/// Reads the size of an image file in pixels for the file's DTO. Reading it opens the content of the file (a download
/// for a file of a connected storage), and a listing asks for it once per image it shows. A size that was read is kept
/// in the cache under the file's id, version, modification date and length, so a file that changed has another key;
/// a size that could not be read is not kept, and the next request reads the file again.
/// </summary>
[Scope]
public class ImageDimensionsReader(
    IFusionCache cache,
    TenantManager tenantManager,
    IDaoFactory daoFactory,
    ILogger<ImageDimensionsReader> logger)
{
    private static readonly TimeSpan _cacheDuration = TimeSpan.FromHours(1);

    // how long a failed read of one version of a file is not logged again
    private static readonly TimeSpan _readFailureLogInterval = TimeSpan.FromHours(1);

    public Task<ImageSizeDto> GetAsync<T>(File<T> file)
    {
        return GetAsync(tenantManager.GetCurrentTenantId(), file, ReadAsync);
    }

    internal async Task<ImageSizeDto> GetAsync<T>(int tenantId, File<T> file, Func<File<T>, Task<ImageSizeDto>> read)
    {
        var key = GetCacheKey(tenantId, file);

        try
        {
            var cached = await cache.TryGetAsync<ImageSizeDto>(key);
            if (cached.HasValue)
            {
                return cached.Value;
            }
        }
        catch (Exception e)
        {
            // The cache threw: the size is read from the file, as if it had never been kept. A distributed level that is
            // down does not get here: with the options of the services the cache does not rethrow its failures.
            logger.WarningGetImageSize(Convert.ToString(file.Id, CultureInfo.InvariantCulture), e);
        }

        var size = await read(file);

        try
        {
            await cache.SetAsync(key, size, _cacheDuration);
        }
        catch (Exception e)
        {
            logger.WarningKeepImageSize(Convert.ToString(file.Id, CultureInfo.InvariantCulture), e);
        }

        return size;
    }

    /// <summary>
    /// Logs a read of the size that failed, for the caller that answers the file without its size. A file that cannot
    /// be read fails on every request that lists it, so the failure is logged when it is first seen and then not again
    /// for the same version of the file until a mark in the cache expires. The mark is in the cache the sizes are in:
    /// it holds for the processes that share its distributed level, and per process without one or while that level
    /// is down (the cache does not rethrow the failures of that level with the options of the services, and keeps
    /// the mark in the memory of the process). Requests that meet the failure at the same moment each find no mark and
    /// each log it: the mark is read and then set, not taken. Only when the cache itself throws is the failure
    /// logged without a mark.
    /// </summary>
    public Task ReportReadFailureAsync<T>(File<T> file, Exception exception)
    {
        return ReportReadFailureAsync(tenantManager.GetCurrentTenantId(), file, exception);
    }

    internal async Task ReportReadFailureAsync<T>(int tenantId, File<T> file, Exception exception)
    {
        var key = GetReadFailureCacheKey(tenantId, file);

        try
        {
            if ((await cache.TryGetAsync<bool>(key)).HasValue)
            {
                return;
            }

            await cache.SetAsync(key, true, _readFailureLogInterval);
        }
        catch (Exception)
        {
            // The cache threw: the failure below is the one worth a line, and it is logged without a mark.
        }

        logger.WarningReadImageSize(Convert.ToString(file.Id, CultureInfo.InvariantCulture), exception);
    }

    internal static string GetReadFailureCacheKey<T>(int tenantId, File<T> file)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{tenantId}imagesizefailed{file.Id}-{file.Version}");
    }

    internal static string GetCacheKey<T>(int tenantId, File<T> file)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{tenantId}imagesize{file.Id}-{file.Version}-{file.ModifiedOn.Ticks}-{file.ContentLength}");
    }

    private async Task<ImageSizeDto> ReadAsync<T>(File<T> file)
    {
        await using var stream = await daoFactory.GetFileDao<T>().GetFileStreamAsync(file);
        using var image = new MagickImage();
        image.Ping(stream);

        return new ImageSizeDto
        {
            Height = image.Height,
            Width = image.Width
        };
    }
}
