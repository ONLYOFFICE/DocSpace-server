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

namespace ASC.Files.Core.Core.Entries;

/// <summary>A lock shared by form operations. A release failure is logged after the protected work.</summary>
internal sealed class FormOperationLock : IAsyncDisposable
{
    private readonly IDistributedLockHandle _handle;
    private readonly ILogger _logger;
    private readonly string _key;

    private FormOperationLock(IDistributedLockHandle handle, ILogger logger, string key)
    {
        _handle = handle;
        _logger = logger;
        _key = key;
    }

    public static async Task<FormOperationLock> AcquireAsync(IDistributedLockProvider provider, ILogger logger, string key,
        string listingBusyMessage = null, TimeSpan wait = default, CancellationToken cancellationToken = default)
    {
        try
        {
            var handle = await provider.TryAcquireFairLockAsync(key, wait, cancellationToken: cancellationToken);
            return new FormOperationLock(handle, logger, key);
        }
        catch (DistributedLockException e) when (listingBusyMessage != null)
        {
            throw new CustomHttpException(HttpStatusCode.TooManyRequests, listingBusyMessage, e);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _handle.DisposeAsync();
        }
        catch (Exception e)
        {
            _logger.WarnFormLockNotReleased(e, _key);
        }
    }
}
