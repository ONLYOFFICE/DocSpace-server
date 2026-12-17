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
/// Who may replace a file key stored for a recipient of a private room: the recipient, a manager of the room, or anyone
/// when the stored key was made for a key pair the recipient no longer holds. A key set that cannot be read is no empty
/// set.
/// </summary>
public class FileKeyReplaceRuleTests
{
    private static readonly Guid _caller = Guid.NewGuid();
    private static readonly Guid _member = Guid.NewGuid();
    private static readonly Guid _currentPair = Guid.NewGuid();
    private static readonly Guid _formerPair = Guid.NewGuid();

    [Fact]
    public void TheCallersOwnKey_IsReplaced_EvenForACurrentPair()
    {
        FileKeyReplaceRule.MayReplace(_caller, _caller, _currentPair, [_currentPair], false).Should().BeTrue();
    }

    [Fact]
    public void AManagerOfTheRoom_ReplacesAKeyOfACurrentPair()
    {
        FileKeyReplaceRule.MayReplace(_caller, _member, _currentPair, [_currentPair], true).Should().BeTrue();
    }

    [Fact]
    public void AStoredIdOutsideTheCurrentSet_IsReplacedByAnotherMember()
    {
        FileKeyReplaceRule.MayReplace(_caller, _member, _formerPair, [_currentPair], false).Should().BeTrue();
    }

    [Fact]
    public void AStoredIdOfTheCurrentSet_IsNotReplacedByAnotherMember()
    {
        FileKeyReplaceRule.MayReplace(_caller, _member, _currentPair, [_formerPair, _currentPair], false).Should().BeFalse();
    }

    [Fact]
    public void ARecipientWithoutKeyPairs_HasEveryStoredKeyReplaced()
    {
        FileKeyReplaceRule.MayReplace(_caller, _member, _currentPair, [], false).Should().BeTrue();
    }

    [Fact]
    public void AKeySetThatCannotBeRead_KeepsTheStoredKey_ExceptForTheRecipientAndAManager()
    {
        FileKeyReplaceRule.MayReplace(_caller, _member, _currentPair, null, false).Should().BeFalse();
        FileKeyReplaceRule.MayReplace(_caller, _member, _currentPair, null, true).Should().BeTrue();
        FileKeyReplaceRule.MayReplace(_member, _member, _currentPair, null, false).Should().BeTrue();
    }

    /// <summary>A pair stored before key sets existed is read with the all-zero id, and is current while it is held.</summary>
    [Fact]
    public void TheAllZeroIdOfAPairInTheOldFormat_IsCurrentWhileTheRecipientHoldsIt()
    {
        FileKeyReplaceRule.MayReplace(_caller, _member, Guid.Empty, [Guid.Empty], false).Should().BeFalse();
        FileKeyReplaceRule.MayReplace(_caller, _member, Guid.Empty, [_currentPair], false).Should().BeTrue();
    }

    [Fact]
    public void AWrapOfALink_IsReplacedOnlyByAManager()
    {
        var link = Guid.NewGuid();

        FileKeyReplaceRule.MayReplace(_caller, link, link, [link], false).Should().BeFalse();
        FileKeyReplaceRule.MayReplace(_caller, link, link, [link], true).Should().BeTrue();
    }
}
