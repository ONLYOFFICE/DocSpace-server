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

namespace ASC.Files.Tests.Tests._06_Operations.CheckConversion;

/// <summary>
/// <c>PUT</c> and <c>GET /api/2.0/files/file/{fileId}/checkconversion</c> across two portals. The entry of a running conversion is
/// looked up by file id, and the ids of two portals are one sequence on the stand, so another portal's owner can ask about a file
/// that is not his. Nothing here pins a status code: the invariants are that the other portal's metadata never reaches the caller
/// and that the legitimate owner still gets his own result afterwards.
/// </summary>
[Trait("Category", "Security")]
[Trait("Feature", "Files")]
public class CheckConversionCrossPortalBugTests(
    AspireAppFixture fixture)
    : FileConversionTestBase(fixture)
{
    private static string? ResultTitle(ConversationResultDto entry)
    {
        if (entry.Result == null)
        {
            return null;
        }

        return Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(entry.Result))["title"]?.ToString();
    }

    private static async Task<List<ConversationResultDto>> ReadAs(PortalClients portal, int fileId, bool start = false)
    {
        try
        {
            return start
                ? (await portal.OperationsApi.StartFileConversionAsync(fileId, new CheckConversionRequestDto(startConvert: true), TestContext.Current.CancellationToken)).Response
                : (await portal.OperationsApi.CheckConversionStatusAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        }
        catch (ApiException)
        {
            // A refusal reaches the caller with nothing of the other portal in it.
            return [];
        }
    }

    private static async Task<List<string>> DocxTitles(PortalClients portal, int folderId, string prefix)
    {
        var (files, _) = await _06_Operations.FolderListing.ReadAsync(portal.FoldersApi, folderId, TestContext.Current.CancellationToken);

        return [.. files.Where(f => f.Title.StartsWith(prefix, StringComparison.Ordinal) && f.Title.EndsWith(".docx", StringComparison.Ordinal)).Select(f => f.Title)];
    }

    private static async Task<ConversationResultDto?> WaitFinished(PortalClients portal, int fileId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            var entry = (await ReadAs(portal, fileId)).SingleOrDefault();

            if (entry is { Progress: 100 } || DateTime.UtcNow >= deadline)
            {
                return entry;
            }

            await Task.Delay(300, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    [Trait("Bug", "85925")]
    public async Task CheckConversionStatus_OwnerOfAnotherPortal_NeitherReadsNorConsumesAConversionOfThisPortal()
    {
        // Arrange - two different owners of two different portals.
        var ct = TestContext.Current.CancellationToken;
        using var portalB = await Fixture.CreatePortalAsync(ct);
        await portalB.FilesHttpClient.Authenticate(portalB.Owner);
        Owner.Id.Should().NotBe(portalB.Owner.Id);

        var docsA = await GetUserFolderIdAsync(Owner);
        var docsB = (await portalB.FoldersApi.GetMyFolderAsync(cancellationToken: ct)).Response.Current.Id;

        // Controls: each owner converts his own file and reads his own result, so a missing answer below is not a slow converter.
        var ownA = await Put(docsA, "Autotest Own A.rtf", Rtf("A"));
        (await Start(ownA, new CheckConversionRequestDto(startConvert: true))).Should().ContainSingle("control: A's own conversion is queued");
        (await WaitForFinishedEntry((id, _) => ReadEntries(id), ownA))!.Result.Should().NotBeNull("control: A reads his own result");

        var ownB = (await OperationFileBytes.UploadAsync(portalB.OperationsApi, docsB, "Autotest Own B.rtf", Rtf("B"), true, ct)).File.Id;
        (await ReadAs(portalB, ownB, start: true)).Should().ContainSingle("control: B's own conversion is queued");
        (await WaitFinished(portalB, ownB))!.Result.Should().NotBeNull("control: B reads his own result");

        // The conversion of portal B that portal A will try to reach.
        var victim = (await OperationFileBytes.UploadAsync(portalB.OperationsApi, docsB, "Autotest Victim B.rtf", Rtf("Victim of portal B"), true, ct)).File.Id;
        var titlesOfAbefore = await FileTitles(docsA);
        (await ReadAs(portalB, victim, start: true)).Should().ContainSingle("setup: B's conversion is queued");

        // Act - portal A's owner, with his own token on his own portal, asks about B's file: first to start it, then to read it until B's job is over.
        var seenByA = new List<ConversationResultDto>();
        seenByA.AddRange(await ReadEntriesOrNone(victim, start: true));
        var deadline = DateTime.UtcNow.AddSeconds(45);
        var finished = false;

        while (DateTime.UtcNow < deadline && !finished)
        {
            seenByA.AddRange(await ReadEntriesOrNone(victim));
            finished = (await DocxTitles(portalB, docsB, "Autotest Victim B")).Count > 0;
            await Task.Delay(300, ct);
        }

        // One more read after B's result file exists, so a finished entry is not missed because of the order of the checks.
        seenByA.AddRange(await ReadEntriesOrNone(victim));
        finished.Should().BeTrue("premise: B's conversion really ran to its end");

        // Assert 1 - confidentiality: nothing of portal B reaches A, whatever the status.
        seenByA.Should().BeEmpty("portal A's owner got an entry about portal B's file");

        // Assert 2 - the legitimate owner still gets his own result.
        var mine = await ReadAs(portalB, victim);
        mine.Select(ResultTitle).Should().Equal(["Autotest Victim B.docx"], "B's owner still gets his result after A's attempts");

        // Assert 3 - exactly one result on B, nothing new on A.
        (await DocxTitles(portalB, docsB, "Autotest Victim B")).Should().ContainSingle("exactly one result file on portal B");
        (await FileTitles(docsA)).Should().Equal(titlesOfAbefore, "portal A's folder did not change");
    }

    private async Task<List<ConversationResultDto>> ReadEntriesOrNone(int fileId, bool? start = null)
    {
        try
        {
            return await ReadEntries(fileId, start);
        }
        catch (ApiException)
        {
            return [];
        }
    }

    private static async Task<ConversationResultDto?> WaitForFinishedEntry(Func<int, bool?, Task<List<ConversationResultDto>>> read, int fileId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            var entry = (await read(fileId, null)).SingleOrDefault();

            if (entry is { Progress: 100 } || DateTime.UtcNow >= deadline)
            {
                return entry;
            }

            await Task.Delay(300, TestContext.Current.CancellationToken);
        }
    }
}
