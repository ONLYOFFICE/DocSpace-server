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

namespace ASC.Common.Threading;

/// <summary>
/// </summary>
[JsonPolymorphic(UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FallBackToNearestAncestor)]
[JsonDerivedType(typeof(DistributedTaskProgress))]
public class DistributedTask
{
    [JsonInclude]
    protected string _exeption = string.Empty;

    private long _takenAt;

    private readonly Lock _refreshLock = new();
    private Task _refreshing = Task.CompletedTask;

    [JsonIgnore]
    public Func<DistributedTask, Task> Publication { get; set; }

    /// <summary>Set by the queue when the task is enqueued: its token is the one the job runs with.</summary>
    internal CancellationTokenSource Cancellation { get; private set; }

    /// <summary>Instance ID</summary>
    /// <type>System.Int32, System</type>
    public int InstanceId { get; set; }

    /// <summary>ID</summary>
    /// <type>System.String, System</type>
    public string Id { get; set; } = Guid.NewGuid().ToString();

    /// <summary>
    /// Tells the runs of tasks that share an id apart, so that a cancel meant for one does not end the next: an opaque
    /// value, new each time the task is enqueued. Null for a task that was published without being enqueued and in a
    /// record written by a version without this property.
    /// </summary>
    /// <type>System.String, System</type>
    [JsonInclude]
    public string Generation { get; internal set; }

    /// <summary>Status</summary>
    /// <type>ASC.Common.Threading.DistributedTaskStatus, ASC.Common</type>
    public DistributedTaskStatus Status { get; set; }

    /// <summary>Last modified date</summary>
    /// <type>System.DateTime, System</type>
    public DateTime LastModifiedOn { get; set; }

    /// <summary>Exception</summary>
    /// <type>System.Object, System</type>
    [JsonIgnore]
    public Exception Exception
    {
        get => new(_exeption);
        set => _exeption = value?.Message ?? "";
    }

    protected CancellationToken CancellationToken { get; set; }

    /// <summary>
    /// Whether the queue keeps a record of the task and lists its id. The list and its lock are one for all portals and
    /// processes, so a type whose tasks nobody lists, reads or cancels answers false: such a task only goes to the
    /// channel of this process, and <see cref="PublishChanges"/> is not to be called for it.
    /// </summary>
    protected internal virtual bool KeepsRecord => true;

    /// <summary>Makes the task ready to be taken, by a thread of the queue or by a cancel.</summary>
    internal void StartWaiting()
    {
        // not disposed: a cancel may still hold it after the task has ended
        Cancellation = new CancellationTokenSource();
        Volatile.Write(ref _takenAt, 0);
    }

    /// <summary>Whether the caller is the one to end the task: true for one caller per enqueue.</summary>
    internal bool TryTake()
    {
        return Interlocked.CompareExchange(ref _takenAt, Stopwatch.GetTimestamp(), 0) == 0;
    }

    /// <summary>
    /// Whether the task was taken at least this long ago, by the clock of this process and not by its record; false for
    /// a task that still waits.
    /// </summary>
    internal bool IsTakenFor(TimeSpan duration)
    {
        var takenAt = Volatile.Read(ref _takenAt);

        return takenAt != 0 && Stopwatch.GetElapsedTime(takenAt) >= duration;
    }

    /// <summary>Publishes the task while it waits, to keep its record from expiring; does nothing once it is taken.</summary>
    internal Task Refresh()
    {
        lock (_refreshLock)
        {
            return Volatile.Read(ref _takenAt) != 0 ? Task.CompletedTask : _refreshing = PublishChanges();
        }
    }

    /// <summary>
    /// Waits for a refresh in progress, whatever its outcome. Called by the one that has taken the task: no refresh starts
    /// after the take, so none is written over what the task publishes from then on.
    /// </summary>
    internal async Task WaitForRefresh()
    {
        Task refreshing;

        lock (_refreshLock)
        {
            refreshing = _refreshing;
        }

        await refreshing.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    public virtual async Task RunJob(CancellationToken cancellationToken)
    {
        Status = DistributedTaskStatus.Running;
        CancellationToken = cancellationToken;

        await DoJob();
    }

    protected virtual Task DoJob() { return Task.CompletedTask; }

    public async Task PublishChanges()
    {
        if (Publication == null)
        {
            throw new InvalidOperationException("Publication not found.");
        }

        await Publication(this);
    }

    public override int GetHashCode()
    {
        return Id.GetHashCode();
    }
}