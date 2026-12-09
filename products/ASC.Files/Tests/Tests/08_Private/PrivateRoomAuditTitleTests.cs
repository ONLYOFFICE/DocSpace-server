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

namespace ASC.Files.Tests.Tests._08_Privacy;

/// <summary>
/// The audit trail hides the title of a private room in its events, and nothing around the title: an event that lists
/// the recipients of file keys keeps their ids whole, also when the title is a piece of one of them. Bug 85837: such an
/// id read "...aaf4Encrypted roomac2e2"; the mask now leaves the parts of an event that hold user ids alone.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateRoomAuditTitleTests(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    [Fact]
    [Trait("Bug", "85837")]
    public async Task FileKeysSet_ShortTitleInsideTheRecipientId_KeepsTheId()
    {
        var recipient = await InviteWithKeys(EmployeeType.User);
        var recipientId = recipient.Id.ToString();

        // Three characters from the middle of the last group of the id, glued to hex digits on both sides.
        var title = recipientId[^8..^5];

        await _filesClient.Authenticate(Owner);
        var room = await CreatePrivateRoom(title, RoomType.CustomRoom);
        var fileId = await UploadEncryptedFile(room.Id, "Encrypted.docx");
        await InviteToRoom(room.Id, recipient, FileShare.Read);
        (await WriteKeys(fileId, recipient.Id)).Should().BeEmpty();

        await _webApiClient.Authenticate(Owner);
        var events = await PollUntil(KeyEvents, all => all.Exists(e => IsOfTheFile(e, fileId)));

        var issued = events.Find(e => IsOfTheFile(e, fileId));
        issued.Should().NotBeNull("issuing the file key is on record");
        issued!.Action.Should().Contain(recipientId, "the recipient's id stays whole although the title is a part of it");
    }

    private async Task<List<AuditEventDto>> KeyEvents()
    {
        return (await _auditTrailDataApi.GetAuditEventsByFilterAsync(
            action: MessageAction.FileKeysSet,
            cancellationToken: TestContext.Current.CancellationToken)).Response ?? [];
    }

    private static bool IsOfTheFile(AuditEventDto auditEvent, int fileId)
    {
        return auditEvent.Target?.Exists(target => target.Contains(fileId.ToString())) == true;
    }
}
