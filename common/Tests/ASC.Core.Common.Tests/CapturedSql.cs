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
/// Takes the text of the first query a context sends and stops it there, without a server: for a precompiled query,
/// whose SQL <c>ToQueryString</c> cannot give. EF runs such a query with one model only, so a test asks for it on one
/// provider.
/// </summary>
internal sealed class CapturedSql : DbCommandInterceptor, IDbConnectionInterceptor
{
    /// <summary>The first query of <paramref name="run"/>, whose contexts are created with the interceptor it is given.</summary>
    public static async Task<string> OfAsync(Func<CapturedSql, Task> run)
    {
        try
        {
            await run(new CapturedSql());
        }
        catch (CapturedException captured)
        {
            return captured.Message;
        }

        throw new InvalidOperationException("No query was sent.");
    }

    public ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(InterceptionResult.Suppress());
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        throw new CapturedException(command.CommandText);
    }

    private sealed class CapturedException(string sql) : Exception(sql);
}

internal sealed class SingleContextFactory<TContext>(Func<TContext> create) : IDbContextFactory<TContext> where TContext : DbContext
{
    public TContext CreateDbContext() => create();
}
