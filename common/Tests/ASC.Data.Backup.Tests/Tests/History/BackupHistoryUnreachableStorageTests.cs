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

namespace ASC.Data.Backup.Tests.Tests.History;

/// <summary>
/// GET /api/2.0/backup/getbackuphistory while a third-party storage fails for a while: the archive stays in place,
/// so its record is back once the storage answers. The storage is a Nextcloud user of the test's own.
/// </summary>
public class BackupHistoryUnreachableStorageTests(AspireAppFixture fixture) : BackupFunctionalTestBase(fixture)
{
    // DocSpace keeps what it read of a third-party folder, a "not found" included, for a minute (ProviderInfoHelper._cacheExpiration), so a record hidden during the outage may come back only after that
    private static readonly TimeSpan _historyTimeout = TimeSpan.FromMinutes(2);

    [Fact]
    [Trait("Category", "Bug")]
    [Trait("Bug", "86521")]
    public async Task GetBackupHistory_ThirdPartyStorageFailsForAWhile_KeepsTheRecord()
    {
        // Arrange - a Nextcloud user of its own, connected as the backup storage, and a backup in it
        var ct = TestContext.Current.CancellationToken;
        var nextcloudUrl = Environment.GetEnvironmentVariable("NEXTCLOUD_URL") ?? "";
        var adminLogin = Environment.GetEnvironmentVariable("NEXTCLOUD_LOGIN") ?? "";
        var adminPassword = Environment.GetEnvironmentVariable("NEXTCLOUD_PASSWORD") ?? "";

        Assert.SkipWhen(
            nextcloudUrl == "" || adminLogin == "" || adminPassword == "",
            "Nextcloud is not configured: set NEXTCLOUD_URL, NEXTCLOUD_LOGIN and NEXTCLOUD_PASSWORD.");

        Assert.SkipWhen(
            Fixture.OnMonolithStack,
            "The Monolith writes the backup and reads the history in one process, so the history may read the archive from the memory the backup filled and miss the outage.");

        var origin = nextcloudUrl[..nextcloudUrl.IndexOf("/remote.php/", StringComparison.Ordinal)];
        var login = $"bkp{Guid.NewGuid():N}"[..20];
        var password = $"Qx!{Guid.NewGuid():N}";
        var davUrl = $"{origin}/remote.php/dav/files/{login}/";

        using var admin = CreateNextcloudClient(origin, adminLogin, adminPassword);

        try
        {
            using (var created = await admin.PostAsync(
                "ocs/v2.php/cloud/users?format=json",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["userid"] = login, ["password"] = password }),
                ct))
            {
                created.IsSuccessStatusCode.Should().BeTrue("the Nextcloud admin must be able to create a user");
            }

            await _filesClient.Authenticate(Owner);

            var folder = await _thirdPartyIntegrationApi.SaveThirdPartyBackupAsync(
                new ThirdPartyBackupRequestDto
                {
                    Url = davUrl,
                    Login = login,
                    Password = password,
                    CustomerTitle = "Nextcloud Backup",
                    ProviderKey = "Nextcloud"
                },
                ct);

            await ActAsAsync(BackupCaller.Owner);

            var job = await StartBackupAsync(new StartBackupRequestDto
            {
                StorageType = BackupStorageType.ThridpartyDocuments,
                StorageParams = [new ItemKeyValuePairObjectObject("folderId", folder.Response.Id)]
            });

            // No history read before the outage: it would cache the archive for a minute (ProviderInfoHelper).
            await WaitForBackupToFinishAsync(job.TaskId, readHistory: false);

            // Act - disable the storage account, read the history, enable it back, read again
            await SetNextcloudUserEnabledAsync(admin, login, enabled: false);
            (await CanSignInAsync(origin, davUrl, login, password)).Should().BeFalse("the storage refuses the disabled account");

            var duringOutage = await ReadHistoryIdsAsync();

            await SetNextcloudUserEnabledAsync(admin, login, enabled: true);
            (await CanSignInAsync(origin, davUrl, login, password)).Should().BeTrue("the storage accepts the account again");

            var afterOutage = await WaitForHistoryRecordAsync(job.TaskId);

            // Assert
            afterOutage.Should().Contain(
                job.TaskId,
                "the archive never left the storage, so its record is back once the storage answers and what DocSpace remembered of the outage has expired (during the outage the history held {0})",
                duringOutage.Contains(job.TaskId) ? "the record" : "no record");
        }
        finally
        {
            try
            {
                using var _ = await admin.DeleteAsync($"ocs/v2.php/cloud/users/{login}?format=json", CancellationToken.None);
            }
            catch (HttpRequestException)
            {
                // best effort: must not mask the test's outcome
            }
        }
    }

    private HttpClient CreateNextcloudClient(string origin, string login, string password)
    {
        var client = Fixture.CreateExternalClient(new Uri($"{origin}/"));

        client.DefaultRequestHeaders.Add("Authorization", $"Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login}:{password}"))}");
        client.DefaultRequestHeaders.Add("OCS-APIRequest", "true");

        return client;
    }

    private static async Task SetNextcloudUserEnabledAsync(HttpClient admin, string login, bool enabled)
    {
        using var changed = await admin.PutAsync(
            $"ocs/v2.php/cloud/users/{login}/{(enabled ? "enable" : "disable")}?format=json",
            null,
            TestContext.Current.CancellationToken);

        changed.IsSuccessStatusCode.Should().BeTrue("the Nextcloud admin must be able to disable and enable the user it created");
    }

    private async Task<bool> CanSignInAsync(string origin, string davUrl, string login, string password)
    {
        using var user = CreateNextcloudClient(origin, login, password);
        using var propfind = new HttpRequestMessage(new HttpMethod("PROPFIND"), davUrl);
        propfind.Headers.Add("Depth", "0");

        using var answer = await user.SendAsync(propfind, TestContext.Current.CancellationToken);

        return answer.IsSuccessStatusCode;
    }

    /// <summary>Polls the history until it holds the record or the deadline passes; returns the ids of the last read.</summary>
    private async Task<List<string>> WaitForHistoryRecordAsync(string taskId)
    {
        var deadline = DateTime.UtcNow + _historyTimeout;

        while (true)
        {
            var ids = await ReadHistoryIdsAsync();

            if (ids.Contains(taskId) || DateTime.UtcNow >= deadline)
            {
                return ids;
            }

            await Task.Delay(2_000, TestContext.Current.CancellationToken);
        }
    }
}
