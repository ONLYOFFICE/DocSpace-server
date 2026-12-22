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

namespace ASC.Data.Backup.Core.Tests;

/// <summary>
/// The OAuth service checks a requested scope against its own catalogue (<c>identity_oauth_scopes</c>), while the
/// Java service and the portal read <c>identity_scopes</c>. A scope added to one table only is refused by one of them.
/// </summary>
[Trait("Category", "Identity")]
public class IdentityScopeCatalogueTests
{
    private const string MySqlServerVersion = "9.2.0";

    [Fact]
    public void OAuthScopeCatalogue_HoldsTheScopesOfTheJavaCatalogue()
    {
        var options = new DbContextOptionsBuilder<MigrationContext>()
            .UseMySql(
                "Server=localhost;Database=docspace",
                ServerVersion.Parse(MySqlServerVersion),
                providerOptions => providerOptions.UseMicrosoftJson())
            .Options;

        using var context = new MigrationContext(options);

        // The seed rows are kept in the design-time model only.
        var model = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>(context).Model;

        model.FindEntityType(typeof(ASC.Identity.Core.EF.Model.OAuthScope))!.GetSeedData()
            .Select(Row)
            .Should().BeEquivalentTo(model.FindEntityType(typeof(ASC.Migrations.Core.Identity.IdentityScope))!.GetSeedData().Select(Row));
    }

    private static string Row(IDictionary<string, object?> row)
    {
        return $"{row["Name"]}|{row["Group"]}|{row["Type"]}";
    }
}
