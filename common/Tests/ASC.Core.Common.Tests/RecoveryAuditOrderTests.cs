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
/// A recovery call that hands something out answers only after its audit event is stored, and 500 with nothing handed
/// out when the event was not stored; the events of the recovery key are stored in the call.
/// </summary>
public class RecoveryAuditOrderTests
{
    private static readonly MessageAction[] _actionsOfTheKey =
    [
        MessageAction.RecoveryKeyCreated,
        MessageAction.RecoveryKeyReplaced,
        MessageAction.RecoveryKeyAdminsChanged,
        MessageAction.RecoveryKeyWrapsIssued,
        MessageAction.RecoveryKeyAccessRestored,
        MessageAction.RoomUserAddedByOrganization,
        MessageAction.RecoveryKeyRoomOwnerAssigned,
        MessageAction.RecoveryKeyHeadersRead,
        MessageAction.RecoveryKeyWrapsDeleted,
        MessageAction.RecoveryKeyVerified,
        MessageAction.RecoveryKeyRoomWrapsRead,
        MessageAction.RecoveryKeyPasswordRefused,
        MessageAction.RecoveryKeyDisabled,
        MessageAction.RecoveryKeyEnabled
    ];

    [Fact]
    public async Task AnEventThatIsNotStored_HandsNothingOut()
    {
        List<int> wraps = [1, 2];
        List<int>? handedOut = null;

        var call = async () => handedOut = await RecoveryAudit.AfterStoredAsync(() => Task.FromResult<int?>(null), wraps);

        var refusal = (await call.Should().ThrowAsync<CustomHttpException>()).Which;
        refusal.StatusCode.Should().Be((int)HttpStatusCode.InternalServerError);
        handedOut.Should().BeNull();
    }

    [Theory]
    [InlineData(17)]
    [InlineData(0)]
    public async Task AStoredEvent_OrNothingToStore_GivesTheAnswer(int id)
    {
        List<int> wraps = [1, 2];

        (await RecoveryAudit.AfterStoredAsync(() => Task.FromResult<int?>(id), wraps)).Should().BeSameAs(wraps);
    }

    [Fact]
    public void AnActionOfTheKey_IsStoredInTheCall()
    {
        _actionsOfTheKey.Where(action => !MessagesRepository.IsForceSave(new EventMessage { Action = action })).Should().BeEmpty();
        MessagesRepository.IsForceSave(new EventMessage { Action = MessageAction.RecoveryKeyWrapsStored }).Should().BeFalse(
            "the wraps stored by every upload stay on the queue");
    }
}
