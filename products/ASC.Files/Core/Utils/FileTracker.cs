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

using ZiggyCreatures.Caching.Fusion.Events;

namespace ASC.Web.Files.Utils;

[Singleton]
public class FileTrackerHelper(IFusionCache cache, IServiceProvider serviceProvider, ILogger<FileTrackerHelper> logger)
{
    private const string Tracker = "filesTracker";

    // The key of the copy a cache without a distributed level keeps, see SetTrackerAsync. It does not begin with
    // Tracker, so MemoryOnEviction tells the two apart by the key.
    private const string KeptTracker = "filesKeptTracker";

    private static readonly TimeSpan _trackTimeout = TimeSpan.FromSeconds(12);

    /// <summary>
    /// How long a tracker stays in the memory of the process before the document server is asked about it again.
    /// The copy the readers fall back on lives twice as long.
    /// </summary>
    internal TimeSpan CacheTimeout { get; init; } = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan _checkRightTimeout = TimeSpan.FromMinutes(1);
    private readonly Guid _instanceId = Guid.NewGuid();

    public async Task<bool> ProlongEditingAsync<T>(T fileId, Guid tabId, Guid userId, Tenant tenant, string baseUri, string docKey, bool editingAlone = false, string token = null, string fillingSessionId = null)
    {
        var checkRight = true;
        var tracker = await GetTrackerAsync(fileId);
        if (tracker != null && await IsEditingAsync(fileId))
        {
            if (tracker.EditingBy.TryGetValue(tabId, out var trackInfo))
            {
                trackInfo.TrackTime = DateTime.UtcNow;
                checkRight = DateTime.UtcNow - trackInfo.CheckRightTime > _checkRightTimeout;
            }
            else
            {
                tracker.EditingBy.TryAdd(tabId,
                    new TrackInfo
                    {
                        UserId = userId,
                        NewScheme = tabId == userId,
                        EditingAlone = editingAlone,
                        Token = token
                    });
            }
        }
        else
        {
            tracker = new FileTracker(tabId, userId, tabId == userId, editingAlone, tenant, baseUri, docKey, token, fillingSessionId);
        }

        await SetTrackerAsync(fileId, tracker);

        return checkRight;
    }

    public void Subscribe()
    {
        cache.Events.Memory.Eviction += MemoryOnEviction;
    }

    public async Task RemoveAsync<T>(T fileId, Guid? tabId = null, Guid? userId = null)
    {
        var tracker = await GetTrackerAsync(fileId);
        if (tracker != null)
        {
            if (tabId.HasValue)
            {
                tracker.EditingBy.TryRemove(tabId.Value, out _);
                await SetTrackerAsync(fileId, tracker);

                return;
            }

            if (userId.HasValue)
            {
                var listForRemove = tracker.EditingBy.Where(b => tracker.EditingBy[b.Key].UserId == userId.Value);

                foreach (var editTab in listForRemove)
                {
                    tracker.EditingBy.TryRemove(editTab.Key, out _);
                }

                await SetTrackerAsync(fileId, tracker);

                return;
            }
        }

        await RemoveTrackerAsync(fileId);
    }

    public async Task SetAnonymousSessionsAsync<T>(T fileId, List<string> anonymousSessions)
    {
        var tracker = await GetTrackerAsync(fileId);

        if (tracker == null)
        {
            return;
        }

        tracker.AnonymousSessions.Clear();

        if (anonymousSessions != null)
        {
            foreach (var session in anonymousSessions)
            {
                tracker.AnonymousSessions.TryAdd(session, 0);
            }
        }

        await SetTrackerAsync(fileId, tracker);
    }

    public record EditingStatus(bool IsEditing, bool IsEditingAlone);

    public async Task<EditingStatus> GetEditingStatusAsync<T>(T fileId, bool setTracker = true)
    {
        var tracker = await GetTrackerAsync(fileId);
        if (tracker == null)
        {
            return new(false, false);
        }

        var now = DateTime.UtcNow;

        var listForRemove = tracker.EditingBy.Where(e => !e.Value.NewScheme && (now - e.Value.TrackTime).Duration() > _trackTimeout)
                      .ToList();

        foreach (var editTab in listForRemove)
        {
            tracker.EditingBy.TryRemove(editTab.Key, out _);
        }

        if (tracker.EditingBy.IsEmpty)
        {
            await RemoveTrackerAsync(fileId);
            return new(false, false);
        }

        if (setTracker)
        {
            await SetTrackerAsync(fileId, tracker);
        }

        var alone = tracker.EditingBy.Count == 1 && tracker.EditingBy.FirstOrDefault().Value.EditingAlone;
        return new(true, alone);
    }

    public async Task<bool> IsEditingAsync<T>(T fileId, bool setTracker = true)
    {
        var tracker = await GetTrackerAsync(fileId);
        if (tracker != null)
        {
            var now = DateTime.UtcNow;

            if (tracker.EditingBy != null)
            {
                var listForRemove = tracker.EditingBy.Where(e => !e.Value.NewScheme && (now - e.Value.TrackTime).Duration() > _trackTimeout)
                    .ToList();

                foreach (var editTab in listForRemove)
                {
                    tracker.EditingBy.TryRemove(editTab.Key, out _);
                }

                if (tracker.EditingBy.IsEmpty)
                {
                    await RemoveTrackerAsync(fileId);

                    return false;
                }
            }

            if (setTracker)
            {
                await SetTrackerAsync(fileId, tracker);
            }

            return true;
        }

        return false;
    }

    public async Task<bool> IsEditingAloneAsync<T>(T fileId)
    {
        var tracker = await GetTrackerAsync(fileId);

        return tracker != null && tracker.EditingBy.Count == 1 && tracker.EditingBy.FirstOrDefault().Value.EditingAlone;
    }

    public async Task ChangeRight<T>(T fileId, Guid userId, bool check)
    {
        var tracker = await GetTrackerAsync(fileId);

        if (tracker != null)
        {
            foreach (var value in tracker.EditingBy.Values.Where(value => value.UserId == userId || userId == Guid.Empty))
            {
                value.CheckRightTime = check ? DateTime.MinValue : DateTime.UtcNow;
            }

            await SetTrackerAsync(fileId, tracker);
        }
    }

    public async Task<List<Guid>> GetEditingByAsync<T>(T fileId)
    {
        var tracker = await GetTrackerAsync(fileId);

        return tracker != null && await IsEditingAsync(fileId)
            ? tracker.EditingBy.Values.Select(i => i.UserId).Distinct().ToList()
            : [];
    }

    public async Task<List<string>> GetAnonymousEditingSessionsAsync<T>(T fileId)
    {
        var tracker = await GetTrackerAsync(fileId);

        return tracker != null && await IsEditingAsync(fileId)
            ? tracker.AnonymousSessions.Keys.ToList()
            : [];
    }

    public async Task<Dictionary<Guid, string>> GetEditingSessionsAsync<T>(T fileId, Global global)
    {
        var result = new Dictionary<Guid, string>();

        var tracker = await GetTrackerAsync(fileId);
        if (tracker == null || !await IsEditingAsync(fileId))
        {
            return result;
        }

        foreach (var trackInfo in tracker.EditingBy.Values)
        {
            if (result.ContainsKey(trackInfo.UserId))
            {
                continue;
            }

            var userName = await global.GetUserNameAsync(trackInfo.UserId, true);
            if (trackInfo.UserId == Guid.Empty)
            {
                var count = tracker.AnonymousSessions.Count;
                result.Add(trackInfo.UserId, count > 1 ? $"{userName} ({count})" : userName);
            }
            else
            {
                result.Add(trackInfo.UserId, userName);
            }
        }

        return result;
    }

    public async Task<string> GetTrackerDocKey<T>(T fileId)
    {
        var tracker = await GetTrackerAsync(fileId);

        return tracker?.DocKey;
    }

    private async Task<FileTracker> GetTrackerAsync<T>(T fileId)
    {
        if (EqualityComparer<T>.Default.Equals(fileId, default))
        {
            return null;
        }

        var notify = await cache.GetOrDefaultAsync<FileTrackerNotify>(GetCacheKey(fileId));
        if (notify == null && !cache.HasDistributedCache)
        {
            notify = await cache.GetOrDefaultAsync<FileTrackerNotify>(GetKeptCacheKey(fileId));
        }

        return notify?.FileTracker;
    }

    private async Task SetTrackerAsync<T>(T fileId, FileTracker tracker)
    {
        var notify = new FileTrackerNotify { FileId = fileId.ToString(), FileTracker = tracker, InstanceId = _instanceId };

        await cache.SetAsync(GetCacheKey(fileId), notify, options =>
        {
            options.Duration = CacheTimeout;
            options.DistributedCacheDuration = CacheTimeout * 2;
        });

        if (!cache.HasDistributedCache)
        {
            // The entry above leaves the memory after CacheTimeout, and MemoryOnEviction then asks the document server
            // and writes it again. Until that answer the distributed level, which keeps the entry twice as long, is
            // what a reader finds. A cache without that level (a host without Redis) has nothing there, and a reader
            // would take a file that is being edited for a free one: a second entry stands in for the level.
            await cache.SetAsync(GetKeptCacheKey(fileId), notify, options => options.Duration = CacheTimeout * 2);
        }
    }

    private async Task RemoveTrackerAsync<T>(T fileId)
    {
        if (!EqualityComparer<T>.Default.Equals(fileId, default))
        {
            await cache.RemoveAsync(GetCacheKey(fileId));

            if (!cache.HasDistributedCache)
            {
                await cache.RemoveAsync(GetKeptCacheKey(fileId));
            }
        }
    }

    private void MemoryOnEviction(object sender, FusionCacheEntryEvictionEventArgs e)
    {
        if (e.Reason != EvictionReason.Expired || e.Value == null)
        {
            return;
        }

        if (e.Value is not FileTrackerNotify trackerNotify || trackerNotify.InstanceId != _instanceId)
        {
            return;
        }

        if (!e.Key.StartsWith(Tracker, StringComparison.Ordinal))
        {
            // the copy of SetTrackerAsync: it only ends, the entry under Tracker is the one that asks
            return;
        }

        var fId = e.Key[Tracker.Length..];

        _ = int.TryParse(fId, out var internalFileId) ?
            Callback(internalFileId, trackerNotify.FileTracker).ConfigureAwait(false) :
            Callback(fId, trackerNotify.FileTracker).ConfigureAwait(false);

        return;

        async Task Callback<T>(T fileId, FileTracker fileTracker)
        {
            try
            {
                if (fileTracker.EditingBy == null || fileTracker.EditingBy.IsEmpty)
                {
                    return;
                }

                var token = fileTracker.EditingBy
                    .OrderByDescending(x => x.Value.TrackTime)
                    .Where(x => !string.IsNullOrEmpty(x.Value.Token))
                    .Select(x => x.Value.Token)
                    .FirstOrDefault();

                await using var scope = serviceProvider.CreateAsyncScope();
                var tenantManager = scope.ServiceProvider.GetRequiredService<TenantManager>();
                tenantManager.SetCurrentTenant(fileTracker.Tenant);

                var commonLinkUtility = scope.ServiceProvider.GetRequiredService<BaseCommonLinkUtility>();
                commonLinkUtility.ServerUri = fileTracker.BaseUri;

                var tracker = scope.ServiceProvider.GetRequiredService<DocumentServiceTrackerHelper>();
                var tenantId = fileTracker.Tenant.Id;

                using (logger.BeginScope(new[]
                       {
                           new KeyValuePair<string, object>("DocumentServiceConnector", $"{fileId}"),
                           new KeyValuePair<string, object>("TenantId", $"{tenantId}")
                       }))
                {
                    if (await tracker.StartTrackAsync(fileId.ToString(), fileTracker.DocKey, token, tenantId, fileTracker.FillingSessionId))
                    {
                        await SetTrackerAsync(fileId, fileTracker);
                    }
                    else
                    {
                        await RemoveTrackerAsync(fileId);
                    }
                }
            }
            catch (Exception exception)
            {
                logger.ErrorWithException(exception);
            }
        }
    }

    private static string GetCacheKey<T>(T fileId)
    {
        return Tracker + fileId;
    }

    // No tenant in the key, as in the key above it: the tracker is addressed by the file id alone, and a file id is
    // one of the installation, not of a portal.
    private static string GetKeptCacheKey<T>(T fileId)
    {
        return KeptTracker + fileId;
    }
}

[ProtoContract]
public record FileTrackerNotify
{
    [ProtoMember(1)]
    public string FileId { get; set; }

    [ProtoMember(2)]
    public FileTracker FileTracker { get; set; }

    [ProtoMember(3)]
    public Guid InstanceId { get; set; }
}

[ProtoContract]
public record FileTracker
{
    [ProtoMember(1)]
    public ConcurrentDictionary<Guid, TrackInfo> EditingBy { get; set; }

    [ProtoMember(2)]
    public Tenant Tenant { get; set; }

    [ProtoMember(3)]
    public string BaseUri { get; set; }

    [ProtoMember(4)]
    public string DocKey { get; set; }

    [ProtoMember(5)]
    public string FillingSessionId { get; set; }

    [ProtoMember(6)]
    public ConcurrentDictionary<string, byte> AnonymousSessions { get; set; }

    public FileTracker() { }

    internal FileTracker(Guid tabId, Guid userId, bool newScheme, bool editingAlone, Tenant tenant, string baseUri, string docKey, string token = null, string fillingSessionId = null, string anonymousSessionId = null)
    {
        DocKey = docKey;
        Tenant = tenant;
        BaseUri = baseUri;
        FillingSessionId = fillingSessionId;
        EditingBy = new ConcurrentDictionary<Guid, TrackInfo>();
        EditingBy.TryAdd(tabId, new TrackInfo
        {
            UserId = userId,
            NewScheme = newScheme,
            EditingAlone = editingAlone,
            Token = token
        });
        AnonymousSessions = new ConcurrentDictionary<string, byte>();
    }

    [ProtoContract]
    public class TrackInfo
    {
        [ProtoMember(1, IsRequired = true)]
        public DateTime CheckRightTime { get; set; } = DateTime.UtcNow;

        [ProtoMember(2, IsRequired = true)]
        public DateTime TrackTime { get; set; } = DateTime.UtcNow;

        [ProtoMember(3)]
        public required Guid UserId { get; init; }

        [ProtoMember(4)]
        public required bool NewScheme { get; init; }

        [ProtoMember(5)]
        public required bool EditingAlone { get; init; }

        [ProtoMember(6)]
        public string Token { get; init; }
    }
}
