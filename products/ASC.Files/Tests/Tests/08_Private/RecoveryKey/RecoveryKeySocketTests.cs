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
/// Creating or replacing the recovery key reaches every client of the portal as <c>s:change-recovery-key</c> in the
/// quota room, with the id and the state of the key and without its public key; a refused call, and a replacement with
/// the same public key, send nothing.
/// </summary>
[Trait("Category", "Socket")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeySocketTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string Event = "s:change-recovery-key";

    [Fact]
    public async Task ACreatedKey_ReachesAMembersClient_WithItsIdAndState()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var member = await InviteContact(EmployeeType.User);
        await using var socket = await ConnectSocket(member);
        await socket.SubscribeAsync(false, cancellationToken, "quota");

        var key = await CreateRecoveryKeyAsOwner();
        var id = key.GetProperty("id").GetString();

        var received = await socket.WaitForAsync(Event, payload => payload.GetProperty("id").GetString() == id, cancellationToken: cancellationToken);

        received.Payload.GetProperty("state").GetString().Should().Be("active");
        received.Payload.TryGetProperty("publicKey", out _).Should().BeFalse();
    }

    [Fact]
    public async Task ARefusedCreation_SendsNoEvent()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await using var socket = await ConnectSocket(Owner);
        await socket.SubscribeAsync(false, cancellationToken, "quota");

        await _filesClient.Authenticate(admin);
        RecoveryCaller = admin;
        (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(403);
        RecoveryCaller = null;

        // The owner's creation is the marker: once its event is in, an event of the refused call would be too.
        var key = await CreateRecoveryKeyAsOwner();
        var id = key.GetProperty("id").GetString();
        await socket.WaitForAsync(Event, payload => payload.GetProperty("id").GetString() == id, cancellationToken: cancellationToken);

        socket.CountOf(Event, _ => true).Should().Be(1);
    }

    [Fact]
    public async Task AReplacedKey_ReachesAMembersClient_WithItsNewId()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var member = await InviteContact(EmployeeType.User);
        var former = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetString();
        await using var socket = await ConnectSocket(member);
        await socket.SubscribeAsync(false, cancellationToken, "quota");

        await _filesClient.Authenticate(Owner);
        var (status, replaced) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        status.Should().Be(200);
        var id = replaced.GetProperty("id").GetString();

        var received = await socket.WaitForAsync(Event, payload => payload.GetProperty("id").GetString() == id, cancellationToken: cancellationToken);

        received.Payload.GetProperty("state").GetString().Should().Be("active");
        socket.CountOf(Event, payload => payload.GetProperty("id").GetString() == former).Should().Be(0);
    }

    [Fact]
    public async Task ADisabledKey_ReachesAMembersClient_WithItsState()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var member = await InviteContact(EmployeeType.User);
        var id = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await using var socket = await ConnectSocket(member);
        await socket.SubscribeAsync(false, cancellationToken, "quota");

        await _filesClient.Authenticate(Owner);
        (await SetKeyState("disable", id)).Status.Should().Be(200);

        await socket.WaitForAsync(Event, payload => payload.GetProperty("id").GetGuid() == id && payload.GetProperty("state").GetString() == "disabled", cancellationToken: cancellationToken);
    }

    [Fact]
    public async Task ARefusedReplacement_SendsNoEvent()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        var fileId = await UploadEncryptedFile(await OwnerRoom(), "covered.docx");
        await using var socket = await ConnectSocket(Owner);
        await socket.SubscribeAsync(false, cancellationToken, "quota");

        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(404);
        var current = await CreateRecoveryKeyAsOwner();
        var currentId = current.GetProperty("id").GetGuid();
        await socket.WaitForAsync(Event, payload => payload.GetProperty("id").GetString() == currentId.ToString(), cancellationToken: cancellationToken);

        await _filesClient.Authenticate(admin);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(403);
        await _filesClient.Authenticate(Owner);
        (await ReplaceRecoveryKey(new { publicKey = current.GetProperty("publicKey").GetString() })).Status.Should().Be(200);
        (await ReplaceRecoveryKey(new { publicKey = Convert.ToBase64String(new byte[32]) })).Status.Should().Be(400);
        (await WriteFileKeys(fileId, (currentId, Wrap(Owner.Id)))).Status.Should().Be(200);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(200);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);
        await DeleteWrapsOf(currentId);

        // The owner's replacement is the marker: once its event is in, an event of the calls before it would be too.
        var (_, replaced) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        var id = replaced.GetProperty("id").GetString();
        await socket.WaitForAsync(Event, payload => payload.GetProperty("id").GetString() == id, cancellationToken: cancellationToken);

        socket.CountOf(Event, _ => true).Should().Be(3, "the creation and both replacements");
    }

    [Fact]
    public async Task TheDeletionOfFormerWraps_ReachesAMembersClientOnce_WithTheCurrentId()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (former, currentId) = await SceneWithAnOpenChange();
        await using var socket = await ConnectSocket(former.Creator);
        await socket.SubscribeAsync(false, cancellationToken, "quota");

        await _filesClient.Authenticate(Owner);
        (await DeleteFormerWraps(former.KeyId)).Status.Should().Be(204);
        var received = await socket.WaitForAsync(Event, payload => payload.GetProperty("id").GetGuid() == currentId, cancellationToken: cancellationToken);
        received.Payload.GetProperty("state").GetString().Should().Be("active");

        (await DeleteFormerWraps(former.KeyId)).Status.Should().Be(204);
        // The replacement is the marker: once its event is in, an event of the repeated deletion would be too.
        var (_, replaced) = await ReplaceRecoveryKey(new { publicKey = NewPublicKey() });
        var next = replaced.GetProperty("id").GetGuid();
        await socket.WaitForAsync(Event, payload => payload.GetProperty("id").GetGuid() == next, cancellationToken: cancellationToken);
        socket.CountOf(Event, _ => true).Should().Be(2, "the repeated deletion found nothing");
    }

    /// <summary>Takes the wrap out of the database without an event of a route.</summary>
    private async Task DeleteWrapsOf(Guid keyId)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "DELETE FROM files_file_keys WHERE tenant_id = @tenant AND user_id = @user;";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@user", keyId.ToString());

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
