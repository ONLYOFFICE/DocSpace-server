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
/// The recovery key leaves a record in the audit trail: its creation records <c>RecoveryKeyCreated</c> naming the
/// caller and the key, a refused creation records nothing, and a call that stored a wrap for it records one
/// <c>RecoveryKeyWrapsStored</c> with the key, the number of files and their ids.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyAuditTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task KeyCreated_IsRecordedOnce_NamingTheOwnerAndTheKey()
    {
        var key = await CreateRecoveryKeyAsOwner();
        var id = key.GetProperty("id").GetGuid();

        (await PollUntil(() => AuditRecords(RecoveryKeyCreatedAction, id), count => count > 0)).Should().Be(1);
        (await AuditRecordsOf(RecoveryKeyCreatedAction, Owner.Id)).Should().Be(1);
    }

    [Fact]
    public async Task CreationRefused_RecordsNothing()
    {
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(403);

        var first = await CreateRecoveryKeyAsOwner();
        (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);

        // The creation that went through is the marker that the records of the refused calls would be in by now.
        await PollUntil(() => AuditRecords(RecoveryKeyCreatedAction, first.GetProperty("id").GetGuid()), count => count > 0);
        (await AuditRecordsOf(RecoveryKeyCreatedAction)).Should().Be(1);
        (await AuditRows(5187)).Should().BeEmpty("none of these calls was refused for its password");
    }

    [Fact]
    public async Task BothActions_AreAuditTrailMappers()
    {
        await _webApiClient.Authenticate(Owner);

        var mappers = (await _auditTrailDataApi.GetAuditTrailMappersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        var actions = mappers.SelectMany(p => p.Modules).SelectMany(m => m.Actions).Select(a => a.MessageAction).ToList();

        actions.Should().Contain(["RecoveryKeyCreated", "RecoveryKeyWrapsStored"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KeyReplaced_IsRecordedOnce_NamingTheOwnerBothIdsAndTheMark(bool? phraseMayBeKnown)
    {
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();

        var publicKey = NewPublicKey();
        var (status, replaced) = await ReplaceRecoveryKey(phraseMayBeKnown == null ? new { publicKey } : (object)new { publicKey, phraseMayBeKnown });
        status.Should().Be(200);
        var id = replaced.GetProperty("id").GetGuid();

        var row = (await AuditRows(RecoveryKeyReplacedAction)).Should().ContainSingle().Which;
        row.UserId.Should().Be(Owner.Id);
        JsonSerializer.Deserialize<string[]>(row.Description).Should().Equal(former.ToString(), id.ToString(), phraseMayBeKnown == true ? "true" : "false");
    }

    [Fact]
    public async Task ReplacementRefused_RecordsNothing()
    {
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(403);
        await _filesClient.Authenticate(Owner);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(404);

        var first = await CreateRecoveryKeyAsOwner();
        (await ReplaceRecoveryKey(new { publicKey = Convert.ToBase64String(new byte[32]) })).Status.Should().Be(400);

        var fileId = await UploadEncryptedFile(await OwnerRoom(), "covered.docx");
        (await WriteFileKeys(fileId, (first.GetProperty("id").GetGuid(), Wrap(Owner.Id)))).Status.Should().Be(200);
        var (status, replaced) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        status.Should().Be(200);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409, "the change is not finished");

        // The replacement that went through is the marker that the records of the refused calls would be in by now.
        await PollUntil(() => AuditRecords(RecoveryKeyReplacedAction, replaced.GetProperty("id").GetGuid()), count => count > 0);
        (await AuditRecordsOf(RecoveryKeyReplacedAction)).Should().Be(1);
        (await AuditRows(5187)).Should().BeEmpty("none of these calls was refused for its password");
    }

    [Fact]
    public async Task TheReplacement_IsAnAuditTrailMapper()
    {
        await _webApiClient.Authenticate(Owner);

        var mappers = (await _auditTrailDataApi.GetAuditTrailMappersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        mappers.SelectMany(p => p.Modules).SelectMany(m => m.Actions).Select(a => a.MessageAction).Should().Contain("RecoveryKeyReplaced");
    }

    [Fact]
    public async Task TheActionsOfTheRestoreStage_AreAuditTrailMappers()
    {
        await _webApiClient.Authenticate(Owner);

        var mappers = (await _auditTrailDataApi.GetAuditTrailMappersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        mappers.SelectMany(p => p.Modules).SelectMany(m => m.Actions).Select(a => a.MessageAction)
            .Should().Contain(["RecoveryKeyAdminsChanged", "RecoveryKeyWrapsIssued", "RecoveryKeyAccessRestored"]);
    }

    [Fact]
    public async Task TheActionsOfTheSuccessionStage_AreAuditTrailMappers()
    {
        await _webApiClient.Authenticate(Owner);

        var mappers = (await _auditTrailDataApi.GetAuditTrailMappersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        mappers.SelectMany(p => p.Modules).SelectMany(m => m.Actions).Select(a => a.MessageAction)
            .Should().Contain(["RoomUserAddedByOrganization", "RecoveryKeyRoomOwnerAssigned", "RecoveryKeyHeadersRead", "RecoveryKeyWrapsDeleted", "RecoveryKeyVerified"]);
    }

    [Fact]
    public async Task TheActionsOfTheLifecycleStage_AreAuditTrailMappers()
    {
        await _webApiClient.Authenticate(Owner);

        var mappers = (await _auditTrailDataApi.GetAuditTrailMappersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        mappers.SelectMany(p => p.Modules).SelectMany(m => m.Actions).Select(a => a.MessageAction).Should().Contain(["RecoveryKeyRoomWrapsRead", "RecoveryKeyPasswordRefused", "RecoveryKeyDisabled", "RecoveryKeyEnabled", "RecoveryKeyDeleted", "RecoveryKeyPhraseConfirmed"]);
    }

    [Fact]
    public async Task TheActionsOfAChangeOfTheKey_AreAuditTrailMappers()
    {
        await _webApiClient.Authenticate(Owner);

        var mappers = (await _auditTrailDataApi.GetAuditTrailMappersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;

        mappers.SelectMany(p => p.Modules).SelectMany(m => m.Actions).Select(a => a.MessageAction).Should().Contain(["RecoveryKeyRoomWrapsStored", "RecoveryKeyFormerWrapsDeleted"]);
    }

    private async Task<List<string>> WrapsStoredDescriptions()
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT description FROM audit_events WHERE tenant_id = @tenant AND action = @action;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@action", RecoveryKeyWrapsStoredAction);

        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    [Fact]
    public async Task OneWrapStored_IsRecordedOnce_NamingTheMemberTheKeyAndOneFile()
    {
        var scene = await SceneWithRecoveryKey();

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);

        var descriptions = await PollUntil(WrapsStoredDescriptions, d => d.Count > 0);
        Values(descriptions.Should().ContainSingle().Which).Should().Equal(scene.KeyId.ToString(), "1", Text(scene.FileId));
        (await AuditRecordsOf(RecoveryKeyWrapsStoredAction, scene.Creator.Id)).Should().Be(1);
        await _filesClient.Authenticate(Owner);
        var history = (await _filesApi.GetFileHistoryAsync(scene.FileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        history.Should().NotContain(e => (int?)e.Action!.Id == RecoveryKeyWrapsStoredAction);
    }

    [Fact]
    public async Task NothingStored_RecordsNothing()
    {
        var scene = await SceneWithRecoveryKey();
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        await PollUntil(WrapsStoredDescriptions, d => d.Count > 0);

        await _filesClient.Authenticate(Owner);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(Owner.Id)))).AlreadyWritten.Should().Equal(scene.KeyId);
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.Creator.Id, "marker"))).Status.Should().Be(200);

        // The FileKeysSet of the last call is the marker that a record of the call before it would be in by now.
        await PollUntil(() => AuditRecords(5164, scene.Creator.Id), count => count > 0);
        (await WrapsStoredDescriptions()).Should().ContainSingle();
    }

    [Fact]
    public async Task TogetherWithAMember_RecordsBothEvents()
    {
        var scene = await SceneWithRecoveryKey();

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id)), (scene.Creator.Id, "creator-key"))).Status.Should().Be(200);

        (await PollUntil(() => AuditRecords(5164, scene.Creator.Id), count => count > 0)).Should().Be(1);
        (await PollUntil(WrapsStoredDescriptions, d => d.Count > 0)).Should().ContainSingle();
    }

    [Fact]
    public async Task ABatchOfThreeFiles_IsRecordedOnce_WithThreeFiles()
    {
        var scene = await SceneWithRecoveryKey();
        var second = await UploadEncryptedFile(scene.RoomId, "second.docx");
        var third = await UploadEncryptedFile(scene.RoomId, "third.docx");

        await _filesClient.Authenticate(scene.Creator);
        var (status, _) = await WriteBatch(new[]
        {
            Item(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id))),
            Item(second, (scene.KeyId, Wrap(scene.Creator.Id))),
            Item(third, (scene.KeyId, Wrap(scene.Creator.Id)))
        });

        status.Should().Be(200);
        var descriptions = await PollUntil(WrapsStoredDescriptions, d => d.Count > 0);
        Values(descriptions.Should().ContainSingle().Which).Should()
            .Equal(scene.KeyId.ToString(), "3", string.Join(",", Text(scene.FileId), Text(second), Text(third)));
    }

    [Fact]
    public async Task ABatchWithAFileAlreadyCovered_NamesTheStoredFileAlone()
    {
        var scene = await SceneWithRecoveryKey();
        var covered = await UploadEncryptedFile(scene.RoomId, "covered.docx");
        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(covered, (scene.KeyId, Wrap(scene.Creator.Id)))).Status.Should().Be(200);
        await PollUntil(WrapsStoredDescriptions, d => d.Count > 0);

        var (status, items) = await WriteBatch(new[]
        {
            Item(scene.FileId, (scene.KeyId, Wrap(scene.Creator.Id))),
            Item(covered, (scene.KeyId, Wrap(scene.Creator.Id)))
        });

        status.Should().Be(200);
        Ids(items[1], "alreadyWrittenUserIds").Should().Equal(scene.KeyId);
        var descriptions = await PollUntil(WrapsStoredDescriptions, d => d.Count > 1);
        descriptions.Select(Values).Should().ContainEquivalentOf(new[] { scene.KeyId.ToString(), "1", Text(scene.FileId) });
        descriptions.Should().HaveCount(2);
    }

    /// <summary>The values of a stored audit description, a JSON array of strings.</summary>
    private static List<string> Values(string description) => JsonSerializer.Deserialize<List<string>>(description)!;

    private static string Text(int fileId) => fileId.ToString(CultureInfo.InvariantCulture);
}
