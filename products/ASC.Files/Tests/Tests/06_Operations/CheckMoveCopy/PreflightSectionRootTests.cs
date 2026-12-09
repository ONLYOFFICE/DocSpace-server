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

namespace ASC.Files.Tests.Tests._06_Operations.CheckMoveCopy;

/// <summary>
/// The section roots (Rooms, Forms, AI agents) as the destination of a preflight: the real copy refuses them with 403
/// and creates nothing, and both preflights answer the same.
/// </summary>
[Trait("Category", "Operations")]
public class PreflightSectionRootTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Theory]
    [InlineData(FolderType.VirtualRooms, false)]
    [InlineData(FolderType.VirtualRooms, true)]
    [InlineData(FolderType.Forms, false)]
    [InlineData(FolderType.Forms, true)]
    [InlineData(FolderType.LegacyAiAgents, false)]
    [InlineData(FolderType.LegacyAiAgents, true)]
    public async Task Preflight_SectionRootAsDestination_IsRefusedWith403LikeTheRealCopy(FolderType rootType, bool destFolderCheck)
    {
        // Arrange
        await _filesClient.Authenticate(Owner);
        var myDocs = await GetUserFolderIdAsync(Owner);
        var file = await CreateFile("Autotest Root Probe.docx", myDocs);

        var roots = (await _foldersApi.GetRootFoldersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        var rootId = roots.Single(r => r.Current.RootFolderType == rootType).Current.Id;
        rootId.Should().BeGreaterThan(0);

        // Premise: the real operation refuses this destination
        var copy = await Assert.ThrowsAsync<ApiException>(
            async () => await _filesOperationsApi.CopyBatchItemsAsync(
                new BatchRequestDto
                {
                    DestFolderId = new BatchRequestDtoAllOfDestFolderId(rootId),
                    ConflictResolveType = FileConflictResolveType.Skip,
                    FileIds = [new BatchRequestDtoAllOfFileIds(file.Id)],
                    FolderIds = [],
                    DeleteAfter = false
                },
                TestContext.Current.CancellationToken));
        copy.ErrorCode.Should().Be(403);

        // Act
        var fileIds = new List<string> { file.Id.ToString(CultureInfo.InvariantCulture) };
        var rootText = rootId.ToString(CultureInfo.InvariantCulture);

        var preflight = await Assert.ThrowsAsync<ApiException>(async () =>
        {
            if (destFolderCheck)
            {
                await _filesOperationsApi.CheckMoveOrCopyDestFolderAsync(fileIds: fileIds, destFolderId: rootText, cancellationToken: TestContext.Current.CancellationToken);
            }
            else
            {
                await _filesOperationsApi.CheckMoveOrCopyBatchItemsAsync(fileIds: fileIds, destFolderId: rootText, cancellationToken: TestContext.Current.CancellationToken);
            }
        });

        // Assert - the preflight used to disagree with the real copy on the section roots
        preflight.ErrorCode.Should().Be(403);
    }
}
