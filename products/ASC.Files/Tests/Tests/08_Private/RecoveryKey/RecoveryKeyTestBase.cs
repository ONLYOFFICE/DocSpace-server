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
/// Calls of the recovery key of the portal. The routes and the <c>recoveryKey</c> field go over raw HTTP: the pinned
/// DocSpace.API.SDK does not have them yet. shortcut: raw until the SDK is regenerated, then move to the SDK.
/// </summary>
public abstract class RecoveryKeyTestBase(AspireAppFixture fixture) : PrivacyRoomTestBase(fixture)
{
    protected const string CreatePath = "api/2.0/privacyroom/recoveryKey";
    protected const int RecoveryKeyCreatedAction = 5175;

    protected static string NewPublicKey(int bytes = 32) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    /// <summary>Sends <c>createRecoveryKey</c> as the current caller and returns the status and the response.</summary>
    protected async Task<(int Status, JsonElement Response)> CreateRecoveryKey(object? body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, CreatePath);
        if (body != null)
        {
            request.Content = body is string json ? new StringContent(json, Encoding.UTF8, "application/json") : JsonContent.Create(body);
        }

        using var response = await _filesClient.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var root = text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
        var answer = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("response", out var inner) ? inner : root;

        return ((int)response.StatusCode, answer);
    }

    /// <summary>The portal owner creates a key and the answer is returned.</summary>
    protected async Task<JsonElement> CreateRecoveryKeyAsOwner(string? publicKey = null)
    {
        await _filesClient.Authenticate(Owner);
        var (status, response) = await CreateRecoveryKey(new { publicKey = publicKey ?? NewPublicKey() });
        status.Should().Be(201, response.ToString());

        return response;
    }

    /// <summary><c>getFilesSettings</c> of the current caller, as JSON.</summary>
    protected async Task<JsonElement> FilesSettingsJson()
    {
        var raw = new RawApiClient(_filesClient);
        using var response = await raw.GetAsync("api/2.0/files/settings", TestContext.Current.CancellationToken);

        return await raw.ReadAsync<JsonElement>(response, TestContext.Current.CancellationToken);
    }

    /// <summary>The <c>recoveryKey</c> field of the current caller's file settings, or null when there is none.</summary>
    protected async Task<JsonElement?> RecoveryKeyInSettings()
    {
        return (await FilesSettingsJson()).TryGetProperty("recoveryKey", out var key) ? key : null;
    }

    /// <summary>The audit records of this portal with the action, of the user when one is named.</summary>
    protected async Task<long> AuditRecordsOf(int action, Guid? userId = null)
    {
        await using var connection = await Fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT COUNT(*) FROM audit_events WHERE tenant_id = @tenant AND action = @action AND (@user IS NULL OR user_id = @user);";
        command.Parameters.AddWithValue("@tenant", TenantId);
        command.Parameters.AddWithValue("@action", action);
        command.Parameters.AddWithValue("@user", userId?.ToString());

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }
}
