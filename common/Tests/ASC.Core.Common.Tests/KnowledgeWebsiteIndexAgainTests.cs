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
/// <see cref="VectorizationHelper.CanIndexKnowledgeWebsiteAgain"/>: a failed website may be indexed again, one in
/// progress only while no task holds its heartbeat, a completed one never.
/// <see cref="VectorizationHelper.GetKnowledgeWebsitesToIndexAgainAsync"/> decides so for each website of a list. The integration suite cannot hold a
/// heartbeat at the moment of a call, so the held case is decided here.
/// </summary>
public class KnowledgeWebsiteIndexAgainTests
{
    [Theory]
    [InlineData(VectorizationStatus.Failed, false, true)]
    [InlineData(VectorizationStatus.Failed, true, true)]
    [InlineData(VectorizationStatus.InProgress, false, true)]
    [InlineData(VectorizationStatus.InProgress, true, false)]
    [InlineData(VectorizationStatus.Completed, false, false)]
    [InlineData(VectorizationStatus.Completed, true, false)]
    public void CanIndexKnowledgeWebsiteAgain_ByStatusAndHeldTask(VectorizationStatus status, bool taskAlive, bool expected)
    {
        VectorizationHelper.CanIndexKnowledgeWebsiteAgain(status, taskAlive).Should().Be(expected);
    }

    [Fact]
    public async Task GetKnowledgeWebsitesToIndexAgain_ATaskHoldsOneOfThem_LeavesOutItAndTheCompletedOne()
    {
        const int failed = 3_000_001;
        const int completed = 3_000_002;
        const int held = 3_000_003;
        const int stopped = 3_000_004;
        await using var run = await new InMemoryHeartBeatFactory().CreateAsync(KnowledgeWebsiteVectors.GetHeartBeatKey(held), TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

        var toIndex = await new VectorizationHelper(new InMemoryHeartBeatMonitor()).GetKnowledgeWebsitesToIndexAgainAsync(
        [
            Website(failed, VectorizationStatus.Failed),
            Website(completed, VectorizationStatus.Completed),
            Website(held, VectorizationStatus.InProgress),
            Website(stopped, VectorizationStatus.InProgress)
        ]);

        toIndex.Should().BeEquivalentTo([failed, stopped]);
    }

    private static KnowledgeWebsite Website(int id, VectorizationStatus status)
    {
        return new KnowledgeWebsite(id, 5, "https://example.com/", "Example", Guid.Empty, DateTime.UnixEpoch, status);
    }
}
