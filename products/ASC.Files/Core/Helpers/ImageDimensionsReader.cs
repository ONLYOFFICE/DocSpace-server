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
            // The cache did not answer: the size is read from the file, as if it had never been kept.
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
