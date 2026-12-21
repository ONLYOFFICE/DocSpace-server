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
/// A refused password of the recovery key routes answers 403 with a type of its own, and blocked attempts with another,
/// so an app tells them apart from a refusal for rights.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryPasswordRefusalTypesTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const string RefusedType = "ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException";
    private const string BlockedType = "ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException";

    private static string WrongPassword => Initializer.GetClientPassword("not the caller's password");

    [Theory]
    [InlineData("create")]
    [InlineData("replace")]
    [InlineData("list")]
    public async Task AWrongPassword_HasTheRefusedType(string route)
    {
        await Arrange(route);

        var (status, answer) = await Send(route, WrongPassword);

        status.Should().Be(403);
        ErrorType(answer).Should().Be(RefusedType);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("replace")]
    [InlineData("list")]
    public async Task BlockedAttempts_HaveTheBlockedType_AlsoForTheRightPassword(string route)
    {
        await Arrange(route);
        var attempts = await AttemptCount();
        for (var i = 0; i < attempts; i++)
        {
            ErrorType((await Send(route, WrongPassword)).Answer).Should().Be(RefusedType);
        }

        var (status, answer) = await Send(route, Initializer.GetClientPassword(Owner.Password));

        status.Should().Be(403);
        ErrorType(answer).Should().Be(BlockedType);
    }

    [Fact]
    public async Task OnTheDeletion_APasswordRefusal_AndARoomRefusal_AreToldApart()
    {
        var scene = await RecoveryRoomOfAnother();
        var fileId = await FileToRecover(scene, scene.RoomId, scene.MemberKeyId, wrapped: true);
        await _filesClient.Authenticate(scene.RoomOwner);
        var archivedRoomId = (await CreatePrivateRoom("Autotest Recovery archived", RoomType.CustomRoom)).Id;
        await ArchiveRoom(archivedRoomId);
        await _filesClient.Authenticate(Owner);

        var (status, answer) = await DeleteRoomWraps(scene.RoomId, WrongPassword, fileId);
        status.Should().Be(403);
        ErrorType(answer).Should().Be(RefusedType);

        var (archivedStatus, archived) = await DeleteRoomWraps(archivedRoomId, Initializer.GetClientPassword(Owner.Password), fileId);
        archivedStatus.Should().Be(403);
        ErrorType(archived).Should().NotBe(RefusedType).And.NotBe(BlockedType);

        var attempts = await AttemptCount();
        for (var i = 1; i < attempts; i++)
        {
            ErrorType((await DeleteRoomWraps(scene.RoomId, WrongPassword, fileId)).Answer).Should().Be(RefusedType);
        }

        var (blockedStatus, blocked) = await DeleteRoomWraps(scene.RoomId, WrongPassword, fileId);
        blockedStatus.Should().Be(403);
        ErrorType(blocked).Should().Be(BlockedType);
        (await StoredKeys(fileId, scene.RecoveryKeyId)).Should().ContainSingle();
    }

    private async Task Arrange(string route)
    {
        if (route == "replace")
        {
            await CreateRecoveryKeyAsOwner();
        }

        await _filesClient.Authenticate(Owner);
    }

    /// <summary>One call of the route as the owner with this password: a new key, or an empty list.</summary>
    private async Task<(int Status, JsonElement Answer)> Send(string route, string passwordHash)
    {
        if (route != "list")
        {
            var body = new { publicKey = NewPublicKey(), passwordHash };

            return route == "replace" ? await ReplaceRecoveryKey(body) : await CreateRecoveryKey(body);
        }

        var raw = new RawApiClient(_filesClient);
        using var response = await raw.PutRawAsync(AdminsPath, JsonSerializer.Serialize(new { userIds = Array.Empty<Guid>(), passwordHash }), TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }
}
