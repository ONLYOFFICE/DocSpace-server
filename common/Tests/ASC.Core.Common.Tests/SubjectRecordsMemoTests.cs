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
/// <c>SubjectRecordsMemo</c>: the share records of the subjects of an account are read once for the listings of a
/// request, a part of the subjects is answered from that read, a write of share records makes the next listing read
/// again, and a scope without a request keeps nothing.
/// </summary>
public class SubjectRecordsMemoTests
{
    private const int Portal = 1;
    private const int OtherPortal = 2;

    private static readonly Guid _user = new("{6A0E3C52-0D0B-4C55-8B1A-3F0F5A2C9E31}");
    private static readonly Guid _group = new("{6A0E3C52-0D0B-4C55-8B1A-3F0F5A2C9E32}");
    private static readonly Guid _link = new("{6A0E3C52-0D0B-4C55-8B1A-3F0F5A2C9E33}");

    private readonly List<Guid[]> _reads = [];

    [Fact]
    public async Task Get_SameSubjectsAgainInARequest_AreReadOnceAndGivenAsTheSameList()
    {
        var memo = InRequest();

        var first = await memo.GetAsync(Portal, [_user, _group], Read);
        var second = await memo.GetAsync(Portal, [_group, _user], Read);

        _reads.Should().ContainSingle();
        second.Should().BeSameAs(first);
        first.Select(r => r.Subject).Should().BeEquivalentTo([_user, _group]);
    }

    [Fact]
    public async Task Get_PartOfTheSubjectsOfTheKeptRead_IsAnsweredFromItWithTheirRecordsOnly()
    {
        var memo = InRequest();
        var all = await memo.GetAsync(Portal, [_user, _group, _link], Read);

        var withoutLinks = await memo.GetAsync(Portal, [_user, _group], Read);

        _reads.Should().ContainSingle();
        withoutLinks.Should().Equal(all.Where(r => r.Subject != _link), (a, b) => ReferenceEquals(a, b));
        withoutLinks.Should().HaveCount(2);
    }

    [Fact]
    public async Task Get_SubjectsTheKeptReadDoesNotCover_AreReadAndKeptInItsPlace()
    {
        var memo = InRequest();
        await memo.GetAsync(Portal, [_user, _group], Read);

        var withLinks = await memo.GetAsync(Portal, [_user, _group, _link], Read);
        var again = await memo.GetAsync(Portal, [_user, _group], Read);

        _reads.Should().HaveCount(2);
        withLinks.Select(r => r.Subject).Should().BeEquivalentTo([_user, _group, _link]);
        again.Should().Equal(withLinks.Where(r => r.Subject != _link), (a, b) => ReferenceEquals(a, b));
    }

    [Fact]
    public async Task Get_AskedWhileTheRecordsAreBeingRead_WaitsForThatRead()
    {
        var memo = InRequest();
        var answer = new TaskCompletionSource<List<ASC.Files.Core.Security.FileShareRecord<string>>>(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<List<ASC.Files.Core.Security.FileShareRecord<string>>> Slow(HashSet<Guid> subjects)
        {
            _reads.Add(subjects.ToArray());

            return answer.Task;
        }

        var first = memo.GetAsync(Portal, [_user, _group], Slow);
        var second = memo.GetAsync(Portal, [_user], Slow);
        answer.SetResult(Records(_user, _group));

        (await first).Should().HaveCount(2);
        (await second).Should().ContainSingle().Which.Subject.Should().Be(_user);
        _reads.Should().ContainSingle();
    }

    [Fact]
    public async Task Get_SameSubjectsOfAnotherPortal_AreRead()
    {
        var memo = InRequest();
        await memo.GetAsync(Portal, [_user], Read);

        await memo.GetAsync(OtherPortal, [_user], Read);

        _reads.Should().HaveCount(2);
    }

    [Fact]
    public async Task Get_WithoutARequest_IsReadEveryTimeAndNothingIsKept()
    {
        var memo = new SubjectRecordsMemo(new HttpContextAccessor());

        var first = await memo.GetAsync(Portal, [_user], Read);
        var second = await memo.GetAsync(Portal, [_user], Read);

        _reads.Should().HaveCount(2);
        second.Should().NotBeSameAs(first);
        memo.Find(Portal, [_user]).Should().BeNull();
    }

    [Fact]
    public async Task Get_AfterAWriteOfShareRecords_IsReadAgain()
    {
        var memo = InRequest();
        await memo.GetAsync(Portal, [_user], Read);

        using (memo.Writing())
        {
            memo.Find(Portal, [_user]).Should().BeNull("the write may change the records");
            await memo.GetAsync(Portal, [_user], Read);
        }

        memo.Find(Portal, [_user]).Should().BeNull("a read made while the write was under way may lack its result");
        await memo.GetAsync(Portal, [_user], Read);
        await memo.GetAsync(Portal, [_user], Read);
        _reads.Should().HaveCount(3);
    }

    [Fact]
    public async Task Get_ReadThatFailed_IsNotKept()
    {
        var memo = InRequest();

        var failed = () => memo.GetAsync(Portal, [_user], _ => throw new InvalidOperationException("no database"));
        await failed.Should().ThrowAsync<InvalidOperationException>();

        memo.Find(Portal, [_user]).Should().BeNull();
        (await memo.GetAsync(Portal, [_user], Read)).Should().ContainSingle();
        _reads.Should().ContainSingle();
    }

    [Fact]
    public async Task Get_SubjectsChangedByTheCallerAfterwards_DoNotChangeWhatTheKeptReadCovers()
    {
        var memo = InRequest();
        var subjects = new HashSet<Guid> { _user };
        await memo.GetAsync(Portal, subjects, Read);

        subjects.Add(_link);

        memo.Find(Portal, [_link]).Should().BeNull("the kept read asked for the first subject only");
    }

    [Fact]
    public async Task Find_SubjectsOfTheKeptRead_GivesTheirRecordsWithoutARead()
    {
        var memo = InRequest();
        var all = await memo.GetAsync(Portal, [_user, _group, _link], Read);

        var found = await memo.Find(Portal, new List<Guid> { _group, _user, _group });

        found.Should().Equal(all.Where(r => r.Subject != _link), (a, b) => ReferenceEquals(a, b));
        _reads.Should().ContainSingle();
    }

    [Fact]
    public async Task Find_NothingKeptOrSubjectsNotCoveredOrAnotherPortal_IsNull()
    {
        var memo = InRequest();
        memo.Find(Portal, [_user]).Should().BeNull();

        await memo.GetAsync(Portal, [_user], Read);

        memo.Find(Portal, [_user, _link]).Should().BeNull();
        memo.Find(OtherPortal, [_user]).Should().BeNull();
        _reads.Should().ContainSingle();
    }

    private static SubjectRecordsMemo InRequest()
    {
        return new SubjectRecordsMemo(new HttpContextAccessor { HttpContext = new DefaultHttpContext() });
    }

    private async Task<List<ASC.Files.Core.Security.FileShareRecord<string>>> Read(HashSet<Guid> subjects)
    {
        _reads.Add(subjects.ToArray());
        await Task.Yield();

        return Records(subjects.ToArray());
    }

    private static List<ASC.Files.Core.Security.FileShareRecord<string>> Records(params Guid[] subjects)
    {
        return subjects.Select(subject => new ASC.Files.Core.Security.FileShareRecord<string> { TenantId = Portal, EntryId = "7", Subject = subject }).ToList();
    }
}
