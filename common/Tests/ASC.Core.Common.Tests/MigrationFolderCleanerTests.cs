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
/// Which upload folders of the data import the background pass deletes (bug 86188), on a real disk, and the mark a
/// job sets on the folder it uses.
/// </summary>
[Trait("Bug", "86188")]
public sealed class MigrationFolderCleanerTests : IDisposable
{
    private static readonly TimeSpan _margin = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _old = MigrationFolderCleanerService.AbandonedAfter + _margin;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "migration-cleaner-" + Guid.NewGuid().ToString("N"));
    private readonly RecordingLogger<MigrationFolderCleanerService> _logger = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public void Ages_AreADayForThePathTwoForTheFolderAndAnHourForTheMark()
    {
        MigrationOperation.MigrationFolderLifetime.Should().Be(TimeSpan.FromDays(1));
        MigrationFolderCleanerService.AbandonedAfter.Should().Be(TimeSpan.FromDays(2));
        MigrationOperation.MigrationFolderMarkInterval.Should().Be(TimeSpan.FromHours(1));
    }

    [Fact]
    public void Clean_FolderOfTheAge_IsDeletedWithEverythingInIt()
    {
        var folder = CreateUpload(1, _old);

        Clean();

        Directory.Exists(folder).Should().BeFalse();
        _logger.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void Clean_FolderBelowTheAge_IsKept()
    {
        var folder = CreateUpload(1, MigrationFolderCleanerService.AbandonedAfter - _margin);

        Clean();

        File.Exists(Path.Combine(folder, "nc.zip")).Should().BeTrue();
    }

    /// <summary>
    /// Nobody is asked which portals exist, so the folder of a removed portal goes too, and the layout of the
    /// storage holds for an id past a million, whose path starts with three digits.
    /// </summary>
    [Fact]
    public void Clean_FoldersOfSeveralPortals_AreAllDeleted()
    {
        string[] folders = [CreateUpload(1, _old), CreateUpload(1, _old), CreateUpload(4321, _old), CreateUpload(1234567, _old)];

        Clean();

        folders.Should().OnlyContain(f => !Directory.Exists(f));
    }

    /// <summary>
    /// An import can outlive the age of its folder. The queue of the jobs may not show it then, so the job marks the
    /// folder itself.
    /// </summary>
    [Fact]
    public void Clean_OldFolderAJobHasTaken_IsKept()
    {
        var importing = CreateUpload(1, _old);
        var abandoned = CreateUpload(1, _old);

        using (MigrationOperation.KeepMigrationFolder(importing, TimeSpan.FromHours(1), NullLogger.Instance))
        {
            Clean();
        }

        Directory.Exists(importing).Should().BeTrue();
        Directory.Exists(abandoned).Should().BeFalse();
    }

    [Fact]
    public async Task KeepMigrationFolder_WhileTheJobRuns_MarksTheFolderAgainAndStopsWithIt()
    {
        var folder = CreateUpload(1, TimeSpan.Zero);
        var interval = TimeSpan.FromMilliseconds(50);

        using (MigrationOperation.KeepMigrationFolder(folder, interval, NullLogger.Instance))
        {
            SetAge(folder, _old);
            await WaitUntil(() => GetAge(folder) < _margin);
        }

        // a mark that was being set when the job ended may still land, so the age is put back until it stays
        await WaitUntil(() =>
        {
            SetAge(folder, _old);
            Thread.Sleep(interval * 4);
            return GetAge(folder) >= _old;
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("deleted")]
    public void KeepMigrationFolder_NoFolder_CreatesNothingAndLogsNothing(string? name)
    {
        var logger = new RecordingLogger<MigrationOperation>();
        var folder = name == null ? null : Path.Combine(_root, name);

        MigrationOperation.KeepMigrationFolder(folder, TimeSpan.FromHours(1), logger).Dispose();

        Directory.Exists(_root).Should().BeFalse();
        logger.Warnings.Should().BeEmpty();
    }

    /// <summary>
    /// The cache of the services gives no path past its time, so a job that starts later than
    /// <see cref="MigrationOperation.MigrationFolderLifetime"/> takes no folder. The upload writes the path in Web.Api
    /// and the job reads it in Web.Studio: two processes over one distributed level, or one process without Redis. The
    /// copy the reader keeps in its memory ends with the path, not with the longer default duration of the cache.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UploadPath_PastItsTimeInTheCache_IsNotReadAnyMore(bool twoProcesses)
    {
        var distributed = twoProcesses ? new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())) : null;
        using var upload = ServiceHybridCache.Create(distributed);
        using var other = ServiceHybridCache.Create(distributed);
        var job = twoProcesses ? other : upload;
        var key = MigrationOperation.GetMigrationFolderCacheKey(1);

        await upload.SetAsync(key, "folder", TimeSpan.FromSeconds(5), token: TestContext.Current.CancellationToken);

        (await job.GetOrDefaultAsync<string>(key, token: TestContext.Current.CancellationToken)).Should().Be("folder");
        await Task.Delay(TimeSpan.FromSeconds(6), TestContext.Current.CancellationToken);
        (await job.GetOrDefaultAsync<string>(key, token: TestContext.Current.CancellationToken)).Should().BeNull();
    }

    [Fact]
    public void Clean_OtherFoldersOfThePortal_AreKept()
    {
        var upload = CreateUpload(1, _old);
        var portal = Path.Combine(_root, "Studio", "00", "00", "01");
        string[] others =
        [
            Path.Combine(portal, "log", "migration", "old"),
            Path.Combine(portal, "customnavigation", "old"),
            Path.Combine(_root, "Studio", "default", "a", "b", "migration", "old"),
            Path.Combine(_root, "Studio", "1", "2", "3", "migration", "old"),
            Path.Combine(_root, "Products", "00", "00", "01", "migration", "old")
        ];

        foreach (var other in others)
        {
            Directory.CreateDirectory(other);
            SetAge(other, _old);
        }

        Clean();

        others.Should().OnlyContain(p => Directory.Exists(p));
        Directory.Exists(upload).Should().BeFalse();
        Directory.Exists(Path.Combine(portal, "migration")).Should().BeTrue();
    }

    [Fact]
    public void Clean_NothingWasEverUploaded_DoesNothing()
    {
        Clean();

        Directory.Exists(_root).Should().BeFalse();
        _logger.Warnings.Should().BeEmpty();
    }

    /// <summary>An open file keeps its folder on Windows only, so the case cannot be set up elsewhere.</summary>
    [Fact]
    public void Clean_FolderInUse_IsLoggedAndTheOthersAreDeleted()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "An open file does not stop the deletion of its folder here");

        var locked = CreateUpload(1, _old);
        var other = CreateUpload(2, _old);

        using (File.Open(Path.Combine(locked, "nc.zip"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Clean();
        }

        Directory.Exists(locked).Should().BeTrue();
        Directory.Exists(other).Should().BeFalse();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain(locked).And.Contain("was not deleted");
    }

    /// <summary>
    /// A file in the place of the folder stands for a folder that cannot be read; the error it gives was seen on
    /// Windows only.
    /// </summary>
    [Fact]
    public void Clean_FolderOfAPortalCannotBeRead_IsLoggedAndTheOthersAreDeleted()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Not checked which error a file in the place of a folder gives here");

        var unreadable = Path.Combine(_root, "Studio", "00", "00", "01", "migration");
        Directory.CreateDirectory(Path.GetDirectoryName(unreadable)!);
        File.WriteAllText(unreadable, "not a folder");
        var other = CreateUpload(2, _old);

        Clean();

        Directory.Exists(other).Should().BeFalse();
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain(unreadable).And.Contain("was not searched");
    }

    [Fact]
    public void Clean_HostIsStopping_StopsBeforeTheFolders()
    {
        var folder = CreateUpload(1, _old);

        var clean = () => Clean(new CancellationToken(true));

        clean.Should().Throw<OperationCanceledException>();
        Directory.Exists(folder).Should().BeTrue();
    }

    /// <summary>What an upload and a successful parse leave: the archive and the tree unpacked next to it.</summary>
    private string CreateUpload(int tenantId, TimeSpan age)
    {
        var folder = Path.Combine([_root, "Studio", .. TenantPath.CreatePath(tenantId).Split('/'), "migration", Path.GetRandomFileName()]);
        Directory.CreateDirectory(Path.Combine(folder, "nc", "data"));
        File.WriteAllText(Path.Combine(folder, "nc.zip"), "archive");
        File.WriteAllText(Path.Combine(folder, "nc", "data", "readme.txt"), "content");
        SetAge(folder, age);

        return folder;
    }

    private static void SetAge(string folder, TimeSpan age)
    {
        Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow - age);
    }

    private static TimeSpan GetAge(string folder)
    {
        return DateTime.UtcNow - Directory.GetLastWriteTimeUtc(folder);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (!condition())
        {
            DateTime.UtcNow.Should().BeBefore(deadline);
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private void Clean(CancellationToken? cancellationToken = null)
    {
        // the migration module as buildtools/config/storage.json declares it
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["$STORAGE_ROOT"] = _root,
                ["storage:handler:0:name"] = "disc",
                ["storage:module:0:name"] = "migration",
                ["storage:module:0:type"] = "disc",
                ["storage:module:0:path"] = @"$STORAGE_ROOT\Studio\{0}\migration"
            })
            .Build();

        using var service = new MigrationFolderCleanerService(
            _logger,
            new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            new StorageFactoryConfig(configuration, new StorageConfigExtension(configuration)),
            new PathUtils(configuration, new HostingEnvironment { ContentRootPath = _root }));

        service.Clean(DateTime.UtcNow, cancellationToken ?? TestContext.Current.CancellationToken);
    }
}
