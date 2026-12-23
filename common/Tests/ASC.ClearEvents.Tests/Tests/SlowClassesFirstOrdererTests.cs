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

namespace ASC.ClearEvents.Tests.Tests;

/// <summary>
/// The name xUnit gives the collection of a class that names none, which <see cref="SlowClassesFirstOrderer"/> reads
/// the class from, and the order it gives. The tests live in a suite because the harness has no test project of its own.
/// </summary>
public sealed class SlowClassesFirstOrdererTests
{
    [Fact]
    public void StartsFirst_CollectionOfAClassWithoutACollection_IsDecidedByTheNameOfTheClass()
    {
        var displayName = TestContext.Current.TestCollection!.TestCollectionDisplayName;
        var thisClass = typeof(SlowClassesFirstOrdererTests).FullName!;

        SlowClassesFirstOrderer.StartsFirst(displayName, new HashSet<string> { thisClass }).Should().BeTrue();
        SlowClassesFirstOrderer.StartsFirst(displayName, new HashSet<string>()).Should().BeFalse();
    }

    [Fact]
    public void Order_SlowClassesAndNamedCollections_StartFirst_AndOneSeedRepeatsTheOrder()
    {
        var names = Enumerable.Range(0, 20).Select(i => $"Test collection for Suite.Class{i} (id: {i})").Append("Nextcloud").ToArray();
        var slow = new HashSet<string> { "Suite.Class3", "Suite.Class17" };

        var order = SlowClassesFirstOrderer.Order(names, name => name, slow, seed: 7).ToList();

        order.Take(3).Should().BeEquivalentTo(["Nextcloud", names[3], names[17]]);
        order.Should().BeEquivalentTo(names);
        SlowClassesFirstOrderer.Order(names, name => name, slow, seed: 7).Should().Equal(order);
        SlowClassesFirstOrderer.Order(names, name => name, slow, seed: 8).Should().NotEqual(order, "another seed shuffles the rest otherwise");
    }

    [Fact]
    public void StartsFirst_NamedCollection_StartsFirst()
    {
        SlowClassesFirstOrderer.StartsFirst("Nextcloud", new HashSet<string>()).Should().BeTrue();
    }
}
