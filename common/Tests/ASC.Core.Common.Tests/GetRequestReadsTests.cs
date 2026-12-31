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

/// <summary>What <see cref="GetRequestReads"/> keeps, and that it keeps nothing outside a GET request.</summary>
public class GetRequestReadsTests
{
    private int _reads;

    [Fact]
    public async Task GetAsync_SameKeyInAGetRequest_ReadsOnce()
    {
        var kept = In("GET");

        (await kept.GetAsync("a", ReadAsync)).Should().Be(1);
        (await kept.GetAsync("a", ReadAsync)).Should().Be(1);
    }

    /// <summary>A change one caller makes in a kept answer is seen by the next: the answer is the same object.</summary>
    [Fact]
    public async Task GetAsync_SameKeyInAGetRequest_GivesTheSameObject()
    {
        var kept = In("GET");

        var first = await kept.GetAsync("a", () => Task.FromResult(new List<int> { 1 }));
        var second = await kept.GetAsync("a", () => Task.FromResult(new List<int> { 2 }));

        second.Should().BeSameAs(first);
    }

    [Fact]
    public async Task GetAsync_NullAnswer_IsKeptToo()
    {
        var kept = In("GET");

        for (var i = 0; i < 2; i++)
        {
            (await kept.GetAsync("a", () =>
            {
                _reads++;

                return Task.FromResult<string?>(null);
            })).Should().BeNull();
        }

        _reads.Should().Be(1);
    }

    [Fact]
    public async Task GetAsync_AnotherKey_ReadsAgain()
    {
        var kept = In("GET");

        await kept.GetAsync(("a", 1), ReadAsync);
        (await kept.GetAsync(("a", 2), ReadAsync)).Should().Be(2);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData(null)]
    public async Task GetAsync_OutsideAGetRequest_ReadsEveryTime(string? method)
    {
        var kept = In(method);

        await kept.GetAsync("a", ReadAsync);
        (await kept.GetAsync("a", ReadAsync)).Should().Be(2);
    }

    [Fact]
    public async Task GetAsync_CallersAtTheSameTime_WaitForOneRead()
    {
        var kept = In("GET");
        var gate = new TaskCompletionSource<int>();
        Func<Task<int>> read = () =>
        {
            _reads++;

            return gate.Task;
        };

        var first = kept.GetAsync("a", read);
        var second = kept.GetAsync("a", read);
        gate.SetResult(7);

        (await first).Should().Be(7);
        (await second).Should().Be(7);
        _reads.Should().Be(1);
    }

    [Fact]
    public async Task GetAsync_ReadThatFailed_IsNotKept()
    {
        var kept = In("GET");

        await FluentActions.Awaiting(() => kept.GetAsync<int>("a", () => throw new InvalidOperationException())).Should().ThrowAsync<InvalidOperationException>();
        (await kept.GetAsync("a", ReadAsync)).Should().Be(1);
    }

    private Task<int> ReadAsync()
    {
        return Task.FromResult(++_reads);
    }

    private static GetRequestReads In(string? method)
    {
        var accessor = new HttpContextAccessor();

        if (method != null)
        {
            accessor.HttpContext = new DefaultHttpContext();
            accessor.HttpContext.Request.Method = method;
        }

        return new GetRequestReads(accessor);
    }
}
