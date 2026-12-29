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
/// A search for ids reads them from the doc values of the <c>id</c> field. An index gets its mapping from the type of its
/// documents (<c>AutoMap</c>), so the field has doc values when the type maps its <c>Id</c> as a number that keeps them.
/// The types are the index documents of ASC.Files.Core.
/// </summary>
public class SearchItemIdMappingTests
{
    [Fact]
    public void EveryIndexDocument_MapsItsIdAsAnIntegerThatKeepsDocValues()
    {
        var types = typeof(ASC.Files.Core.EF.DbFile).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ASC.ElasticSearch.ISearchItem).IsAssignableFrom(type))
            .ToList();

        types.Select(type => type.Name).Should().BeEquivalentTo(
            "DbFile", "DbFolder", "DbFormsItemDataSearch", "DbFormsMetadataSearch", "DbFileMetadataSearch", "DbFolderMetadataSearch");

        foreach (var type in types)
        {
            var mapping = (OpenSearch.Client.ITypeMapping)new OpenSearch.Client.TypeMappingDescriptor<object>().AutoMap(type);
            var id = mapping.Properties.Single(property => property.Key.Property?.Name == nameof(ASC.ElasticSearch.ISearchItem.Id)).Value;

            id.Type.Should().Be("integer", "{0} is searched by ids", type.Name);
            id.Should().BeAssignableTo<OpenSearch.Client.IDocValuesProperty>()
                .Which.DocValues.Should().NotBe(false, "{0} is searched by ids", type.Name);
        }
    }
}
