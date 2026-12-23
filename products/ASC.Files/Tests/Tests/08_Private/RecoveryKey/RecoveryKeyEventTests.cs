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


namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// A wrap for the recovery key is no file key event: it records no <c>FileKeysSet</c>, and a request that also stores
/// a member's key records the event for the member alone.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyEventTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int FileKeysSet = 5164;

    [Fact]
    public async Task OnlyTheRecoveryKey_RecordsNoFileKeysSet()
    {
        var scene = await SceneWithRecoveryKey();

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);

        // The event of the write itself is the marker that a FileKeysSet of the same request would be in by now.
        (await PollUntil(() => AuditRecords(RecoveryKeyWrapsStoredAction, scene.KeyId), count => count > 0)).Should().Be(1);
        (await AuditRecordsOf(FileKeysSet)).Should().Be(0);
        await _filesClient.Authenticate(Owner);
        var history = (await _filesApi.GetFileHistoryAsync(scene.FileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        history.Should().NotContain(e => e.Action!.Id == MessageAction.FileKeysSet);
    }

    [Fact]
    public async Task TogetherWithAMember_OneFileKeysSet_NamesTheMemberAlone()
    {
        var scene = await SceneWithRecoveryKey();

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)), (scene.Creator.Id, "creator-key"))).Status.Should().Be(200);

        (await PollUntil(() => AuditRecords(FileKeysSet, scene.Creator.Id), count => count > 0)).Should().Be(1);
        (await AuditRecordsOf(FileKeysSet)).Should().Be(1);
        (await AuditRecords(FileKeysSet, scene.KeyId)).Should().Be(0);
    }
}
