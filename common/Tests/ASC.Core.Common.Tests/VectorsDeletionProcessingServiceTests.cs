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

/// <summary>
/// What the log says of a delete of the vectors of deleted files that failed, and of one that did not.
/// </summary>
public class VectorsDeletionProcessingServiceTests
{
    private readonly RecordingLogger<VectorsDeletionProcessingService> _logger = new();

    [Fact]
    public async Task Delete_FailsForSeveralFiles_IsOneError()
    {
        await ProcessAsync(_ => throw new TimeoutException("opensearch"), () => ValueTask.CompletedTask, 11, 12);

        _logger.Errors.Should().ContainSingle();
        _logger.Errors[0].Should().Contain("file 11 ").And.Contain("were not deleted");
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_TheHeartBeatIsNotReleased_IsNotLoggedAsAFailedDelete()
    {
        await ProcessAsync(_ => Task.FromResult(false), () => ValueTask.FromException(new TimeoutException("redis")), 11);

        _logger.Errors.Should().BeEmpty();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain("heartbeat").And.Contain("file 11 ");
    }

    private async Task ProcessAsync(Func<object?[]?, object?> isDeleted, Func<ValueTask> release, params int[] fileIds)
    {
        var tenants = StubProxy<ITenantService>.Create(new() { [nameof(ITenantService.GetTenantAsync)] = _ => Task.FromResult(new Tenant(1, "portal")) });
        var fileDao = StubProxy<IFileDao<int>>.Create(new() { [nameof(IFileDao<int>.IsVectorizationDeletedAsync)] = isDeleted });
        var heartBeat = StubProxy<IHeartBeat>.Create(new() { [nameof(IHeartBeat.StopAsync)] = _ => release() });

        await using var services = new ServiceCollection()
            .AddScoped(_ => new TenantManager(tenants, null!, null!, null!, null!, null!, null!))
            .AddSingleton(StubProxy<IDaoFactory>.Create(new() { [nameof(IDaoFactory.GetFileDao)] = _ => fileDao }))
            .AddSingleton(StubProxy<IHeartBeatFactory>.Create(new() { [nameof(IHeartBeatFactory.CreateAsync)] = _ => ValueTask.FromResult(heartBeat) }))
            .BuildServiceProvider();

        var channel = Channel.CreateUnbounded<VectorsDeletionIntegrationEvent>();
        foreach (var fileId in fileIds)
        {
            channel.Writer.TryWrite(new VectorsDeletionIntegrationEvent(Guid.Empty, 1) { FileId = fileId });
        }

        channel.Writer.Complete();

        using var service = new VectorsDeletionProcessingService(services.GetRequiredService<IServiceScopeFactory>(), _logger, channel.Reader);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await service.ExecuteTask!;
    }
}
