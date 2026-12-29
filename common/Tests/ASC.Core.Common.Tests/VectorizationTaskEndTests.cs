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

namespace ASC.Core.Common.Tests;

public sealed class VectorizationTaskEndTests : IDisposable
{
    private const int TenantId = 1;
    private const string StoppedByAFailure =
        """{"took":1,"timed_out":false,"total":2,"deleted":1,"batches":1,"version_conflicts":0,"noops":0,"retries":{"bulk":0,"search":0},"throttled_millis":0,"requests_per_second":-1.0,"throttled_until_millis":0,"failures":[{"index":"files_embeddings","id":"1","cause":{"type":"es_rejected_execution_exception","reason":"rejected"},"status":429}]}""";

    private readonly FusionCache _cache = new(new FusionCacheOptions());
    private readonly HttpStub _openSearch = HttpStub.AtRoot(request =>
        StubResponse.Json(HttpStatusCode.OK, IsDelete(request) ? StoppedByAFailure : """{"acknowledged":true}"""));
    private int _published;
    private int _released;

    public void Dispose()
    {
        _cache.Dispose();
        _openSearch.Dispose();
    }

    [Fact]
    public async Task RunJob_ChunksOfADeletedFileAreNotDeleted_PublishesTheEndAndReleasesTheHeartBeat()
    {
        await RunAsync(deleted: true, publicationFails: false);

        _openSearch.Requests.Count(IsDelete).Should().Be(2);
        _published.Should().Be(1);
        _released.Should().Be(1);
    }

    [Fact]
    public async Task RunJob_TheEndIsNotPublished_ReleasesTheHeartBeat()
    {
        await RunAsync(deleted: false, publicationFails: true);

        _published.Should().Be(1);
        _released.Should().Be(1);
    }

    private async Task RunAsync(bool deleted, bool publicationFails)
    {
        var tenants = StubProxy<ITenantService>.Create(new()
        {
            [nameof(ITenantService.GetTenantAsync)] = _ => Task.FromResult(new Tenant(TenantId, "portal"))
        });
        var tenantManager = new TenantManager(tenants, null!, null!, null!, null!, null!, null!);
        var securityContext = new SecurityContext(null!, null!, new AuthManager(null!, null!, null!, tenantManager), new AuthContext(new HttpContextAccessor()),
            tenantManager, null!, null!, null!, NullLogger<SecurityContext>.Instance, null!);

        await _cache.SetAsync($"{TenantAiAccessSettings.ID}{TenantId}{Guid.Empty}", new TenantAiAccessSettings { Enabled = true },
            TimeSpan.FromMinutes(5), token: TestContext.Current.CancellationToken);

        var fileDao = StubProxy<IFileDao<int>>.Create(new()
        {
            [nameof(IFileDao<int>.IsVectorizationDeletedAsync)] = _ => Task.FromResult(deleted),
            [nameof(IFileDao<int>.SetVectorizationStatusAsync)] = _ => Task.CompletedTask,
            [nameof(IFileDao<int>.GetFileAsync)] = _ => Task.FromResult<File<int>>(null!)
        });
        var folderDao = StubProxy<IFolderDao<int>>.Create([]);
        var daoFactory = StubProxy<IDaoFactory>.Create(new()
        {
            [nameof(IDaoFactory.GetFileDao)] = _ => fileDao,
            [nameof(IDaoFactory.GetFolderDao)] = _ => folderDao
        });
        var heartBeat = StubProxy<IHeartBeat>.Create(new()
        {
            [nameof(IHeartBeat.StopAsync)] = _ =>
            {
                _released++;

                return ValueTask.CompletedTask;
            }
        });
        var heartBeats = StubProxy<IHeartBeatFactory>.Create(new() { [nameof(IHeartBeatFactory.CreateAsync)] = _ => ValueTask.FromResult(heartBeat) });

        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(heartBeats)
            .AddSingleton(CreateVectorStore())
            .AddSingleton(tenantManager)
            .AddSingleton(securityContext)
            .AddSingleton(provider => new SettingsManager(provider, NullLogger<SettingsManager>.Instance, null!, tenantManager, null!, _cache))
            .AddSingleton(new SocketManager(tenantManager, null!, null!, null!, null!, null!, null!, null!))
            .AddSingleton(daoFactory)
            .BuildServiceProvider();

        var task = new VectorizationTask(services.GetRequiredService<IServiceScopeFactory>())
        {
            Publication = _ =>
            {
                _published++;

                return publicationFails ? Task.FromException(new TimeoutException("Redis")) : Task.CompletedTask;
            }
        };
        task.Init(TenantId, ASC.Core.Configuration.Constants.CoreSystem.ID, 7);

        await task.RunJob(TestContext.Current.CancellationToken);

        task.Status.Should().Be(DistributedTaskStatus.Failted);
    }

    private VectorStore CreateVectorStore()
    {
        var url = new Uri(_openSearch.Url);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:0:name"] = "default",
            ["elastic:Scheme"] = url.Scheme,
            ["elastic:Host"] = url.Host,
            ["elastic:Port"] = url.Port.ToString(CultureInfo.InvariantCulture)
        }).Build();

        return new VectorStore(new ElasticClient(NullLogger<ElasticClient>.Instance, new ElasticSettings(new ConfigurationExtension(configuration))));
    }

    private static bool IsDelete(StubRequest request)
    {
        return request.Path.EndsWith("/_delete_by_query", StringComparison.Ordinal);
    }
}
