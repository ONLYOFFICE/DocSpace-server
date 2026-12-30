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
/// What the service extensions set up for every host that calls them, a standalone service and ASC.Monolith alike.
/// </summary>
[Collection(nameof(HostSetupCollection))]
public class HostServiceSetupTests
{
    [Fact]
    public void AddWebApiServices_LdapSchedules_AreKeptByTheInstanceTheContainerHandsOut()
    {
        // Registered by its type alone, the hosted service would be a second instance with schedules of its own.
        var services = new ServiceCollection();
        services.AddWebApiServices(Configuration());

        var hosted = services.Where(d => d.ServiceType == typeof(IHostedService)
            && (d.ImplementationType == typeof(LdapNotifyService) || d.ImplementationFactory?.Method.ReturnType == typeof(LdapNotifyService))).ToList();

        var instance = new LdapNotifyService(null!, null!, null!, null!, NullLogger<LdapNotifyService>.Instance);
        using var provider = new ServiceCollection().AddSingleton(instance).BuildServiceProvider();

        hosted.Should().ContainSingle().Which.ImplementationFactory.Should().NotBeNull();
        hosted[0].ImplementationFactory!(provider).Should().BeSameAs(instance);
    }

    [Fact]
    public void AddClearEventsServices_LoginHistoryCleanup_RunsInOneReplica()
    {
        var services = new ServiceCollection();

        services.AddClearEventsServices(Configuration());

        // The worker that registers the replica: only the active one of them runs the cleanup
        services.Select(d => d.ImplementationType).Should().Contain(typeof(RegisterInstanceWorkerService<ClearEventsService>));
    }

    [Theory]
    [InlineData("314572800", "3", 314572800UL)]
    [InlineData(null, null, 268435456UL)]
    [InlineData("0", "0", 268435456UL)]
    [InlineData("256MB", "two", 268435456UL)]
    public void AddFilesWorkerServices_LimitsTheMemoryOfImageMagick(string? memory, string? threads, ulong expectedMemory)
    {
        var (memoryBefore, threadsBefore, openClBefore) = (ResourceLimits.Memory, ResourceLimits.Thread, OpenCL.IsEnabled);

        try
        {
            new ServiceCollection().AddFilesWorkerServices(Configuration(
                ("thumbnail:ImageMagickMemoryLimit", memory),
                ("thumbnail:ImageMagickThreadLimit", threads)));

            ResourceLimits.Memory.Should().Be(expectedMemory);
            // The thread limit is not checked: on Windows ImageMagick kept it at 1 whatever was set
            OpenCL.IsEnabled.Should().BeFalse();
        }
        finally
        {
            (ResourceLimits.Memory, ResourceLimits.Thread, OpenCL.IsEnabled) = (memoryBefore, threadsBefore, openClBefore);
        }
    }

    [Theory]
    [InlineData("256MB", "two", 2)]
    [InlineData("1099511627777", "1025", 2)]
    [InlineData("314572800", "3", 0)]
    [InlineData(null, null, 0)]
    public async Task AddFilesWorkerServices_ImageMagickLimitItCannotUse_IsReportedWhenTheHostStarts(string? memory, string? threads, int warnings)
    {
        var (memoryBefore, threadsBefore, openClBefore) = (ResourceLimits.Memory, ResourceLimits.Thread, OpenCL.IsEnabled);

        try
        {
            var configuration = Configuration(("thumbnail:ImageMagickMemoryLimit", memory), ("thumbnail:ImageMagickThreadLimit", threads));
            using var log = new RecordingLoggerProvider();
            var services = new ServiceCollection();
            services.AddFilesWorkerServices(configuration);
            services.AddSingleton(configuration).AddLogging(logging => logging.ClearProviders().AddProvider(log));

            await using var provider = services.BuildServiceProvider();
            foreach (var task in services.Where(d => d.ServiceType == typeof(IStartupTask) && d.ImplementationType?.Assembly == typeof(FilesWorkerServiceExtensions).Assembly))
            {
                await ((IStartupTask)ActivatorUtilities.CreateInstance(provider, task.ImplementationType!)).ExecuteAsync(TestContext.Current.CancellationToken);
            }

            log.Entries.Where(e => e.Level == LogLevel.Warning && e.Message.Contains("thumbnail:ImageMagick")).Should().HaveCount(warnings);
        }
        finally
        {
            (ResourceLimits.Memory, ResourceLimits.Thread, OpenCL.IsEnabled) = (memoryBefore, threadsBefore, openClBefore);
        }
    }

    [Theory]
    [InlineData("/products/files/backupFileUpload.ashx", 1024L * 1024L * 1024L)]
    [InlineData("/api/2.0/people", 30_000_000L)]
    public async Task UseBackupMiddleware_LargeBodies_AreTakenOnlyByTheUploadOfABackup(string path, long expected)
    {
        var services = new ServiceCollection().AddLogging().AddOptions();
        services.AddBackupServices();
        await using var provider = services.BuildServiceProvider();
        var limit = new BodyLimit { MaxRequestBodySize = provider.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits.MaxRequestBodySize };
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Path = path;
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(limit);

        var app = new ApplicationBuilder(provider);
        app.UseBackupMiddleware();
        // The handler of the upload cannot be created without its services, but the limit is set before that
        try
        {
            await app.Build()(context);
        }
        catch (InvalidOperationException)
        {
        }

        limit.MaxRequestBodySize.Should().Be(expected);
        provider.GetRequiredService<IOptions<FormOptions>>().Value.MultipartBodyLengthLimit.Should().Be(new FormOptions().MultipartBodyLengthLimit);
    }

    [Fact]
    public void AddWebStudioHttpServices_RunsNothingInTheBackground()
    {
        var services = new ServiceCollection();

        services.AddWebStudioHttpServices();

        HostedServices(services).Should().BeEmpty();
    }

    [Fact]
    public void AddWebStudioSocketServices_RunsOnlyTheHub()
    {
        var services = new ServiceCollection();

        services.AddWebStudioSocketServices();

        HostedServices(services).Should().Equal(typeof(SocketHost));
    }

    [Fact]
    public void AddWebStudioBackgroundServices_RunsTheJobsWithoutTheHub()
    {
        var services = new ServiceCollection();

        services.AddWebStudioBackgroundServices(Configuration());

        HostedServices(services).Should().NotContain(typeof(SocketHost)).And.Contain(
        [
            typeof(WorkerService),
            typeof(MessageSenderService),
            typeof(DistributedTaskQueueService<RemovePortalOperation>),
            typeof(DistributedTaskQueueService<MigrationOperation>),
            typeof(MigrationFolderCleanerService),
            typeof(TopUpWalletService),
            typeof(RenewSubscriptionService)
        ]);
    }

    [Fact]
    public void AddWebStudioServices_AllParts_RegisterTheQuotaCheckersOnce()
    {
        var services = new ServiceCollection();

        services.AddWebStudioServices(Configuration());

        services.Where(d => d.ServiceType == typeof(ITenantQuotaFeatureChecker)).Select(d => d.ImplementationType)
            .Should().OnlyHaveUniqueItems().And.NotBeEmpty();
    }

    private sealed class BodyLimit : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => false;

        public long? MaxRequestBodySize { get; set; }
    }

    private static List<Type> HostedServices(ServiceCollection services)
    {
        return services.Where(d => d.ServiceType == typeof(IHostedService))
            .Select(d => d.ImplementationType ?? d.ImplementationFactory!.Method.ReturnType)
            .ToList();
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value)).Build();
    }
}
