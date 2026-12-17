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

        await using (MigrationOperation.KeepMigrationFolder(folder, interval, NullLogger.Instance))
        {
            SetAge(folder, _old);
            await WaitUntil(() => GetAge(folder) < _margin);
        }

        SetAge(folder, _old);
        await Task.Delay(interval * 4, TestContext.Current.CancellationToken);
        GetAge(folder).Should().BeGreaterThanOrEqualTo(_old);
    }

    /// <summary>
    /// The job deletes its folder right after the mark is disposed, so that waits for a mark that is being set. The
    /// mark is held in the warning it logs when the folder may not be written to.
    /// </summary>
    [Fact]
    public async Task KeepMigrationFolder_JobEndsDuringAMark_WaitsForIt()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The owner of a folder sets its time here whatever its mode");

        var folder = CreateUpload(1, TimeSpan.Zero);
        using var logger = new BlockingLogger();
        var mark = MigrationOperation.KeepMigrationFolder(folder, TimeSpan.FromMilliseconds(50), logger);
        Task disposing;

        using (new DeniedAccess(folder, "WA"))
        {
            await WaitUntil(() => logger.Entered);
            disposing = mark.DisposeAsync().AsTask();
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        disposing.IsCompleted.Should().BeFalse();

        logger.Release();
        await disposing.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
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

        await upload.SetAsync(key, "folder", TimeSpan.FromSeconds(15), token: TestContext.Current.CancellationToken);

        (await job.GetOrDefaultAsync<string>(key, token: TestContext.Current.CancellationToken)).Should().Be("folder");
        await Task.Delay(TimeSpan.FromSeconds(16), TestContext.Current.CancellationToken);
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
    /// A folder the service may not read, at each level of the storage: its neighbours are still listed and cleaned,
    /// and the warning names the folder itself. Listing a folder does not open the folders in it.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Clean_AccessToAFolderIsDenied_IsLoggedAndTheOthersAreDeleted(int depth)
    {
        Assert.SkipWhen(!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess, "root reads a folder whatever its mode");

        string[] uploads = [.. new[] { 1, 10001, 10002, 10003, 10101, 20001 }.Select(id => CreateUpload(id, _old))];
        var storage = Path.Combine(_root, "Studio");
        var denied = Path.Combine([storage, .. Path.GetRelativePath(storage, uploads[2]).Split(Path.DirectorySeparatorChar).Take(depth)]);

        using (new DeniedAccess(denied, "RX"))
        {
            Clean();
        }

        uploads.Where(Directory.Exists).Should().BeEquivalentTo(uploads.Where(u => (u + Path.DirectorySeparatorChar).StartsWith(denied + Path.DirectorySeparatorChar, StringComparison.Ordinal)));
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain(denied + " ");
    }

    [Fact]
    public void Clean_HostIsStopping_StopsBeforeTheFolders()
    {
        var folder = CreateUpload(1, _old);

        var clean = () => Clean(new CancellationToken(true));

        clean.Should().Throw<OperationCanceledException>();
        Directory.Exists(folder).Should().BeTrue();
    }

    /// <summary>
    /// Denies access to the folder and what it holds until this is disposed: <paramref name="rights"/> of icacls on
    /// Windows, every right by the mode of the folder elsewhere.
    /// </summary>
    private sealed class DeniedAccess : IDisposable
    {
        private const string Everyone = "*S-1-1-0";

        private readonly string _path;
        private readonly UnixFileMode _mode;

        public DeniedAccess(string path, string rights)
        {
            _path = path;

            if (OperatingSystem.IsWindows())
            {
                Icacls("/deny", $"{Everyone}:(OI)(CI)({rights})");
            }
            else
            {
                _mode = File.GetUnixFileMode(path);
                File.SetUnixFileMode(path, UnixFileMode.None);
            }
        }

        public void Dispose()
        {
            if (OperatingSystem.IsWindows())
            {
                Icacls("/remove:d", Everyone);
            }
            else
            {
                File.SetUnixFileMode(_path, _mode);
            }
        }

        private void Icacls(string command, string rule)
        {
            using var process = Process.Start(new ProcessStartInfo("icacls", [_path, command, rule, "/q"]) { RedirectStandardOutput = true })!;
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            process.ExitCode.Should().Be(0, output);
        }
    }

    /// <summary>Holds whoever logs to it until it is released.</summary>
    private sealed class BlockingLogger : ILogger, IDisposable
    {
        private readonly ManualResetEventSlim _released = new();

        public bool Entered { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entered = true;
            _released.Wait();
        }

        public void Release() => _released.Set();

        public void Dispose()
        {
            _released.Set();
            _released.Dispose();
        }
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
