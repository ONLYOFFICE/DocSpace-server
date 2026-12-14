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
/// The value of <c>PUT privacyroom/recoveryKey/pin</c> is canonical base64 of 1 to 1024 bytes; anything else is 400 and
/// keeps the stored record. Raw HTTP: the SDK has no method for the route yet, and some bodies a typed call cannot send.
/// </summary>
[Trait("Category", "Validation")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyPinValidationTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private static string Bytes(int count) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(count));

    [Theory]
    [InlineData(1)]
    [InlineData(1024)]
    public async Task AValueOfOneTo1024Bytes_IsStored(int bytes)
    {
        await _filesClient.Authenticate(Owner);
        var pin = Bytes(bytes);

        (await StorePinValue(pin)).Should().Be((200, pin));
        (await ReadPin()).Value.Should().Be(pin);
    }

    public static TheoryData<string> RefusedBodies => new()
    {
        { $$"""{"value":"{{Bytes(1025)}}"}""" },
        { """{"value":""}""" },
        { "{}" },
        { """{"value":"not base64!"}""" },
        { $$"""{"value":" {{Bytes(16)}} "}""" }
    };

    [Theory]
    [MemberData(nameof(RefusedBodies))]
    public async Task AnotherValue_Is400_AndTheStoredOneIsKept(string body)
    {
        await _filesClient.Authenticate(Owner);
        var kept = Bytes(32);
        (await StorePinValue(kept)).Status.Should().Be(200);

        (await StorePin(body)).Status.Should().Be(400);

        (await ReadPin()).Value.Should().Be(kept);
    }
}
