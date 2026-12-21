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
/// <see cref="EncryptionKeyPairDtoHelper.TryParseKeyIds"/> reads the key ids of a stored key set: none for an empty set,
/// and null for a set that cannot be read, so that every path that reads a set treats a broken one as unreadable
/// instead of failing.
/// </summary>
public class KeySetParseTests
{
    private static readonly Guid _owner = Guid.Parse("d8a18d9a-b32a-44ae-a3c4-aaf4ea5ac2e2");
    private static readonly Guid _keyId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    [Theory]
    [InlineData("{")]
    [InlineData("[null]")]
    [InlineData("[{\"id\":\"0f8fad5b-d9cb-469f-a165-70867728950e\"},null]")]
    public void ASetThatCannotBeRead_IsNull(string json)
    {
        EncryptionKeyPairDtoHelper.TryParseKeyIds(json, _owner).Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("[]")]
    public void AnEmptySet_HasNoIds(string? json)
    {
        EncryptionKeyPairDtoHelper.TryParseKeyIds(json, _owner).Should().BeEmpty();
    }

    [Fact]
    public void ASetOfKeys_GivesTheirIds()
    {
        EncryptionKeyPairDtoHelper.TryParseKeyIds($"[{{\"id\":\"{_keyId}\"}}]", _owner).Should().Equal(_keyId);
    }

    [Fact]
    public void ALegacyPairOfTheOwner_IsTheEmptyId()
    {
        EncryptionKeyPairDtoHelper.TryParseKeyIds($"{{\"userId\":\"{_owner}\",\"publicKey\":\"p\",\"privateKeyEnc\":\"e\"}}", _owner).Should().Equal(Guid.Empty);
    }
}
