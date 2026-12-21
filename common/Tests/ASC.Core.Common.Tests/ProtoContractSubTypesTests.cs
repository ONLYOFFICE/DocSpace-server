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
/// A derived contract the model does not link to its base is written without the members of the base, and nothing
/// fails: an event would arrive without its tenant. The analyzer rule for it (PBN0013) is off in .editorconfig, since it
/// does not see the links <see cref="EventBusProtobufSerializer"/> makes at run time, so these tests hold what it would
/// for the contracts of the ASC assemblies this project references, directly or through another one.
/// </summary>
public class ProtoContractSubTypesTests
{
    private static readonly Type[] _contracts;
    private static readonly EventBusProtobufSerializer _serializer;

    // The serializer links the contracts of the assemblies loaded when it is created, and a base cannot take another
    // sub-type once something was serialized: the assemblies are loaded first, and one serializer serves every test.
    static ProtoContractSubTypesTests()
    {
        _contracts = LoadContracts();
        _serializer = new EventBusProtobufSerializer();
    }

    [Theory]
    [InlineData("ASC.AI.Core")]
    [InlineData("ASC.Common")]
    [InlineData("ASC.Core.Common")]
    [InlineData("ASC.Data.Backup.Core")]
    [InlineData("ASC.Data.Storage")]
    [InlineData("ASC.Files.Core")]
    [InlineData("ASC.MessagingSystem")]
    [InlineData("ASC.Migration.Core")]
    [InlineData("ASC.Web.Core")]
    [InlineData("ASC.Webhooks.Core")]
    public void AssemblyWithEvents_IsAmongTheChecked(string assembly)
    {
        _contracts.Where(t => t.IsSubclassOf(typeof(IntegrationEvent))).Select(t => t.Assembly.GetName().Name).Should().Contain(assembly);
    }

    [Fact]
    public void EveryDerivedContract_IsLinkedToItsBase()
    {
        var derived = _contracts
            .Where(t => t.BaseType?.IsDefined(typeof(ProtoContractAttribute), false) == true)
            .SelectMany(Close)
            .ToList();

        derived.Should().Contain(t => t.IsGenericType, "the operation data contracts are generic");

        var notLinked = derived.Where(t => RuntimeTypeModel.Default[t.BaseType!].GetSubtypes().All(s => s.DerivedType.Type != t));

        notLinked.Select(t => t.ToString()).Should().BeEmpty();
    }

    [Fact]
    public void EveryIntegrationEvent_KeepsTheMembersOfItsBase()
    {
        var events = _contracts.Where(t => t.IsSubclassOf(typeof(IntegrationEvent)) && !t.IsAbstract).ToList();

        events.Should().HaveCountGreaterThan(30);

        var lost = new List<string>();
        foreach (var type in events)
        {
            var sent = (IntegrationEvent)RuntimeHelpers.GetUninitializedObject(type);
            typeof(IntegrationEvent).GetProperty(nameof(IntegrationEvent.TenantId))!.SetValue(sent, 42);

            var read = (IntegrationEvent)_serializer.Deserialize(_serializer.Serialize<object>(sent), type);
            if (read.TenantId != 42)
            {
                lost.Add(type.FullName!);
            }
        }

        lost.Should().BeEmpty();
    }

    private static IEnumerable<Type> Close(Type type)
    {
        return type.IsGenericTypeDefinition
            ? [type.MakeGenericType(typeof(int)), type.MakeGenericType(typeof(string))]
            : [type];
    }

    private static Type[] LoadContracts()
    {
        return Directory.GetFiles(AppContext.BaseDirectory, "ASC.*.dll")
            .Where(f => !Path.GetFileName(f).Contains("Tests", StringComparison.Ordinal))
            .Select(f => Assembly.Load(Path.GetFileNameWithoutExtension(f)))
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsDefined(typeof(ProtoContractAttribute), false))
            .ToArray();
    }
}
