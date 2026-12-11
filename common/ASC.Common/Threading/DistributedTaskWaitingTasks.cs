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
/// The tasks of one queue that wait in the channel of this process: from <see cref="DistributedTaskQueue{T}.EnqueueTask"/>
/// until a reader of the queue takes them. Such a task publishes nothing of its own while it waits, so the queue service
/// of the process refreshes their records (<see cref="DistributedTaskQueueService{T}"/>), and the cleaner of any process
/// does not take them for left behind. A task cancelled while it waits leaves the set, and the reader then runs it with
/// a cancelled token, as a task cancelled while it runs, so that it ends with its own final state.
/// </summary>
public sealed class DistributedTaskWaitingTasks<T> where T : DistributedTask
{
    // keyed by the instance: an id may be reused while an earlier task of that id still waits
    private readonly ConcurrentDictionary<T, byte> _tasks = new(ReferenceEqualityComparer.Instance);

    // how many tasks of each id wait: a cancel is sent for every removed record of every queue, and one of an id
    // nothing waits under does not look through the set
    private readonly ConcurrentDictionary<string, int> _waitingById = new();

    public void Add(T task)
    {
        if (_tasks.TryAdd(task, 0))
        {
            _waitingById.AddOrUpdate(task.Id, 1, (_, count) => count + 1);
        }
    }

    /// <summary>Takes the task out of the set and says whether it was still waiting, that is, not cancelled.</summary>
    public bool TryTake(T task)
    {
        if (!_tasks.TryRemove(task, out _))
        {
            return false;
        }

        Forget(task.Id);

        return true;
    }

    /// <summary>Takes every waiting task of this id out of the set, so that each runs cancelled.</summary>
    public void Cancel(string id)
    {
        if (!_waitingById.ContainsKey(id))
        {
            return;
        }

        foreach (var (task, _) in _tasks)
        {
            if (task.Id == id && _tasks.TryRemove(task, out _))
            {
                Forget(id);
            }
        }
    }

    public IReadOnlyCollection<T> Snapshot()
    {
        return _tasks.Keys.ToList();
    }

    /// <summary>The number of waiting tasks with this id.</summary>
    public int CountWaiting(string id)
    {
        return _waitingById.TryGetValue(id, out var count) ? count : 0;
    }

    /// <summary>
    /// Whether the record of a waiting task is due for a refresh: it was published half the time the queue keeps a
    /// record or longer ago. The cleaner looks every 10 seconds, so a record is refreshed by the first tick after it is
    /// that old; for a queue that keeps a record more than 20 seconds that tick comes before the record is too old,
    /// as long as a tick is not late.
    /// </summary>
    public static bool IsDue(DateTime lastModifiedOn, int timeUntilUnregisterInSeconds, DateTime utcNow)
    {
        return utcNow - lastModifiedOn >= TimeSpan.FromSeconds(timeUntilUnregisterInSeconds / 2.0);
    }

    private void Forget(string id)
    {
        _waitingById.AddOrUpdate(id, 0, (_, count) => count - 1);
        _waitingById.TryRemove(new KeyValuePair<string, int>(id, 0));
    }
}
