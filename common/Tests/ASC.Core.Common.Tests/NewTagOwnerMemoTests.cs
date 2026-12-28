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
/// <c>NewTagOwnerMemo</c>: whether an account owns a linked "new" tag is read once for a request, for that account of
/// that portal, read again after a tag was linked or when the caller asks for an answer read now, and read every
/// time in a scope without a request. A caller that has just read a linked tag of the account says so, and the
/// answer is "owns one" without a read.
/// </summary>
public class NewTagOwnerMemoTests
{
    private const int Portal = 1;
    private const int OtherPortal = 2;

    private static readonly Guid _account = new("{6A0E3C52-0D0B-4C55-8B1A-3F0F5A2C9E21}");
    private static readonly Guid _otherAccount = new("{6A0E3C52-0D0B-4C55-8B1A-3F0F5A2C9E22}");

    private readonly List<(int Portal, Guid Account)> _reads = [];

    [Fact]
    public async Task Get_SameAccountAskedAgainInARequest_IsReadOnce()
    {
        var memo = InRequest();

        (await memo.GetAsync(Portal, _account, Read(true))).Should().BeTrue();
        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeTrue("the answer of the first read is kept");

        _reads.Should().Equal((Portal, _account));
    }

    [Fact]
    public async Task Get_AskedWhileTheAnswerIsBeingRead_WaitsForThatRead()
    {
        var memo = InRequest();
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<bool> Slow(int portal, Guid account)
        {
            _reads.Add((portal, account));

            return answer.Task;
        }

        var first = memo.GetAsync(Portal, _account, Slow);
        var second = memo.GetAsync(Portal, _account, Slow);
        answer.SetResult(true);

        (await first).Should().BeTrue();
        (await second).Should().BeTrue();
        _reads.Should().Equal((Portal, _account));
    }

    [Fact]
    public async Task Get_AnotherAccountOrAnotherPortal_IsReadForIt()
    {
        var memo = InRequest();
        await memo.GetAsync(Portal, _account, Read(true));

        (await memo.GetAsync(Portal, _otherAccount, Read(false))).Should().BeFalse();
        (await memo.GetAsync(OtherPortal, _otherAccount, Read(true))).Should().BeTrue();

        _reads.Should().Equal((Portal, _account), (Portal, _otherAccount), (OtherPortal, _otherAccount));
    }

    [Fact]
    public async Task Get_WithoutARequest_IsReadEveryTime()
    {
        var memo = new NewTagOwnerMemo(new HttpContextAccessor());

        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeFalse();
        (await memo.GetAsync(Portal, _account, Read(true))).Should().BeTrue();

        _reads.Should().HaveCount(2);
    }

    [Fact]
    public async Task Get_AfterATagWasLinked_IsReadAgain()
    {
        var memo = InRequest();
        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeFalse();

        using (memo.Linking())
        {
            // an answer read while the write is under way may be the one from before it
            (await memo.GetAsync(Portal, _account, Read(false))).Should().BeFalse();
        }

        (await memo.GetAsync(Portal, _account, Read(true))).Should().BeTrue();
        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeTrue("the answer read after the write is kept");
        _reads.Should().HaveCount(3);
    }

    [Fact]
    public async Task Get_AskedToReadNow_IsReadAgainAndThatAnswerIsKept()
    {
        var memo = InRequest();
        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeFalse();

        (await memo.GetAsync(Portal, _account, Read(true), readNow: true)).Should().BeTrue("a tag was linked by another request since");
        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeTrue("the answer read last is the one kept");

        _reads.Should().HaveCount(2);
    }

    [Fact]
    public async Task Note_AccountSeenWithALinkedTag_IsAnsweredAsOwningWithoutARead()
    {
        var memo = InRequest();
        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeFalse();

        memo.Note(Portal, _account);

        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeTrue("a linked tag of the account was read since");
        _reads.Should().Equal((Portal, _account));
    }

    [Fact]
    public async Task Note_WithoutARequest_KeepsNothing()
    {
        var memo = new NewTagOwnerMemo(new HttpContextAccessor());

        memo.Note(Portal, _account);

        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeFalse();
        _reads.Should().Equal((Portal, _account));
    }

    [Fact]
    public async Task Get_ReadThatFailed_IsNotKept()
    {
        var memo = InRequest();

        var failed = () => memo.GetAsync(Portal, _account, (_, _) => throw new InvalidOperationException("no database"));
        await failed.Should().ThrowAsync<InvalidOperationException>();

        (await memo.GetAsync(Portal, _account, Read(true))).Should().BeTrue();
        (await memo.GetAsync(Portal, _account, Read(false))).Should().BeTrue();
        _reads.Should().Equal((Portal, _account));
    }

    private static NewTagOwnerMemo InRequest()
    {
        return new NewTagOwnerMemo(new HttpContextAccessor { HttpContext = new DefaultHttpContext() });
    }

    private Func<int, Guid, Task<bool>> Read(bool answer)
    {
        return async (portal, account) =>
        {
            _reads.Add((portal, account));
            await Task.Yield();

            return answer;
        };
    }
}
