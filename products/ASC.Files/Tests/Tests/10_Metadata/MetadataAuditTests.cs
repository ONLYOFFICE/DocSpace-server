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
/// Covers the audit trail of the metadata actions: every change of a template, of a field, of an assignment and of
/// the values is written as an event whose text names the template, the field or the entry it happened to.
/// </summary>
[Trait("Category", "Metadata")]
public class MetadataAuditTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string ClientField = "Client";
    private const string DepartmentField = "Department";

    [Fact]
    public async Task MetadataActions_AreWrittenToTheAuditTrail_WithTheNamesOfTheirObjects()
    {
        await _filesClient.Authenticate(Owner);
        // the audit trail is read through the Web.Api client, which carries its own credentials
        await _webApiClient.Authenticate(Owner);
        var suffix = Guid.NewGuid().ToString()[..8];
        var templateName = "Audited " + suffix;
        var renamed = templateName + " renamed";
        var roomTitle = $"Audited {suffix}";

        var template = (await _metadataApi.CreateTemplateAsync(
            new CreateMetadataTemplateRequestDto(templateName, true, [new MetadataFieldRequest(ClientField, MetadataFieldType.String)]), TestContext.Current.CancellationToken)).Response;
        var department = (await _metadataApi.CreateFieldAsync(template.Id, new MetadataFieldRequest(DepartmentField, MetadataFieldType.String), TestContext.Current.CancellationToken)).Response;
        await _metadataApi.UpdateTemplateAsync(template.Id, new UpdateMetadataTemplate(renamed), TestContext.Current.CancellationToken);

        var room = await CreateCustomRoom(roomTitle);

        await _metadataApi.AssignFolderTemplatesAsync(room.Id, new AssignMetadataTemplates([template.Id], cascade: false), TestContext.Current.CancellationToken);
        await _metadataApi.SetFolderValuesAsync(room.Id,
            new SetMetadataValues([new MetadataValueRequest(template.Field(ClientField).Id, stringValue: "ACME")]), TestContext.Current.CancellationToken);
        await _metadataApi.UnassignFolderTemplateAsync(room.Id, template.Id, TestContext.Current.CancellationToken);
        await _metadataApi.DeleteFieldAsync(template.Id, department.Id, TestContext.Current.CancellationToken);
        await _metadataApi.DeleteTemplateAsync(template.Id, TestContext.Current.CancellationToken);

        // the events are written by the audit service behind the message bus, after the requests return
        // the events are asserted by their text alone: the generated MessageAction of the SDK predates the metadata actions
        var events = await PollLastAuditEventsAsync(e => e.Any(x => x.Action == "Metadata template deleted: " + renamed));
        var actions = events.Select(e => e.Action).ToList();

        // the texts used to carry no placeholder: the names were passed and dropped, every event read the same
        actions.Should().Contain("Metadata template created: " + templateName);
        actions.Should().Contain("Metadata field created: " + DepartmentField);
        actions.Should().Contain("Metadata template updated: " + renamed);
        actions.Should().Contain("Metadata template assigned: " + roomTitle);
        actions.Should().Contain("Metadata values updated: " + roomTitle);
        actions.Should().Contain("Metadata template unassigned: " + roomTitle);
        actions.Should().Contain("Metadata field deleted: " + DepartmentField);
        actions.Should().Contain("Metadata template deleted: " + renamed);
    }

    [Fact]
    public async Task CustomFieldWriteAndCascadeStart_AreWrittenToTheAuditTrail_WithTheEntryTitle()
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        var suffix = Guid.NewGuid().ToString()[..8];
        var customRoomTitle = $"Custom audited {suffix}";
        var cascadeRoomTitle = $"Cascade audited {suffix}";

        var template = (await _metadataApi.CreateTemplateAsync(
            new CreateMetadataTemplateRequestDto("Cascade " + suffix, true, [new MetadataFieldRequest(ClientField, MetadataFieldType.String)]), TestContext.Current.CancellationToken)).Response;

        var customRoom = await CreateCustomRoom(customRoomTitle);
        var cascadeRoom = await CreateCustomRoom(cascadeRoomTitle);

        // the room of the custom field gets no template value, so its "values updated" event can only be the custom field's
        await _metadataApi.SetFolderCustomFieldsAsync(customRoom.Id, new SetCustomFields([new CustomFieldRequest("Project code", "A-42")]), TestContext.Current.CancellationToken);
        await _metadataApi.AssignFolderTemplatesAsync(cascadeRoom.Id, new AssignMetadataTemplates([template.Id], cascade: true), TestContext.Current.CancellationToken);

        var cascadeText = "Metadata cascade assignment started: " + cascadeRoomTitle;
        var events = await PollLastAuditEventsAsync(e => e.Any(x => x.Action == cascadeText));
        var actions = events.Select(e => e.Action).ToList();

        actions.Should().Contain("Metadata values updated: " + customRoomTitle, "a custom field write is audited as a values update");
        actions.Should().Contain(cascadeText);
    }

    /// <summary>
    /// Bug 86403: an empty <c>templateIds</c> on a file links nothing, yet the file variant writes "Metadata template
    /// assigned" to the audit trail; the folder variant returns early for the same input and writes nothing.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86403")]
    public async Task AssignFileTemplates_EmptyList_WritesNoAssignmentToTheAuditTrail()
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        var suffix = Guid.NewGuid().ToString()[..8];
        var file = await CreateFileInMy($"Empty assign {suffix}.docx", Owner);

        await _metadataApi.AssignFileTemplatesAsync(file.Id, new AssignMetadataTemplates([]), TestContext.Current.CancellationToken);

        // a later audited action marks the point by which the event of the empty assignment would have been written
        var markerName = "Marker " + suffix;
        await _metadataApi.CreateTemplateAsync(
            new CreateMetadataTemplateRequestDto(markerName, true, [new MetadataFieldRequest(ClientField, MetadataFieldType.String)]), TestContext.Current.CancellationToken);

        var events = await PollLastAuditEventsAsync(e => e.Any(x => x.Action == "Metadata template created: " + markerName));
        var actions = events.Select(e => e.Action).ToList();

        actions.Should().Contain("Metadata template created: " + markerName);
        actions.Should().NotContain("Metadata template assigned: " + file.Title);
    }

    /// <summary>
    /// Bug 86406: a custom-field request that only removes a name the file does not hold changes nothing and answers
    /// the fields as they were, yet writes a second "Metadata values updated" to the audit trail.
    /// </summary>
    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86406")]
    public async Task SetFileCustomFields_RemovingANameTheFileDoesNotHold_WritesNoAuditEvent()
    {
        await _filesClient.Authenticate(Owner);
        await _webApiClient.Authenticate(Owner);
        var suffix = Guid.NewGuid().ToString()[..8];
        var file = await CreateFileInMy($"No-op fields {suffix}.docx", Owner);
        var updatedText = "Metadata values updated: " + file.Title;

        await _metadataApi.SetFileCustomFieldsAsync(file.Id, new SetCustomFields([new CustomFieldRequest("Field " + suffix, "1")]), TestContext.Current.CancellationToken);

        // the first write is audited: wait for it, so the count below is not taken before it arrives
        await PollLastAuditEventsAsync(e => e.Any(x => x.Action == updatedText));

        var fields = (await _metadataApi.SetFileCustomFieldsAsync(
            file.Id, new SetCustomFields([new CustomFieldRequest("Missing " + suffix, null!)]), TestContext.Current.CancellationToken)).Response;

        // a later audited action marks the point by which an event of the no-op request would have been written
        var markerName = "Marker " + suffix;
        await _metadataApi.CreateTemplateAsync(
            new CreateMetadataTemplateRequestDto(markerName, true, [new MetadataFieldRequest(ClientField, MetadataFieldType.String)]), TestContext.Current.CancellationToken);

        var events = await PollLastAuditEventsAsync(e => e.Any(x => x.Action == "Metadata template created: " + markerName));

        fields.Select(f => f.Name).Should().Equal("Field " + suffix);
        events.Count(e => e.Action == updatedText).Should().Be(1, "the second request changed nothing");
    }

    private async Task<List<AuditEventDto>> PollLastAuditEventsAsync(Func<List<AuditEventDto>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var events = (await _auditTrailDataApi.GetLastAuditEventsAsync(TestContext.Current.CancellationToken)).Response ?? [];

            if (until(events) || DateTime.UtcNow >= deadline)
            {
                return events;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
