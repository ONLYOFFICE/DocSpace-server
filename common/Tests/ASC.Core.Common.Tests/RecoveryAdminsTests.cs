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
/// Who is a recovery administrator: the portal owner, or a listed user who is an active DocSpace admin now; and how a
/// sent list is stored: each id once, without the owner, at most 4 ids after that.
/// </summary>
public class RecoveryAdminsTests
{
    private static readonly Guid _owner = Guid.NewGuid();
    private static readonly Guid _admin = Guid.NewGuid();
    private static readonly Guid _other = Guid.NewGuid();

    private static bool Active(Guid id) => id == _admin;

    private static readonly Func<Guid, bool> _nobody = _ => false;

    [Fact]
    public void TheOwner_IsARecoveryAdministrator_WithoutBeingListed()
    {
        RecoveryAdmins.Is(_owner, _owner, [], _nobody).Should().BeTrue();
    }

    [Fact]
    public void AListedActiveAdmin_IsARecoveryAdministrator()
    {
        RecoveryAdmins.Is(_admin, _owner, [_admin], Active).Should().BeTrue();
    }

    /// <summary>A demoted user: still listed, no longer a DocSpace admin.</summary>
    [Fact]
    public void AListedUserWhoIsNoAdminNow_IsNoRecoveryAdministrator()
    {
        RecoveryAdmins.Is(_other, _owner, [_other], Active).Should().BeFalse();
    }

    /// <summary>A disabled DocSpace admin: listed, but the predicate of an active admin answers no.</summary>
    [Fact]
    public void AListedAdminWhoIsDisabled_IsNoRecoveryAdministrator()
    {
        RecoveryAdmins.Is(_admin, _owner, [_admin], _nobody).Should().BeFalse();
    }

    [Fact]
    public void AnActiveAdminWhoIsNotListed_IsNoRecoveryAdministrator()
    {
        RecoveryAdmins.Is(_admin, _owner, [], Active).Should().BeFalse();
    }

    [Fact]
    public void TheCurrentList_DropsWhoIsNoActiveAdmin_AndTheOwner_KeepingTheOrder()
    {
        var second = Guid.NewGuid();

        RecoveryAdmins.Current([_other, second, _owner, _admin], _owner, id => id == _admin || id == second || id == _owner)
            .Should().Equal(second, _admin);
    }

    [Fact]
    public void FourIds_AreTaken_AndFive_AreRefused()
    {
        var four = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();

        RecoveryAdmins.Normalize(four, _owner).Should().Equal(four);
        FluentActions.Invoking(() => RecoveryAdmins.Normalize([.. four, Guid.NewGuid()], _owner)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void FiveIdsAsSent_WithTheOwnerOrARepeat_AreTaken()
    {
        var four = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();

        RecoveryAdmins.Normalize([.. four, _owner], _owner).Should().Equal(four);
        RecoveryAdmins.Normalize([.. four, four[0]], _owner).Should().Equal(four);
    }

    [Fact]
    public void AnIdTwice_IsStoredOnce_AndTheOwner_IsLeftOut()
    {
        RecoveryAdmins.Normalize([_admin, _owner, _admin], _owner).Should().Equal(_admin);
    }

    [Fact]
    public void NoList_IsRefused()
    {
        FluentActions.Invoking(() => RecoveryAdmins.Normalize(null!, _owner)).Should().Throw<ArgumentException>();
    }
}
