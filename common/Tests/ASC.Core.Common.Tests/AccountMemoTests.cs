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
/// <c>AccountMemo</c>: the answer a scoped service keeps about an account is given back to the same account of the
/// same portal and to nobody else.
/// </summary>
public class AccountMemoTests
{
    private const int Portal = 1;
    private const int OtherPortal = 2;

    private static readonly Guid _account = new("{6A0E3C52-0D0B-4C55-8B1A-3F0F5A2C9E11}");
    private static readonly Guid _otherAccount = new("{6A0E3C52-0D0B-4C55-8B1A-3F0F5A2C9E12}");

    [Fact]
    public void TryGet_NothingKept_HasNoAnswer()
    {
        var memo = new AccountMemo<string>();

        memo.TryGet(Portal, _account, out var answer).Should().BeFalse();
        answer.Should().BeNull();
    }

    [Fact]
    public void TryGet_SameAccountOfTheSamePortal_HasTheAnswerKept()
    {
        var memo = new AccountMemo<string>();

        var kept = memo.Keep(Portal, _account, "guest");

        kept.Should().Be("guest");
        memo.TryGet(Portal, _account, out var answer).Should().BeTrue();
        answer.Should().Be("guest");
    }

    [Fact]
    public void TryGet_SameAccountOfAnotherPortal_HasNoAnswer()
    {
        var memo = new AccountMemo<string>();
        memo.Keep(Portal, _account, "guest");

        memo.TryGet(OtherPortal, _account, out var answer).Should().BeFalse();
        answer.Should().BeNull();
    }

    [Fact]
    public void TryGet_AnotherAccountOfTheSamePortal_HasNoAnswer()
    {
        var memo = new AccountMemo<string>();
        memo.Keep(Portal, _account, "guest");

        memo.TryGet(Portal, _otherAccount, out var answer).Should().BeFalse();
        answer.Should().BeNull();
    }

    [Fact]
    public void Keep_AnotherAccount_ReplacesTheAnswerKeptBefore()
    {
        var memo = new AccountMemo<string>();
        memo.Keep(Portal, _account, "guest");

        memo.Keep(Portal, _otherAccount, "admin");

        memo.TryGet(Portal, _account, out _).Should().BeFalse();
        memo.TryGet(Portal, _otherAccount, out var answer).Should().BeTrue();
        answer.Should().Be("admin");
    }

    [Fact]
    public void TryGet_AnswerThatIsTheDefaultValue_IsStillAnAnswer()
    {
        var memo = new AccountMemo<bool>();
        memo.Keep(Portal, _account, false);

        memo.TryGet(Portal, _account, out var answer).Should().BeTrue();
        answer.Should().BeFalse();
    }

    [Fact]
    public void Keep_OutsideARequest_GivesTheAnswerBackAndKeepsNothing()
    {
        var memo = new AccountMemo<string>();

        memo.Keep(Portal, _account, "guest", inRequest: false).Should().Be("guest");

        memo.TryGet(Portal, _account, out _).Should().BeFalse();
    }

    [Fact]
    public void Keep_InARequest_KeepsTheAnswer()
    {
        var memo = new AccountMemo<string>();

        memo.Keep(Portal, _account, "guest", inRequest: true).Should().Be("guest");

        memo.TryGet(Portal, _account, out var answer).Should().BeTrue();
        answer.Should().Be("guest");
    }
}
