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
/// The answers of reads that one GET request repeats: a start page lists its sections, and each listing asks for
/// the same rooms root, the same connected storages, the same pins of the account and, twice, for the rights on its
/// own folder.
/// </summary>
/// <remarks>
/// <para>
/// Each answer is kept under its key as the task that makes it, so a caller that asks while the read is under way
/// waits for it. A read that failed is not kept. The callers of the request get the same object as the answer: a
/// caller that needs to change an answer takes a copy.
/// </para>
/// <para>
/// Only a GET request keeps answers, as the subjects of an account are kept (FileSecurity). A request that changes
/// data and a scope without a request read every time. A write does not drop an answer, so a key is used only for data
/// that a GET request does not both change and read again.
/// </para>
/// </remarks>
[Scope]
public sealed class GetRequestReads(IHttpContextAccessor httpContextAccessor)
{
    private readonly ConcurrentDictionary<object, Lazy<Task>> _reads = new();

    /// <summary>
    /// The answer kept under <paramref name="key"/>, or the one <paramref name="read"/> returns. The key names the kind
    /// of the read, the portal and everything else the answer depends on.
    /// </summary>
    public async Task<T> GetAsync<T>(object key, Func<Task<T>> read)
    {
        if (!string.Equals(httpContextAccessor?.HttpContext?.Request.Method, HttpMethod.Get.Method, StringComparison.OrdinalIgnoreCase))
        {
            return await read();
        }

        var kept = _reads.GetOrAdd(key, static (_, r) => new Lazy<Task>(() => ReadAsync(r)), read);

        try
        {
            return await (Task<T>)kept.Value;
        }
        catch
        {
            _reads.TryRemove(new KeyValuePair<object, Lazy<Task>>(key, kept));

            throw;
        }
    }

    // a read that throws before its first await fails the task as well
    private static async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        return await read();
    }
}
