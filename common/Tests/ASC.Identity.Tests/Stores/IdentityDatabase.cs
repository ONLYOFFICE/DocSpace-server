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

namespace ASC.Identity.Tests;

/// <summary>
/// The tests that write to the identity_oauth_* tables of a stand run one class at a time: some of them delete every
/// client of the portal they work in. The connection string is in IDENTITY_TESTS_MYSQL or IDENTITY_TESTS_POSTGRESQL;
/// with both set the run is on PostgreSQL, as a compiled query is bound to one provider per process.
/// </summary>
[CollectionDefinition(Collection)]
public sealed class IdentityDatabase
{
    public const string Collection = "identity database";

    private static readonly string? _postgreSql = Environment.GetEnvironmentVariable("IDENTITY_TESTS_POSTGRESQL");

    public static readonly bool IsPostgreSql = !string.IsNullOrEmpty(_postgreSql);

    public static readonly string? ConnectionString = IsPostgreSql ? _postgreSql : Environment.GetEnvironmentVariable("IDENTITY_TESTS_MYSQL");

    /// <summary>The provider name the services read next to the connection string; MySQL's when no database is given.</summary>
    public static readonly string ProviderName = IsPostgreSql ? "Npgsql" : "MySql.Data.MySqlClient";

    public static void SkipWithoutDatabase()
    {
        IdentityTestEnvironment.SkipOrFailWhen(string.IsNullOrEmpty(ConnectionString), "neither IDENTITY_TESTS_MYSQL nor IDENTITY_TESTS_POSTGRESQL is set");
    }
}

/// <summary>
/// Most of the suite needs a MySQL or PostgreSQL and a DynamoDB local of its own and is skipped without them, so a green run says
/// little about the service. A run that has to cover it sets IDENTITY_TESTS_REQUIRED=true: a test that would be skipped
/// fails instead.
/// </summary>
public static class IdentityTestEnvironment
{
    public static readonly bool Required =
        string.Equals(Environment.GetEnvironmentVariable("IDENTITY_TESTS_REQUIRED"), "true", StringComparison.OrdinalIgnoreCase);

    public static void SkipOrFailWhen(bool missing, string reason)
    {
        if (missing && Required)
        {
            Assert.Fail(reason + ", and IDENTITY_TESTS_REQUIRED is true");
        }

        Assert.SkipWhen(missing, reason);
    }
}
