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
/// <c>POST /files/rooms/search</c>: the metadata search of the rooms with the conditions as a request body. The
/// conditions that ride a text search or the listing live in <see cref="RoomsMetadataSearchTests"/>.
/// </summary>
/// <remarks>
/// The conditions and filterValue are narrowed by the metadata index first, so a value written a moment ago can still be
/// missing from it: those searches are polled on a deadline.
/// </remarks>
[Trait("Category", "Metadata")]
public class MetadataTypedRoomsSearchTests(AspireAppFixture fixture) : MetadataApiTestBase(fixture)
{
    private const string StageField = "Stage";
    private const string AmountField = "Amount";

    [Fact]
    public async Task SearchRooms_ByTemplateAlone_KeepsTheRoomsCarryingIt()
    {
        var data = await ArrangeAsync();
        var withTemplate = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Stage, "Draft", null));
        var without = await CreateCustomRoom("Plain " + Suffix());

        var rooms = await SearchAsync(new RoomsMetadataSearchRequestDto(metadataTemplateId: data.TemplateId), r => r.RoomIds().Contains(withTemplate));

        rooms.RoomIds().Should().Equal(withTemplate);
        rooms.RoomIds().Should().NotContain(without.Id);
    }

    [Fact]
    public async Task SearchRooms_ByStringCondition_KeepsOnlyTheRoomHoldingTheValue()
    {
        var data = await ArrangeAsync();
        var draft = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Stage, "Draft", null));
        var signed = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Stage, "Signed", null));

        var rooms = await SearchAsync(
            new RoomsMetadataSearchRequestDto(data.TemplateId, [new MetadataFilterConditionRequest(fieldId: data.Stage, op: "eq", value: "Draft")]),
            r => r.RoomIds().Contains(draft));

        rooms.RoomIds().Should().NotContain(signed);
        rooms.Total.Should().Be(1);
    }

    [Fact]
    public async Task SearchRooms_WithTwoConditions_CombinesThemWithAnd()
    {
        var data = await ArrangeAsync();
        var both = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Stage, "Draft", null), (data.Amount, null, 10));
        var stageOnly = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Stage, "Draft", null), (data.Amount, null, 99));

        var rooms = await SearchAsync(
            new RoomsMetadataSearchRequestDto(data.TemplateId,
            [
                new MetadataFilterConditionRequest(fieldId: data.Stage, op: "eq", value: "Draft"),
                new MetadataFilterConditionRequest(fieldId: data.Amount, op: "eq", value: "10")
            ]),
            r => r.RoomIds().Contains(both));

        rooms.RoomIds().Should().NotContain(stageOnly, "satisfying the first condition and failing the second is not enough");
    }

    [Fact]
    public async Task SearchRooms_ByNumberRange_KeepsTheRoomsWithinTheBounds()
    {
        var data = await ArrangeAsync();
        var inside = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Amount, null, 15));
        var below = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Amount, null, 5));
        var above = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Amount, null, 500));

        var rooms = await SearchAsync(
            new RoomsMetadataSearchRequestDto(data.TemplateId, [new MetadataFilterConditionRequest(fieldId: data.Amount, op: "range", from: "10", to: "20")]),
            r => r.RoomIds().Contains(inside));

        rooms.RoomIds().Should().Equal(inside);
        rooms.RoomIds().Should().NotContain([below, above], "neither bound can be dropped without the answer changing");
    }

    [Fact]
    public async Task SearchRooms_ByFilterValue_FindsTheRoomByItsMetadataValueAndSaysWhichFieldMatched()
    {
        var data = await ArrangeAsync();
        var needle = "metaneedle" + Suffix();
        var roomId = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Stage, needle, null));

        var rooms = await SearchAsync(new RoomsMetadataSearchRequestDto(filterValue: needle), r => r.RoomIds().Contains(roomId));

        rooms.RoomIds().Should().Equal(roomId);

        var match = rooms.Folders.Single().MetadataMatches.Should().ContainSingle().Which;
        match.TemplateId.Should().Be(data.TemplateId);
        match.FieldId.Should().Be(data.Stage);
        match.FieldName.Should().Be(StageField);
        match.Value.Should().Be(needle);
    }

    [Fact]
    public async Task SearchRooms_WithSearchAreaArchive_LooksInTheArchiveInsteadOfTheActiveRooms()
    {
        var data = await ArrangeAsync();
        var roomId = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Stage, "Draft", null));
        await ArchiveRoom(roomId);

        var active = await SearchAsync(new RoomsMetadataSearchRequestDto(metadataTemplateId: data.TemplateId), _ => true);
        var archived = await SearchAsync(
            new RoomsMetadataSearchRequestDto(metadataTemplateId: data.TemplateId, searchArea: SearchArea.Archive), r => r.RoomIds().Contains(roomId));

        active.RoomIds().Should().NotContain(roomId);
        archived.RoomIds().Should().Equal(roomId);
    }

    [Fact]
    public async Task SearchRooms_WithRoomTypes_NarrowsTheSearchToTheNamedTypes()
    {
        var data = await ArrangeAsync();
        var custom = await RoomWithValuesAsync(data, CreateCustomRoom, (data.Stage, "Draft", null));
        var publicRoom = await RoomWithValuesAsync(data, CreatePublicRoom, (data.Stage, "Draft", null));

        var rooms = await SearchAsync(
            new RoomsMetadataSearchRequestDto(metadataTemplateId: data.TemplateId, type: [RoomType.PublicRoom]), r => r.RoomIds().Contains(publicRoom));

        rooms.RoomIds().Should().Equal(publicRoom);
        rooms.RoomIds().Should().NotContain(custom);
    }

    [Fact]
    public async Task SearchRooms_WithAnEmptyBody_ListsTheSectionUnfiltered()
    {
        await _filesClient.Authenticate(Owner);
        var room = await CreateCustomRoom("Plain " + Suffix());

        var rooms = await _roomsApi.SearchRoomsWithMetadataAsync(new RoomsMetadataSearchRequestDto(), TestContext.Current.CancellationToken);

        rooms.RoomIds().Should().Contain(room.Id, "a room carrying no metadata is part of the answer: an empty body is a plain listing");
    }

    [Fact]
    public async Task SearchRooms_WithAnUnknownTemplate_ReturnsBadRequest()
    {
        await _filesClient.Authenticate(Owner);

        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _roomsApi.SearchRoomsWithMetadataAsync(new RoomsMetadataSearchRequestDto(metadataTemplateId: MissingId), TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
    }

    [Fact]
    public async Task SearchRooms_WithAFieldOutsideTheNamedTemplate_ReturnsBadRequest()
    {
        var data = await ArrangeAsync();
        var other = await ArrangeAsync();

        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _roomsApi.SearchRoomsWithMetadataAsync(
                new RoomsMetadataSearchRequestDto(data.TemplateId, [new MetadataFilterConditionRequest(fieldId: other.Stage, op: "eq", value: "Draft")]),
                TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
    }

    [Fact]
    public async Task SearchRooms_WithMoreThanTheLimitOfConditions_ReturnsBadRequest()
    {
        var data = await ArrangeAsync();

        List<MetadataFilterConditionRequest> Conditions(int count) =>
            [.. Enumerable.Range(0, count).Select(_ => new MetadataFilterConditionRequest(fieldId: data.Stage, op: "eq", value: "Draft"))];

        // the limit itself is accepted
        var atLimit = await _roomsApi.SearchRoomsWithMetadataAsync(
            new RoomsMetadataSearchRequestDto(data.TemplateId, Conditions(MetadataFilterHelper.MaxConditions)), TestContext.Current.CancellationToken);

        atLimit.Total.Should().Be(0);

        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _roomsApi.SearchRoomsWithMetadataAsync(
                new RoomsMetadataSearchRequestDto(data.TemplateId, Conditions(MetadataFilterHelper.MaxConditions + 1)), TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);
    }

    private async Task<StageTemplate> ArrangeAsync()
    {
        await _filesClient.Authenticate(Owner);

        var template = await CreateTemplateAsync(
        [
            new MetadataFieldRequest(StageField, MetadataFieldType.String),
            new MetadataFieldRequest(AmountField, MetadataFieldType.Number)
        ]);

        return new StageTemplate(template.Id, template.Field(StageField).Id, template.Field(AmountField).Id);
    }

    private async Task<int> RoomWithValuesAsync(
        StageTemplate data, Func<string, Task<FolderDto>> createRoom, params (int FieldId, string? String, int? Number)[] values)
    {
        var room = await createRoom("Search " + Suffix());

        await AssignToFolderAsync(room.Id, data.TemplateId);
        await _metadataApi.SetFolderValuesAsync(
            room.Id,
            new SetMetadataValues([.. values.Select(v => new MetadataValueRequest(v.FieldId, stringValue: v.String!, numberValue: v.Number))]),
            TestContext.Current.CancellationToken);

        return room.Id;
    }

    private async Task<RoomsContentResponse> SearchAsync(RoomsMetadataSearchRequestDto body, Func<RoomsContentResponse, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);

        while (true)
        {
            var rooms = await _roomsApi.SearchRoomsWithMetadataAsync(body, TestContext.Current.CancellationToken);

            if (until(rooms) || DateTime.UtcNow >= deadline)
            {
                return rooms;
            }

            await Task.Delay(300, TestContext.Current.CancellationToken);
        }
    }

    private sealed record StageTemplate(int TemplateId, int Stage, int Amount);
}
