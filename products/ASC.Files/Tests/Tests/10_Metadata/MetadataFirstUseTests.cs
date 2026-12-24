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
/// Covers what a portal answers before its first template or custom field: a listing and a text search of such a portal
/// skip the metadata queries, and the first template or custom field must end that, or what is assigned after it stays
/// invisible. Every test needs a portal that has never had a template, so the class keeps a portal per test.
/// </summary>
[Trait("Category", "Metadata")]
public class MetadataFirstUseTests(AspireAppFixture fixture) : MetadataApiTestBase(fixture)
{
    [Fact]
    public async Task Flag_OnAPortalWithoutTemplates_IsFalseNotAbsent()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("No templates " + Suffix());
        var file = await CreateFile("Plain.docx", room.Id);
        var folder = await CreateFolder("Plain", room.Id);

        // a portal without a single template skips the metadata queries of the listing, and the flag must still be there:
        // an absent flag means "not computed in this response", which a client cannot read as "nothing to fill"
        (await ListedFlagAsync(room.Id, file.Id, FileEntryType.File)).Should().BeFalse();
        (await ListedFlagAsync(room.Id, folder.Id, FileEntryType.Folder)).Should().BeFalse();
        (await InfoFlagAsync(file.Id, FileEntryType.File)).Should().BeFalse();
        (await InfoFlagAsync(folder.Id, FileEntryType.Folder)).Should().BeFalse();
        (await MetadataFlagAsync(file.Id, FileEntryType.File)).Should().BeFalse();
        (await MetadataFlagAsync(folder.Id, FileEntryType.Folder)).Should().BeFalse();
    }

    [Fact]
    public async Task Folders_ListedBeforeTheFirstTemplate_ReportTheTemplateAssignedAfterwards()
    {
        await _filesClient.Authenticate(Owner);

        var suffix = Guid.NewGuid().ToString()[..8];
        var room = await CreateCustomRoom($"Fresh {suffix}");
        var folder = await CreateFolder($"Folder {suffix}", room.Id);

        // a listing of a tenant without templates skips the metadata queries and remembers that there is nothing to
        // ask for; the first template must drop that memory, or the assignments made after it stay invisible
        var before = await _foldersApi.GetFolderContentWithMetadataAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken);
        before.Folders.Should().ContainSingle().Which.AssignedMetadataTemplates.Should().BeNullOrEmpty();

        var template = await CreateTemplateAsync([new MetadataFieldRequest("Client", MetadataFieldType.String)], "Late " + suffix);
        await _metadataApi.AssignFolderTemplatesAsync(folder.Id, new AssignMetadataTemplates([template.Id], cascade: false), TestContext.Current.CancellationToken);

        var after = await _foldersApi.GetFolderContentWithMetadataAsync(room.Id, cancellationToken: TestContext.Current.CancellationToken);
        after.Folders.Should().ContainSingle().Which.AssignedMetadataTemplates.Should().Contain(template.Id);
    }

    [Fact]
    public async Task Folders_SearchedByTextBeforeTheFirstCustomField_FindTheValueSetAfterwards()
    {
        await _filesClient.Authenticate(Owner);

        var suffix = Guid.NewGuid().ToString()[..8];
        var room = await CreateCustomRoom($"Fresh {suffix}");
        var folder = await CreateFolder($"Folder {suffix}", room.Id);
        var marker = "Marker" + suffix;

        // a text search of a tenant without custom fields skips the metadata part and remembers that there is nothing
        // to look at; the first custom field creates the system template and must drop that memory
        var before = await _foldersApi.GetFolderContentWithMetadataAsync(room.Id, filterValue: marker, cancellationToken: TestContext.Current.CancellationToken);
        before.Folders.Should().BeEmpty();

        await _metadataApi.SetFolderCustomFieldsAsync(folder.Id, new SetCustomFields([new CustomFieldRequest("Reference", marker)]), TestContext.Current.CancellationToken);

        var after = await PollByTextAsync(room.Id, marker, expectedFolders: [folder.Id]);
        after.FolderIds().Should().Equal(folder.Id);
    }

    /// <summary>
    /// Requests the folder content by text until the expected folders are returned; the retry only absorbs the indexing lag.
    /// </summary>
    private async Task<FolderContentResponse> PollByTextAsync(int roomId, string text, int[] expectedFolders)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        while (true)
        {
            var content = await _foldersApi.GetFolderContentWithMetadataAsync(roomId, filterValue: text, cancellationToken: TestContext.Current.CancellationToken);

            if (content.FolderIds().Order().SequenceEqual(expectedFolders.Order()) || deadline.IsCancellationRequested)
            {
                return content;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
