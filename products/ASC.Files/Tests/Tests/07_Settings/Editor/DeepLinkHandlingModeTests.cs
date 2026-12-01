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

namespace ASC.Files.Tests.Tests._07_Settings.Editor;

/// <summary>PUT /files/deeplinkhandlingmode - the caller's own choice of how documents open in a mobile browser:
/// ask each time, stay in the browser, or open the mobile app. The answer echoes the stored mode; the stored value
/// is published as <c>deepLinkHandlingMode</c> of GET /files/settings.</summary>
/// <remarks>Raw HTTP: the generated SDK (4.1.0) predates the endpoint and <c>FilesSettingsDto.deepLinkHandlingMode</c>,
/// so the call and the field are read from the JSON. Move both to the SDK once it is regenerated and republished.</remarks>
[Trait("Category", "Settings")]
public class DeepLinkHandlingModeTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    private const string ModePath = "api/2.0/files/deeplinkhandlingmode";
    private const string SettingsPath = "api/2.0/files/settings";

    public static TheoryData<DeepLinkHandlingMode> AllModes =>
    [
        DeepLinkHandlingMode.ProvideChoice,
        DeepLinkHandlingMode.Web,
        DeepLinkHandlingMode.App
    ];

    public static TheoryData<EmployeeType?> AllowedRoles =>
    [
        (EmployeeType?)null, // the portal owner
        EmployeeType.DocSpaceAdmin,
        EmployeeType.RoomAdmin,
        EmployeeType.User,
        EmployeeType.Guest
    ];

    [Theory]
    [MemberData(nameof(AllModes))]
    public async Task SetMode_ReturnsTheStoredMode(DeepLinkHandlingMode mode)
    {
        // Act
        var result = await SetModeAsync(mode);

        // Assert
        result.Should().Be(mode);
    }

    [Theory]
    [MemberData(nameof(AllModes))]
    public async Task SetMode_IsReflectedInGetFilesSettings(DeepLinkHandlingMode mode)
    {
        // Arrange - start away from the mode under test, so a field that is never written cannot pass
        await SetModeAsync(mode == DeepLinkHandlingMode.App ? DeepLinkHandlingMode.Web : DeepLinkHandlingMode.App);

        // Act
        await SetModeAsync(mode);

        // Assert
        (await StoredModeAsync()).Should().Be(mode);
    }

    [Fact]
    public async Task NeverSet_IsProvideChoice()
    {
        // Act - a fresh portal: the owner has never stored a mode
        var stored = await StoredModeAsync();

        // Assert
        stored.Should().Be(DeepLinkHandlingMode.ProvideChoice);
    }

    [Fact]
    public async Task SetMode_BackToProvideChoice_ResetsAStoredChoice()
    {
        // Arrange - a remembered app choice, which "Always ask" in the profile has to undo
        await SetModeAsync(DeepLinkHandlingMode.App);

        // Act
        var result = await SetModeAsync(DeepLinkHandlingMode.ProvideChoice);

        // Assert
        result.Should().Be(DeepLinkHandlingMode.ProvideChoice);
        (await StoredModeAsync()).Should().Be(DeepLinkHandlingMode.ProvideChoice);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-1)]
    public async Task SetMode_UndefinedValue_Returns400AndKeepsTheStoredMode(int undefined)
    {
        // Arrange
        await SetModeAsync(DeepLinkHandlingMode.Web);

        // Act - raw on the request side too: the SDK enum cannot carry a value outside the set
        using var response = await new RawApiClient(_filesClient).PutRawAsync(
            ModePath, $$"""{"handlingMode":{{undefined}}}""", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await StoredModeAsync()).Should().Be(DeepLinkHandlingMode.Web);
    }

    [Fact]
    public async Task SetMode_WithoutHandlingMode_Returns400AndKeepsTheStoredMode()
    {
        // Arrange - a stored choice that an empty body must not reset
        await SetModeAsync(DeepLinkHandlingMode.App);

        // Act - raw: the SDK cannot send a body without the field
        using var response = await new RawApiClient(_filesClient).PutRawAsync(
            ModePath, "{}", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await StoredModeAsync()).Should().Be(DeepLinkHandlingMode.App);
    }

    [Fact]
    public async Task SetMode_IsIsolatedPerUser()
    {
        // Arrange
        var user = await InviteContact(EmployeeType.User);

        await _filesClient.Authenticate(Owner);
        await SetModeAsync(DeepLinkHandlingMode.Web);

        // Act
        await _filesClient.Authenticate(user);
        await SetModeAsync(DeepLinkHandlingMode.App);

        // Assert - each account reads back its own mode
        (await StoredModeAsync()).Should().Be(DeepLinkHandlingMode.App);

        await _filesClient.Authenticate(Owner);
        (await StoredModeAsync()).Should().Be(DeepLinkHandlingMode.Web);
    }

    [Fact]
    public async Task SetMode_Anonymous_Unauthorized()
    {
        // Arrange
        await _filesClient.Authenticate(null);

        // Act
        using var response = await PutModeAsync(DeepLinkHandlingMode.App);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(AllowedRoles))]
    public async Task SetMode_EveryRole_CanChangeOwnSetting(EmployeeType? employeeType)
    {
        // Arrange
        if (employeeType != null)
        {
            var member = await InviteMember(employeeType.Value);
            await _filesClient.Authenticate(member);
        }

        // Act
        var result = await SetModeAsync(DeepLinkHandlingMode.App);

        // Assert
        result.Should().Be(DeepLinkHandlingMode.App);
        (await StoredModeAsync()).Should().Be(DeepLinkHandlingMode.App);
    }

    #region Raw calls

    private Task<HttpResponseMessage> PutModeAsync(DeepLinkHandlingMode mode)
    {
        return new RawApiClient(_filesClient).PutAsync(
            ModePath, new { handlingMode = (int)mode }, TestContext.Current.CancellationToken);
    }

    private async Task<DeepLinkHandlingMode> SetModeAsync(DeepLinkHandlingMode mode)
    {
        return ModeOf(await ReadAnswerAsync(await PutModeAsync(mode)));
    }

    private async Task<DeepLinkHandlingMode> StoredModeAsync()
    {
        var settings = await ReadAnswerAsync(
            await new RawApiClient(_filesClient).GetAsync(SettingsPath, TestContext.Current.CancellationToken));

        return ModeOf(settings.GetProperty("deepLinkHandlingMode"));
    }

    /// <summary>
    /// The mode as the portal sends it: a number today, a member name if the enum ever gets a string converter.
    /// </summary>
    private static DeepLinkHandlingMode ModeOf(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Number
            ? (DeepLinkHandlingMode)value.GetInt32()
            : Enum.Parse<DeepLinkHandlingMode>(value.GetString()!, ignoreCase: true);
    }

    private static async Task<JsonElement> ReadAnswerAsync(HttpResponseMessage answer)
    {
        using var response = answer;
        response.EnsureSuccessStatusCode();

        using var json = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken),
            cancellationToken: TestContext.Current.CancellationToken);

        return json.RootElement.GetProperty("response").Clone();
    }

    #endregion
}
