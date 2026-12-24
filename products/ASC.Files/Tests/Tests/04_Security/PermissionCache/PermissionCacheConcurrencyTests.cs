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

namespace ASC.Files.Tests.Tests._04_Security.PermissionCache;

/// <summary>
/// Concurrent permission changes (SEC-007e). The contract names no winner between changes that touch the same subject, so for those
/// only the consistency of the end state is asserted: the owner's view of the rights and what the user can really do agree. Changes
/// to different subjects or files do not conflict: each must land, the owner's full view of every file must be exactly what was
/// granted, and none may reach another subject or file. A read racing a revoke may answer either way; its answers must be coherent,
/// and after the revoke has returned the file is closed.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "PermissionCache")]
public class PermissionCacheConcurrencyTests(AspireAppFixture fixture) : PermissionCacheTestBase(fixture)
{
    private Task<ApiResponse<FileShareArrayWrapper>> Share(int fileId, Actor to, FileShare access)
    {
        return _sharingApi.SetFileSecurityInfoWithHttpInfoAsync(
            fileId,
            new SecurityInfoSimpleRequestDto { Share = [new() { ShareTo = to.User.Id, Access = access }], Notify = false },
            TestContext.Current.CancellationToken);
    }

    /// <summary>The full view as pairs of user id and level, sorted.</summary>
    private static List<(Guid Id, FileShare? Access)> Normal(Dictionary<Guid, FileShare?> view)
    {
        return [.. view.Select(p => (p.Key, p.Value)).OrderBy(p => p.Key)];
    }

    [Fact]
    public async Task SetFileSecurityInfo_GrantsToDifferentUsersAndOnDifferentFilesSentTogether_EachLandsAndReachesNobodyElse()
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var (user, admin) = await EnrolActors();
        var markers = Enumerable.Range(1, 4).Select(n => $"<p>race {n} {stamp}</p>").ToArray();
        var files = new List<int>();

        for (var i = 0; i < markers.Length; i++)
        {
            files.Add(await HtmlInMyDocuments($"Autotest Race {i + 1} {stamp}", markers[i]));
        }

        // The starting view of every file is the same: whatever the owner's own entry is, and nobody else.
        var baseline = await SharedWith(files[3]);

        foreach (var file in files)
        {
            Normal(await SharedWith(file)).Should().Equal(Normal(baseline), "before the race: nothing is shared");
            await ExpectDenied(user, file, "before the race");
            await ExpectDenied(admin, file, "before the race");
        }

        // Act
        var results = await Task.WhenAll(
            Share(files[0], user, FileShare.Read),
            Share(files[1], admin, FileShare.Read),
            Share(files[2], user, FileShare.Read),
            Share(files[2], admin, FileShare.Read));

        // Assert
        results.Select(r => (int)r.StatusCode).Should().Equal(200, 200, 200, 200);

        List<(Guid Id, FileShare? Access)> WithGrants(params (Actor To, FileShare Access)[] grants)
        {
            var view = new Dictionary<Guid, FileShare?>(baseline);

            foreach (var grant in grants)
            {
                view[grant.To.User.Id] = grant.Access;
            }

            return Normal(view);
        }

        Normal(await SharedWith(files[0])).Should().Equal(WithGrants((user, FileShare.Read)));
        Normal(await SharedWith(files[1])).Should().Equal(WithGrants((admin, FileShare.Read)));
        Normal(await SharedWith(files[2])).Should().Equal(WithGrants((user, FileShare.Read), (admin, FileShare.Read)));
        Normal(await SharedWith(files[3])).Should().Equal(Normal(baseline), "the file nobody was granted");

        await ExpectReads(user, files[0], markers[0], "after the race");
        await ExpectDenied(user, files[1], "after the race");
        await ExpectReads(user, files[2], markers[2], "after the race");
        await ExpectDenied(user, files[3], "after the race");
        await ExpectDenied(admin, files[0], "after the race");
        await ExpectReads(admin, files[1], markers[1], "after the race");
        await ExpectReads(admin, files[2], markers[2], "after the race");
        await ExpectDenied(admin, files[3], "after the race");
    }

    [Fact]
    public async Task SetFileSecurityInfo_GrantToOneUserAndRevokeFromAnotherSentTogetherOnOneFile_BothTakeEffect()
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var (user, admin) = await EnrolActors();
        var marker = $"<p>swap {stamp}</p>";
        var fileId = await HtmlInMyDocuments($"Autotest Swap {stamp}", marker);
        var baseline = await SharedWith(fileId);
        await Grant(fileId, (admin, FileShare.Read));
        await ExpectReads(admin, fileId, marker, "before");
        await ExpectDenied(user, fileId, "before");

        // Act
        var results = await Task.WhenAll(Share(fileId, user, FileShare.Read), Share(fileId, admin, FileShare.None));

        // Assert
        results.Select(r => (int)r.StatusCode).Should().Equal(200, 200);

        // The full view: the starting entries plus the User, and no RoomAdmin.
        var expected = new Dictionary<Guid, FileShare?>(baseline) { [user.User.Id] = FileShare.Read };
        Normal(await SharedWith(fileId)).Should().Equal(Normal(expected));
        await ExpectReads(user, fileId, marker, "after");
        await ExpectDenied(admin, fileId, "after");
    }

    [Fact]
    public async Task SetFileSecurityInfo_GrantAndRevokeOfTheSameUserSentTogether_LeaveAStateTheOwnersViewAndTheUsersAccessAgreeOn()
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var (user, _) = await EnrolActors();
        var marker = $"<p>same {stamp}</p>";
        var fileId = await HtmlInMyDocuments($"Autotest Same {stamp}", marker);
        var baseline = await SharedWith(fileId);
        baseline.Should().NotContainKey(user.User.Id);
        await ExpectDenied(user, fileId, "before");

        // Act
        var results = await Task.WhenAll(Share(fileId, user, FileShare.Read), Share(fileId, user, FileShare.None));

        // Assert - no winner is required: the end state is "granted" or "not granted", and the user's real access matches it,
        // checked twice with the ACL read again in between.
        results.Select(r => (int)r.StatusCode).Should().Equal(200, 200);

        var noGrant = Normal(baseline);
        var granted = Normal(new Dictionary<Guid, FileShare?>(baseline) { [user.User.Id] = FileShare.Read });

        for (var round = 1; round <= 2; round++)
        {
            var view = Normal(await SharedWith(fileId));
            var isGranted = view.SequenceEqual(granted);
            (isGranted || view.SequenceEqual(noGrant)).Should().BeTrue($"round {round}: the owner's view is one of the two end states");

            if (isGranted)
            {
                await ExpectReads(user, fileId, marker, $"round {round}: granted");
            }
            else
            {
                await ExpectDenied(user, fileId, $"round {round}: not granted");
            }
        }
    }

    [Fact]
    public async Task SetFileSecurityInfo_ReadsRacingARevoke_AreCoherentTheIndependentFileIsReadInFullAndTheFileIsClosedOnceTheRevokeHasReturned()
    {
        // Arrange
        var stamp = Guid.NewGuid().ToString("N")[..10];
        var (user, _) = await EnrolActors();
        var marker = $"<p>read {stamp}</p>";
        var other = $"<p>other {stamp}</p>";
        var fileId = await HtmlInMyDocuments($"Autotest Read Race {stamp}", marker);
        var otherId = await HtmlInMyDocuments($"Autotest Read Other {stamp}", other);
        await Grant(fileId, (user, FileShare.Read));
        await Grant(otherId, (user, FileShare.Read));
        await ExpectReads(user, fileId, marker, "before");
        await ExpectReads(user, otherId, other, "before");

        // Act
        var revoke = Share(fileId, user, FileShare.None);
        var read1 = ReadAs(user, fileId);
        var read2 = ReadAs(user, fileId);
        var readOther = ReadAs(user, otherId);
        await Task.WhenAll(revoke, read1, read2, readOther);

        // Assert
        ((int)(await revoke).StatusCode).Should().Be(200, "the revoke is accepted");

        foreach (var (read, label) in new[] { (await read1, "racing read 1"), (await read2, "racing read 2") })
        {
            // Before or after the revoke took effect, each call answers 200 or 403.
            read.InfoStatus.Should().BeOneOf([200, 403], $"{label}: getFileInfo");
            read.UriStatus.Should().BeOneOf([200, 403], $"{label}: getPresignedUri");

            if (read.UriStatus == 200)
            {
                // An address that was issued must serve the file's own bytes.
                read.DownloadStatus.Should().Be(200, $"{label}: download");
                read.Content.Should().Be(marker, $"{label}: bytes");
            }
            else
            {
                read.DownloadStatus.Should().BeNull($"{label}: no download");
                read.Content.Should().BeNull($"{label}: no bytes");
            }
        }

        // The independent file is read in full whatever happened next to it.
        var independent = await readOther;
        independent.InfoStatus.Should().Be(200, "the other file: getFileInfo");
        independent.UriStatus.Should().Be(200, "the other file: getPresignedUri");
        independent.DownloadStatus.Should().Be(200, "the other file: download");
        independent.Content.Should().Be(other, "the other file's bytes");

        await ExpectDenied(user, fileId, "after the revoke returned");
        await ExpectReads(user, otherId, other, "the other file after");
        (await SharedWith(fileId)).Should().NotContainKey(user.User.Id);
        (await SharedWith(otherId))[user.User.Id].Should().Be(FileShare.Read);
    }
}
