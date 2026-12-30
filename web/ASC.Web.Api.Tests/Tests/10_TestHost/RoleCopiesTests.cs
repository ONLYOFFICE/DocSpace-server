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

namespace ASC.Web.Api.Tests.Tests._10_TestHost;

/// <summary>What two copies of a role share: the requests of the tests and the background services of the cluster stack.</summary>
[Trait("Category", "TestHost")]
public class RoleCopiesTests(AspireAppFixture fixture)
{
    private static readonly TimeSpan _settleTimeout = TimeSpan.FromMinutes(3);

    // One of the services each role registers: a pass over the others alone does not show that the role's copies started
    private static readonly Dictionary<string, string> _serviceOfRole = new()
    {
        [Constants.ApiRole] = "WebApiNotifySchedulerService",
        [Constants.WorkerRole] = "ClearEventsService",
        [Constants.FilesWorkerRole] = "AutoCleanTrashService",
        [Constants.BackupWorkerRole] = "BackupSchedulerService"
    };

    [Fact]
    public void CopiedRoles_NamesSeparatedByCommas_AreRead()
    {
        Constants.CopiedRoles(null).Should().BeEmpty();
        Constants.CopiedRoles(" Worker, files-worker,worker").Should().Equal(Constants.WorkerRole, Constants.FilesWorkerRole);
        Constants.CopiedRoles("all").Should().HaveCount(7);
    }

    [Fact]
    public void CopiedRoles_AnUnknownName_IsRefused()
    {
        var read = () => Constants.CopiedRoles("worker,studio");

        read.Should().Throw<InvalidOperationException>().WithMessage("'studio'*");
    }

    [Fact]
    public async Task Requests_OfOneClient_TakeTurnsBetweenTheCopies()
    {
        // Arrange
        var recorder = new PortRecorder();
        using var client = new HttpClient(new RoleCopies(recorder, 5000, 6000));

        // Act
        foreach (var port in (int[])[5000, 5000, 5007, 5000])
        {
            using var response = await client.GetAsync(new Uri($"http://localhost:{port}/api"), TestContext.Current.CancellationToken);
        }

        // Assert: a request to another service is not redirected and does not take a turn
        recorder.Ports.Should().Equal(5000, 6000, 5007, 5000);
    }

    [Fact]
    public async Task BackgroundServices_OfARoleInTwoCopies_AreActiveInOneOfThem()
    {
        var expected = _serviceOfRole.Where(r => ServiceLogs.CopiedRoles.Contains(r.Key)).Select(r => r.Value).ToList();
        Assert.SkipUnless(expected.Count > 0,
            $"No role with background services runs in two copies: set {ServiceLogs.ClusterCopiesVariable}.");

        // Arrange: the registrations are the services' own, no API call returns them
        await using var connection = await fixture.OpenDatabaseAsync(TestContext.Current.CancellationToken);
        var deadline = DateTime.UtcNow + _settleTimeout;
        List<(string Service, int Copies, int Active)> services;

        // Act: each copy registers itself, then the first of them becomes the active one
        do
        {
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            services = await ReadAsync();
        }
        while (DateTime.UtcNow < deadline && (!expected.All(IsRegistered) || services.Any(s => s is not { Copies: 2, Active: 1 })));

        // Assert: and it stays the only one
        expected.Where(name => !IsRegistered(name)).Should().BeEmpty("each copied role registers its services");

        for (var i = 0; i < 10; i++)
        {
            services.Should().NotBeEmpty().And.OnlyContain(s => s.Copies == 2 && s.Active == 1);

            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            services = await ReadAsync();
        }

        bool IsRegistered(string name) => services.Any(s => s.Service.Contains(name, StringComparison.Ordinal));

        async Task<List<(string, int, int)>> ReadAsync()
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT worker_type_name, COUNT(*), CAST(SUM(is_active) AS SIGNED) FROM hosting_instance_registration GROUP BY worker_type_name";

            await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            var rows = new List<(string, int, int)>();

            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                rows.Add((reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2)));
            }

            return rows;
        }
    }

    private sealed class PortRecorder : HttpMessageHandler
    {
        public List<int> Ports { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Ports.Add(request.RequestUri!.Port);

            return Task.FromResult(new HttpResponseMessage());
        }
    }
}
