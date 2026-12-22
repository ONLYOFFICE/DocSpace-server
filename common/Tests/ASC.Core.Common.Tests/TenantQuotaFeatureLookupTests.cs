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
/// How <see cref="TenantQuota"/> finds a feature in its stored list ("audit,users:10,free_backup:2:fixed"): by the text
/// before the first colon, without regard to case, and never by a part of a name.
/// </summary>
public class TenantQuotaFeatureLookupTests
{
    private static TenantQuota Quota(string features)
    {
        return new TenantQuota(1) { Features = features };
    }

    [Theory]
    [InlineData("audit", true)]
    [InlineData("AUDIT", true)]
    [InlineData("sso,Audit,ldap", true)]
    [InlineData("audit:1", true)]
    [InlineData("auditx", false)]
    [InlineData("audi", false)]
    [InlineData("xaudit", false)]
    [InlineData("sso,ldap", false)]
    [InlineData("", false)]
    public void Flag_IsOnOnlyForAStoredFeatureWithItsWholeName(string features, bool expected)
    {
        Quota(features).Audit.Should().Be(expected);
    }

    [Theory]
    [InlineData("users:10", 10)]
    [InlineData("USERS:10", 10)]
    [InlineData("audit,users:7,room:3", 7)]
    [InlineData("users:10,users:20", 10)]
    [InlineData("usersx:10", int.MaxValue)]
    [InlineData("user:10", int.MaxValue)]
    [InlineData("users", int.MaxValue)]
    [InlineData("users:", int.MaxValue)]
    [InlineData("users:ten", int.MaxValue)]
    [InlineData("audit", int.MaxValue)]
    public void Count_IsTheNumberAfterTheColonOfItsFeatureOrTheDefault(string features, int expected)
    {
        Quota(features).CountUser.Should().Be(expected);
    }

    [Theory]
    [InlineData("total_size:5", 5L * 1024 * 1024)]
    [InlineData("Total_Size:5", 5L * 1024 * 1024)]
    [InlineData("total_sizes:5", long.MaxValue)]
    [InlineData("total_size:big", long.MaxValue)]
    public void Size_IsTheStoredMegabytesInBytesOrTheDefault(string features, long expected)
    {
        Quota(features).MaxTotalSize.Should().Be(expected);
    }

    [Theory]
    [InlineData("free_backup:2:fixed", 2)]
    [InlineData("FREE_BACKUP:2:fixed", 2)]
    [InlineData("free_backup:2", 0)]
    [InlineData("free_backups:2:fixed", 0)]
    public void FixedCount_IsReadOnlyFromItsOwnFeature(string features, int expected)
    {
        Quota(features).CountFreeBackup.Should().Be(expected);
    }

    [Fact]
    public void FeatureByName_IsFoundWithoutRegardToCaseAndNotByAPartOfTheName()
    {
        var quota = Quota("users:10,audit");

        quota.GetFeature<int>("USERS").Value.Should().Be(10);
        quota.GetFeature<bool>("Audit").Value.Should().BeTrue();
        quota.GetFeature<int>("user").Should().BeNull();
        quota.GetFeature<int>("users:10").Should().BeNull();
        quota.GetFeature<bool>(null).Should().BeNull();
    }

    [Fact]
    public void SettingAValue_ReplacesTheStoredFeatureOfThatNameOnly()
    {
        var quota = Quota("USERS:10,usersx:3,audit");

        quota.CountUser = 5;
        quota.Audit = false;

        quota.Features.Should().Be("usersx:3,users:5");
        quota.CountUser.Should().Be(5);
        quota.Audit.Should().BeFalse();
    }
}
