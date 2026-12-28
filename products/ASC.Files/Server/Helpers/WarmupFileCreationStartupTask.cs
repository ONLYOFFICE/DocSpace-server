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

namespace ASC.Files.Helpers;

/// <summary>
/// Runs a part of the code of a file creation once before the first user does, who otherwise waits until JIT has
/// compiled it. The rest stays cold and is compiled during the first request.
/// </summary>
/// <remarks>
/// <para>
/// Runs: the construction of the services behind the endpoint, the reading of the template, the settings, the folder
/// and the access check, the distributed lock, the inserts of EF Core, the answer with its JSON, and the middleware
/// of a request without credentials.
/// </para>
/// <para>
/// Does not run: a successful authentication, the MVC filters after the authorization, the binding, the controller,
/// and the service and DAO methods that create the file, whose inserts are repeated here by hand. Neither does what
/// cannot be taken back: the content in the storage, the audit record and the events.
/// </para>
/// <para>
/// It works in the tenant of the installation-wide settings; only the request of the last step reads a portal, the
/// one its local address resolves to. The rows are rolled back, which still takes one id of the folders table.
/// </para>
/// </remarks>
public class WarmupFileCreationStartupTask(
    IServiceProvider provider,
    IServer server,
    IHostApplicationLifetime lifetime,
    IHttpClientFactory httpClientFactory,
    ILogger<WarmupFileCreationStartupTask> logger) : IWarmupStartupTask
{
    private const string Title = "warmup.docx";

    // Negative, because a new file gets the highest stored id plus one (FileIdAllocator)
    private const int EntryId = -1;

    private static readonly TimeSpan _requestTimeout = TimeSpan.FromMinutes(1);

    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        await Task.Yield();

        // the sign-in below must not reach the context that the hosted services and the queued jobs inherit
        CustomSynchronizationContext.CreateContext();

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.ApplicationStopping);
        cancellationToken = stopping.Token;

        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;

        await RunStepAsync("sign in", () => SignInAsync(services), cancellationToken);
        await RunStepAsync("services", () => ResolveServicesAsync(services), cancellationToken);
        await RunStepAsync("template", () => ReadTemplateAsync(services, cancellationToken), cancellationToken);
        await RunStepAsync("checks", () => RunChecksAsync(services, cancellationToken), cancellationToken);
        await RunStepAsync("rows", () => InsertAndRollBackAsync(services, cancellationToken), cancellationToken);
        await RunStepAsync("answer", () => SerializeAnswerAsync(services, cancellationToken), cancellationToken);
        await RunStepAsync("request", () => SendAnonymousRequestAsync(cancellationToken), cancellationToken);
    }

    private async Task RunStepAsync(string step, Func<Task> action, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var start = TimeProvider.System.GetTimestamp();
        try
        {
            await action();
            logger.InfoWarmupStepCompleted(step, TimeProvider.System.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // the service stops, and with it the warm-up
        }
        catch (Exception exception)
        {
            logger.WarnWarmupStepFailed(step, exception);
        }
    }

    private static async Task SignInAsync(IServiceProvider services)
    {
        await services.GetRequiredService<TenantManager>().SetCurrentTenantAsync(Tenant.DefaultTenant);
        await services.GetRequiredService<SecurityContext>().AuthenticateMeWithoutCookieAsync(ASC.Core.Configuration.Constants.CoreSystem);
    }

    private static Task ResolveServicesAsync(IServiceProvider services)
    {
        services.GetRequiredService<FilesControllerHelper>();
        services.GetRequiredService<GlobalFolderHelper>();

        return Task.CompletedTask;
    }

    private static async Task ReadTemplateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var globalStore = services.GetRequiredService<GlobalStore>();
        var storeTemplate = await globalStore.GetStoreTemplateAsync();
        var template = await globalStore.GetNewDocTemplate(services, storeTemplate, FileUtility.GetFileExtension(Title), CultureInfo.CurrentCulture);
        if (template != null)
        {
            await using var stream = await template.GetStreamAsync();
            await stream.CopyToAsync(Stream.Null, cancellationToken);
        }
    }

    private static async Task RunChecksAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<SetupInfo>().MaxChunkedUploadSize(services.GetRequiredService<TenantManager>(), services.GetRequiredService<MaxTotalSizeStatistic>());
        await services.GetRequiredService<SettingsManager>().LoadAsync<TenantUserQuotaSettings>();

        var folderDao = services.GetRequiredService<IDaoFactory>().GetFolderDao<int>();
        await folderDao.GetFolderIDUserAsync(false);
        await folderDao.GetFolderAsync(EntryId);

        var folder = services.GetRequiredService<Folder<int>>();
        folder.Id = EntryId;
        folder.FolderType = FolderType.USER;
        folder.RootFolderType = FolderType.USER;
        await services.GetRequiredService<FileSecurity>().CanCreateAsync(folder);

        await using var warmupLock = await services.GetRequiredService<IDistributedLockProvider>()
            .TryAcquireFairLockAsync($"warmup_{Guid.NewGuid()}", cancellationToken: cancellationToken);
    }

    private static async Task InsertAndRollBackAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var userId = services.GetRequiredService<AuthContext>().CurrentAccount.ID;
        var contextFactory = services.GetRequiredService<IDbContextFactory<FilesDbContext>>();
        await using var filesDbContext = await contextFactory.CreateDbContextAsync(cancellationToken);
        var strategy = filesDbContext.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            // a repeated attempt must not add the rows of the refused one again
            filesDbContext.ChangeTracker.Clear();

            await using var transaction = await filesDbContext.Database.BeginTransactionAsync(cancellationToken);
            var now = DateTime.UtcNow;

            var folder = new DbFolder
            {
                Title = Title,
                FolderType = FolderType.DEFAULT,
                CreateBy = userId,
                CreateOn = now,
                ModifiedBy = userId,
                ModifiedOn = now,
                TenantId = Tenant.DefaultTenant
            };
            await filesDbContext.Folders.AddAsync(folder, cancellationToken);
            await filesDbContext.SaveChangesAsync(cancellationToken);

            await filesDbContext.Tree.AddAsync(new DbFolderTree { FolderId = folder.Id, ParentId = folder.Id, Level = 0 }, cancellationToken);
            await filesDbContext.AddOrUpdateAsync(r => r.BunchObjects, new DbFilesBunchObjects
            {
                TenantId = Tenant.DefaultTenant,
                RightNode = $"{FileConstant.ModuleId}/warmup/{Guid.NewGuid()}",
                LeftNode = folder.Id.ToString(CultureInfo.InvariantCulture)
            });
            await filesDbContext.Files.AddAsync(new DbFile
            {
                Id = EntryId,
                Version = 1,
                VersionGroup = 1,
                CurrentVersion = true,
                ParentId = folder.Id,
                Title = Title,
                CreateBy = userId,
                CreateOn = now,
                ModifiedBy = userId,
                ModifiedOn = now,
                TenantId = Tenant.DefaultTenant
            }, cancellationToken);
            await filesDbContext.SaveChangesAsync(cancellationToken);

            await transaction.RollbackAsync(cancellationToken);
        });
    }

    private static async Task SerializeAnswerAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var userId = services.GetRequiredService<AuthContext>().CurrentAccount.ID;
        var file = services.GetRequiredService<File<int>>();
        file.Id = EntryId;
        file.Title = Title;
        file.CreateBy = userId;
        file.CreateOn = DateTime.UtcNow;
        file.ModifiedBy = userId;
        file.ModifiedOn = DateTime.UtcNow;
        file.RootFolderType = FolderType.USER;
        file.RootCreateBy = userId;

        var answer = await services.GetRequiredService<FileDtoHelper>().GetAsync(file);
        var options = services.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
        await JsonSerializer.SerializeAsync<object>(Stream.Null, answer, options, cancellationToken);
    }

    /// <summary>
    /// Asks this process to create a file without any credentials. The request passes the middleware and the routing,
    /// and the authorization filter, the first one of MVC, refuses it before the other filters and the controller.
    /// </summary>
    private async Task SendAnonymousRequestAsync(CancellationToken cancellationToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(cancellationToken);

        var address = server.Features.Get<IServerAddressesFeature>()?.Addresses
            .Select(BindingAddress.Parse)
            .FirstOrDefault(binding => binding.Scheme == Uri.UriSchemeHttp && !binding.IsUnixPipe && !binding.IsNamedPipe);
        if (address == null)
        {
            throw new InvalidOperationException("The service listens on no plain HTTP address.");
        }

        var host = address.Host is "0.0.0.0" or "[::]" or "*" or "+" ? "127.0.0.1" : address.Host;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_requestTimeout);

        using var content = JsonContent.Create(new { title = Title });
        using var response = await httpClientFactory.CreateClient("customHttpClientNoCookie")
            .PostAsync($"http://{host}:{address.Port}/api/2.0/files/@my/file", content, timeout.Token);

        // any other answer comes from an earlier part of the pipeline, or from no service at all
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            throw new HttpRequestException($"The request was answered with {(int)response.StatusCode} instead of 401.");
        }
    }
}
