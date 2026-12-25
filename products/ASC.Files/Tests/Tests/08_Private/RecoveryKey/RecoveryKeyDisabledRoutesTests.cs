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
/// What the routes that work with the recovery key do while it is disabled: no wrap is stored or served, and what does not
/// need the key works as before.
/// </summary>
[Trait("Category", "CRUD")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyDisabledRoutesTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWrapForTheDisabledKey_IsSkipped_AndTheMemberGetsTheirKey(bool batch)
    {
        var scene = await SceneWithRecoveryKey();
        await Disable(scene.KeyId);
        await _filesClient.Authenticate(scene.Creator);

        List<Guid> skipped;
        if (batch)
        {
            var (status, items) = await WriteBatch(new[] { Item(scene.FileId, (scene.Creator.Id, "member-key"), (scene.KeyId, Wrap(scene.Creator.Id))) });
            status.Should().Be(200);
            skipped = Ids(items[0], "skippedUserIds");
        }
        else
        {
            var written = await WriteFileKeys(scene.FileId, (scene.Creator.Id, "member-key"), (scene.KeyId, Wrap(scene.Creator.Id)));
            written.Status.Should().Be(200);
            skipped = written.Skipped;
        }

        skipped.Should().Equal(scene.KeyId);
        (await StoredKeys(scene.FileId, scene.Creator.Id)).Should().Equal("member-key");
        (await RowsUnder(scene.KeyId)).Should().Be(0);
        var missing = await Missing(scene.RoomId);
        missing.Status.Should().Be(200);
        missing.FileIds.Should().BeEmpty("nothing is to be wrapped for a disabled key");
    }

    /// <summary>Each body is well formed, so that the state of the key is what refuses the call.</summary>
    [Fact]
    public async Task EveryRouteThatNeedsAnActiveKey_Is404()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        var password = Initializer.GetClientPassword(Owner.Password);
        const string key = "api/2.0/privacyroom/recoveryKey";
        var (user, room) = ($"{key}/users/{scene.Member.Id}", $"{key}/rooms/{scene.RoomId}");
        (HttpMethod Method, string Path, object? Body)[] routes =
        [
            (HttpMethod.Get, $"{key}/coverage", null),
            (HttpMethod.Get, $"{key}/rooms", null),
            (HttpMethod.Get, $"{user}/rooms", null),
            (HttpMethod.Get, $"{user}/rooms/{scene.RoomId}/files", null),
            (HttpMethod.Post, $"{user}/rooms/{scene.RoomId}/wraps", new { fileIds = new[] { fileId } }),
            (HttpMethod.Get, $"{user}/keys", null),
            (HttpMethod.Put, $"{user}/rooms/{scene.RoomId}/access", new[] { new { fileId, publicKeyId = scene.MemberKeyId, privateKeyEnc = "restored" } }),
            (HttpMethod.Get, $"{room}/wraps", null),
            (HttpMethod.Post, $"{room}/headers", new { fileIds = new[] { fileId } }),
            (HttpMethod.Put, $"{room}/members", new { userId = scene.Member.Id, access = (int)FileShare.Read }),
            (HttpMethod.Put, $"{room}/owner", new { userId = scene.Member.Id }),
            (HttpMethod.Delete, $"{room}/wraps", new { fileIds = new[] { fileId }, passwordHash = password }),
            (HttpMethod.Put, $"{room}/wraps", new { id = scene.RecoveryKeyId, wraps = new[] { new { fileId, privateKeyEnc = Wrap(Owner.Id) } } }),
            (HttpMethod.Get, $"{key}/former/users", null),
            (HttpMethod.Put, $"{key}/verified", new { id = scene.RecoveryKeyId }),
            (HttpMethod.Put, $"{key}/phraseConfirmed", new { id = scene.RecoveryKeyId })
        ];
        // With an active key each address is a route: an empty body or none is answered by the route, never as unknown.
        (await Answers(emptyBodies: true)).Should().NotContain(a => a.EndsWith(": 404", StringComparison.Ordinal));
        await Disable(scene.RecoveryKeyId);

        (await Answers(emptyBodies: false)).Should().OnlyContain(a => a.EndsWith(": 404", StringComparison.Ordinal));

        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle("the wrap stays stored");
        (await StoredKeys(fileId, scene.Member.Id)).Should().BeEmpty();

        async Task<List<string>> Answers(bool emptyBodies)
        {
            var answers = new List<string>();
            foreach (var (method, path, body) in routes)
            {
                using var response = await SendRawPrivacyRoomRequest(method, path, body == null ? null : emptyBodies ? "{}" : JsonSerializer.Serialize(body));
                answers.Add($"{method} {path}: {(int)response.StatusCode}");
            }

            return answers;
        }
    }

    [Fact]
    public async Task AnotherKey_Is409_AndTheDisabledOneStays()
    {
        var publicKey = NewPublicKey();
        var keyId = (await CreateRecoveryKeyAsOwner(publicKey)).GetProperty("id").GetGuid();
        await Disable(keyId);

        (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);
        (await ReplaceRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);
        (await ReplaceRecoveryKey(new { publicKey })).Status.Should().Be(409);

        var reported = (await RecoveryKeyInSettings())!.Value;
        reported.GetProperty("id").GetGuid().Should().Be(keyId);
        reported.GetProperty("publicKey").GetString().Should().Be(publicKey);
        reported.GetProperty("state").GetString().Should().Be("disabled");
    }

    [Fact]
    public async Task AccessReturnedEarlier_AndTheListOfAdministrators_AreAsBefore()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, memberKeyId: null, wrapped: true);
        await _filesClient.Authenticate(Owner);
        (await RecoveryWrite(scene.Member.Id, scene.RoomId, (fileId, scene.MemberKeyId, "restored"))).Items.Should().Equal((fileId, null));
        await Disable(scene.RecoveryKeyId);

        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);
        (await ReadAdmins()).UserIds.Should().Equal(admin.Id);
        await _filesClient.Authenticate(scene.Member);
        (await OwnFileKeyPairs(fileId)).Should().Equal((scene.MemberKeyId, "restored"));
    }

    /// <summary>The owner disables the key and stays signed in.</summary>
    private async Task Disable(Guid keyId)
    {
        await _filesClient.Authenticate(Owner);
        (await SetKeyState("disable", keyId)).Status.Should().Be(200);
    }
}
