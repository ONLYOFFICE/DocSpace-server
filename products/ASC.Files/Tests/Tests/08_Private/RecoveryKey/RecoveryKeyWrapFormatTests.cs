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
/// A wrap for the recovery key is canonical base64 of 102 bytes, format version 3, with the caller's id as its maker, and
/// names the key's id in <c>publicKeyId</c>; anything else is 400 and stores nothing for any recipient of the request.
/// Entries for members are not checked so.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyWrapFormatTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    public enum Shape
    {
        Version2,
        Length101,
        Length103,
        AnotherMaker,
        NotBase64,
        Empty
    }

    private static string WrapOf(Shape shape, Guid caller) => shape switch
    {
        Shape.Version2 => Wrap(caller, version: 2),
        Shape.Length101 => Wrap(caller, length: 101),
        Shape.Length103 => Wrap(caller, length: 103),
        Shape.AnotherMaker => Wrap(Guid.NewGuid()),
        Shape.NotBase64 => "not base64!",
        _ => ""
    };

    [Fact]
    public async Task Version3Of102Bytes_IsStored()
    {
        var scene = await SceneWithRecoveryKey();
        var wrap = Wrap(scene.Creator.Id);

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, wrap))).Status.Should().Be(200);

        (await StoredKeys(scene.FileId, scene.KeyId)).Should().Equal(wrap);
    }

    /// <summary>
    /// A wrap made by <c>wrapDekForRecoveryKey</c> of the client library, as the client team posted it on 2026-12-15
    /// (client test <c>packages/shared/services/encryption/__tests__/wire-format.test.ts</c>, "a fixed sample made by
    /// wrapDekForRecoveryKey opens", client commit 7ad54a446a0). Its maker is the client's fixed user, so the test first
    /// finds that user where the server reads the maker, then puts the caller there and stores the wrap.
    /// </summary>
    [Fact]
    public async Task AWrapMadeByTheClientLibrary_IsStored()
    {
        const string clientWrap = "SFBLRQMBeLmQoT+1A2q3COhPoTycYFotsjeey+2tWYCtssODNisKGyw9Tl9AYYKTpLXG1+j54GOCNEgXE4U1S6ebreUPwbLlUQsUef68apRURusTjbAmUZZ2ow/clh47oqCxsqcT";
        var clientMaker = Guid.Parse("0a1b2c3d-4e5f-4061-8293-a4b5c6d7e8f9");
        var bytes = Convert.FromBase64String(clientWrap);
        new Guid(bytes.AsSpan(38, 16), bigEndian: true).Should().Be(clientMaker);

        var scene = await SceneWithRecoveryKey();
        scene.Creator.Id.TryWriteBytes(bytes.AsSpan(38, 16), bigEndian: true, out _).Should().BeTrue();
        var wrap = Convert.ToBase64String(bytes);

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.KeyId, wrap))).Status.Should().Be(200);

        (await StoredKeys(scene.FileId, scene.KeyId)).Should().Equal(wrap);
    }

    [Theory]
    [InlineData(Shape.Version2)]
    [InlineData(Shape.Length101)]
    [InlineData(Shape.Length103)]
    [InlineData(Shape.AnotherMaker)]
    [InlineData(Shape.NotBase64)]
    [InlineData(Shape.Empty)]
    public async Task AWrapOfAnotherShape_Is400_AndTheMembersEntryOfTheRequestIsNotStored(Shape shape)
    {
        var scene = await SceneWithRecoveryKey();

        await _filesClient.Authenticate(scene.Creator);
        var written = await WriteFileKeys(scene.FileId, (scene.KeyId, WrapOf(shape, scene.Creator.Id)), (scene.Creator.Id, "creator-key"));

        written.Status.Should().Be(400);
        (await StoredKeys(scene.FileId, scene.KeyId)).Should().BeEmpty();
        (await FileKeyValues(scene.FileId)).Should().BeEmpty();
    }

    public enum KeyIdCase
    {
        Another,
        Empty,
        Missing
    }

    /// <summary>
    /// A valid wrap for the recovery key whose <c>publicKeyId</c> is not the key's id, next to an entry for the creator.
    /// Raw JSON: a typed body always carries the field.
    /// </summary>
    [Theory]
    [InlineData(KeyIdCase.Another)]
    [InlineData(KeyIdCase.Empty)]
    [InlineData(KeyIdCase.Missing)]
    public async Task AnotherPublicKeyId_Is400_AndTheMembersEntryOfTheRequestIsNotStored(KeyIdCase keyIdCase)
    {
        var scene = await SceneWithRecoveryKey();
        var keyIdField = keyIdCase switch
        {
            KeyIdCase.Another => $"\"publicKeyId\":\"{Guid.NewGuid()}\",",
            KeyIdCase.Empty => $"\"publicKeyId\":\"{Guid.Empty}\",",
            _ => ""
        };
        var body = $$"""
            [{"userId":"{{scene.KeyId}}",{{keyIdField}}"privateKeyEnc":"{{Wrap(scene.Creator.Id)}}"},
             {"userId":"{{scene.Creator.Id}}","publicKeyId":"{{scene.Creator.Id}}","privateKeyEnc":"creator-key"}]
            """;

        await _filesClient.Authenticate(scene.Creator);
        using var response = await new RawApiClient(_filesClient).PutRawAsync($"api/2.0/files/{scene.FileId}/access", body, TestContext.Current.CancellationToken);

        ((int)response.StatusCode).Should().Be(400);
        (await StoredKeys(scene.FileId, scene.KeyId)).Should().BeEmpty();
        (await FileKeyValues(scene.FileId)).Should().BeEmpty();
    }

    [Fact]
    public async Task AMembersEntryOfAnyShape_IsStoredAsBefore()
    {
        var scene = await SceneWithRecoveryKey();
        var version2 = Wrap(scene.Creator.Id, version: 2, length: 101);

        await _filesClient.Authenticate(scene.Creator);
        (await WriteFileKeys(scene.FileId, (scene.Creator.Id, version2))).Status.Should().Be(200);

        (await FileKeyValues(scene.FileId)).Should().Equal(version2);
    }
}
