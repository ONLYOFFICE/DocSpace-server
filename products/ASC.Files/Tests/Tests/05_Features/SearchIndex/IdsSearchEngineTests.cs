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

namespace ASC.Files.Tests.Tests._05_Features.SearchIndex;

/// <summary>
/// What the OpenSearch of the stack answers to the request of a search for ids, on the indexes the services create for
/// files and folders: a hit carries the id in <c>fields</c> and neither <c>_id</c> nor <c>_source</c>, and the field is an
/// integer of the mapping. The request is the one <c>FactoryIndexerSelectIdsTests</c> pins, here with a term on the id as
/// its query.
/// </summary>
[Trait("Category", "Search")]
[Trait("Feature", "Files")]
public class IdsSearchEngineTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task IdsRequest_OnTheIndexesOfFilesAndFolders_IsAnsweredWithTheIdAlone()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await _filesClient.Authenticate(Owner);

        var folder = await CreateFolderInMy("Autotest ids search", Owner);
        var file = await _06_Operations.OperationFileBytes.UploadAsync(_filesOperationsApi, folder.Id, "Autotest ids search.docx", FileContentSearchTests.Docx("One paragraph."), true, ct);

        using var engine = Fixture.CreateSearchEngineClient();
        var filesIndex = new ASC.Files.Core.EF.DbFile().IndexName;
        var foldersIndex = new ASC.Files.Core.EF.DbFolder().IndexName;

        // Act: the entries reach the index after the calls have answered
        var fileHit = await FindAsync(engine, filesIndex, file.File.Id, ct);
        var folderHit = await FindAsync(engine, foldersIndex, folder.Id, ct);
        var fileIdMapping = await IdMappingAsync(engine, filesIndex, ct);
        var folderIdMapping = await IdMappingAsync(engine, foldersIndex, ct);

        // Assert
        fileHit.Should().Be(IdAlone(file.File.Id));
        folderHit.Should().Be(IdAlone(folder.Id));
        fileIdMapping.Should().Be("""{"type":"integer"}""");
        folderIdMapping.Should().Be("""{"type":"integer"}""");
    }

    // The first hit of the search for ids, without what every hit carries whatever was asked for (the index and the
    // score), or null when the index holds no document with the id at the deadline.
    private static async Task<string?> FindAsync(HttpClient engine, string index, int id, CancellationToken ct)
    {
        var request = """{"_source":false,"stored_fields":["_none_"],"docvalue_fields":["id"],"query":{"term":{"id":{"value":"""
            + id.ToString(CultureInfo.InvariantCulture)
            + "}}}}";
        var deadline = DateTime.UtcNow.AddSeconds(60);

        while (true)
        {
            using var content = new StringContent(request, Encoding.UTF8, "application/json");
            using var answer = await engine.PostAsync($"{index}/_search", content, ct);

            if (answer.StatusCode == HttpStatusCode.OK)
            {
                var hits = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("hits").GetProperty("hits");

                if (hits.GetArrayLength() > 0)
                {
                    var rest = hits[0].EnumerateObject()
                        .Where(property => property.Name is not ("_index" or "_score"))
                        .Select(property => $"\"{property.Name}\":{property.Value.GetRawText()}");

                    return "{" + string.Join(",", rest) + "}";
                }
            }

            if (DateTime.UtcNow >= deadline)
            {
                return null;
            }

            await Task.Delay(500, ct);
        }
    }

    private static string IdAlone(int id)
    {
        return """{"fields":{"id":[""" + id.ToString(CultureInfo.InvariantCulture) + "]}}";
    }

    private static async Task<string> IdMappingAsync(HttpClient engine, string index, CancellationToken ct)
    {
        using var answer = await engine.GetAsync($"{index}/_mapping/field/id", ct);
        var mapping = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(ct)).RootElement;

        return mapping.GetProperty(index).GetProperty("mappings").GetProperty("id").GetProperty("mapping").GetProperty("id").GetRawText();
    }
}
