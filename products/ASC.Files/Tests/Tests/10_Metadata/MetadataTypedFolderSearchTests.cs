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
// design elements, icons, logos, and text, are the property of
// Ascensio System SIA and are protected by copyright and trademark laws.
// These elements may not be used in derivative works or modified in any way
// without prior written permission from Ascensio System SIA.
//
// Pursuant to Section 7 § 3(b) of the License you must retain the original
// Product logo when distributing the program. Pursuant to Section 7 § 3(e) we
// decline to grant you any rights under trademark law for use of our trademarks.
//
// SPDX-License-Identifier: AGPL-3.0-only

namespace ASC.Files.Tests.Tests._10_Metadata;

/// <summary>
/// <c>POST /files/{folderId}/search</c>: the metadata search of a folder with the conditions as a request body, in the
/// personal section. The room and the section variants live in <see cref="MetadataTypedSearchTests"/>.
/// </summary>
[Trait("Category", "Metadata")]
public class MetadataTypedFolderSearchTests(AspireAppFixture fixture, SharedPortal shared) : MetadataApiTestBase(fixture), IClassFixture<SharedPortal>
{
    protected override SharedPortal Shared => shared;

    [Fact]
    public async Task SearchFolder_ByTemplateAlone_KeepsTheEntriesCarryingIt()
    {
        var myDocs = await GetFolderIdAsync(FolderType.USER, Owner);
        var template = await CreateTemplateAsync();
        var tagged = await CreateFile($"tagged-{Suffix()}.docx", myDocs);
        var plain = await CreateFile($"plain-{Suffix()}.docx", myDocs);
        await AssignToFileAsync(tagged.Id, template.Id);

        var content = await PollAsync(myDocs, new FolderMetadataSearch(template.Id), c => c.FileIds().Contains(tagged.Id));

        content.FileIds().Should().Equal(tagged.Id);
        content.FileIds().Should().NotContain(plain.Id);
    }

    [Fact]
    public async Task SearchFolder_WithSubFoldersFalse_KeepsTheSearchToTheDirectChildren()
    {
        var myDocs = await GetFolderIdAsync(FolderType.USER, Owner);
        var template = await CreateTemplateAsync();
        var sub = await CreateFolder("Sub " + Suffix(), myDocs);
        var atRoot = await CreateFile($"root-{Suffix()}.docx", myDocs);
        var nested = await CreateFile($"nested-{Suffix()}.docx", sub.Id);
        await AssignToFileAsync(atRoot.Id, template.Id);
        await AssignToFileAsync(nested.Id, template.Id);

        // the subtree is searched by default, so the narrowed answer below is a consequence of the flag and not of a missing file
        var whole = await PollAsync(myDocs, new FolderMetadataSearch(template.Id), c => c.FileIds().Count >= 2);
        whole.FileIds().Should().BeEquivalentTo([atRoot.Id, nested.Id]);

        var direct = await PollAsync(myDocs, new FolderMetadataSearch(template.Id, withSubFolders: false), c => c.FileIds().Contains(atRoot.Id));
        direct.FileIds().Should().Equal(atRoot.Id);
    }

    [Fact]
    public async Task SearchFolder_ByFilterValue_MatchesACustomFieldValueAndSaysWhichFieldMatched()
    {
        var myDocs = await GetFolderIdAsync(FolderType.USER, Owner);
        var needle = "metaneedle" + Suffix();
        var file = await CreateFile($"custom-{Suffix()}.docx", myDocs);
        await _metadataApi.SetFileCustomFieldsAsync(file.Id, new SetCustomFields([new CustomFieldRequest("Counterparty", needle)]), TestContext.Current.CancellationToken);

        var content = await PollAsync(myDocs, new FolderMetadataSearch(filterValue: needle), c => c.FileIds().Contains(file.Id));

        content.FileIds().Should().Equal(file.Id);

        var match = content.Files.Single().MetadataMatches.Should().ContainSingle().Which;
        match.FieldName.Should().Be("Counterparty");
        match.Value.Should().Be(needle);
        match.TemplateId.Should().BeNull("a custom field belongs to no template");
        match.FieldId.Should().BeNull();
    }

    [Fact]
    public async Task SearchFolder_WithAnUnknownTemplate_ReturnsBadRequest()
    {
        var myDocs = await GetFolderIdAsync(FolderType.USER, Owner);

        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _foldersApi.SearchFolderWithMetadataAsync(myDocs, new FolderMetadataSearch(MissingId), TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
    }

    private async Task<FolderContentResponse> PollAsync(int folderId, FolderMetadataSearch body, Func<FolderContentResponse, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);

        while (true)
        {
            var content = await _foldersApi.SearchFolderWithMetadataAsync(folderId, body, TestContext.Current.CancellationToken);

            if (until(content) || DateTime.UtcNow >= deadline)
            {
                return content;
            }

            await Task.Delay(300, TestContext.Current.CancellationToken);
        }
    }
}
