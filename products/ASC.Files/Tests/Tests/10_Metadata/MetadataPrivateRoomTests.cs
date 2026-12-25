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
/// The metadata of a private room and of its files. The portal never learns the real name of an encrypted file, and a
/// value or a custom field written to its metadata would store exactly the name the encryption hides.
/// </summary>
[Trait("Category", "Metadata")]
[Trait("Feature", "PrivacyRoom")]
public class MetadataPrivateRoomTests(AspireAppFixture fixture) : _08_Privacy.PrivateRoomContentTestBase(fixture)
{
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85235")]
    public async Task PrivateRoom_RefusesTemplatesAndValues_AndStaysWithoutMetadata()
    {
        var roomId = await OwnerRoom();
        var template = await CreateTemplateAsync();
        var fieldId = template.Fields.First().Id;

        var assign = await Assert.ThrowsAsync<ApiException>(
            async () => await _metadataApi.AssignFolderTemplatesAsync(roomId, new AssignMetadataTemplates([template.Id]), TestContext.Current.CancellationToken));

        assign.ErrorCode.Should().Be(403);

        var write = await Assert.ThrowsAsync<ApiException>(
            async () => await _metadataApi.SetFolderValuesAsync(
                roomId, new SetMetadataValues([new MetadataValueRequest(fieldId, stringValue: "secret note")]), TestContext.Current.CancellationToken));

        write.ErrorCode.Should().Be(403);

        var metadata = (await _metadataApi.GetFolderMetadataAsync(roomId, TestContext.Current.CancellationToken)).Response;

        metadata.Templates.Should().BeNullOrEmpty();
    }

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "85235")]
    public async Task FileOfAPrivateRoom_RefusesValuesAndCustomFields()
    {
        var roomId = await OwnerRoom();
        var file = await UploadBytes(roomId);

        // the premise: the portal was never told the real name, only a GUID
        var info = await GetFile(file.Id);

        info.Title.Should().MatchRegex(@"^[0-9a-f-]{36}\.[a-z]+$");

        var template = await CreateTemplateAsync();
        var fieldId = template.Fields.First().Id;

        await _metadataApi.AssignFileTemplatesAsync(file.Id, new AssignMetadataTemplates([template.Id]), TestContext.Current.CancellationToken);

        var write = await Assert.ThrowsAsync<ApiException>(
            async () => await _metadataApi.SetFileValuesAsync(
                file.Id, new SetMetadataValues([new MetadataValueRequest(fieldId, stringValue: "Q4 layoff list.xlsx")]), TestContext.Current.CancellationToken));

        write.ErrorCode.Should().Be(403);

        var custom = await Assert.ThrowsAsync<ApiException>(
            async () => await _metadataApi.SetFileCustomFieldsAsync(
                file.Id, new SetCustomFields([new CustomFieldRequest("real name", "salaries")]), TestContext.Current.CancellationToken));

        custom.ErrorCode.Should().Be(403);
    }

    private async Task<MetadataTemplateDto> CreateTemplateAsync()
    {
        var name = "Private " + Guid.NewGuid().ToString("N")[..8];

        return (await _metadataApi.CreateTemplateAsync(
            new CreateMetadataTemplateRequestDto(name, true, [new MetadataFieldRequest("Note", MetadataFieldType.String)]), TestContext.Current.CancellationToken)).Response;
    }
}
