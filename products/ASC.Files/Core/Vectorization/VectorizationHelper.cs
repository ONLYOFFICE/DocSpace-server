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

namespace ASC.Files.Core.Vectorization;

[Singleton]
public class VectorizationHelper(IHeartBeatMonitor heartBeatMonitor)
{
    public async Task<bool> InProcessAsync<T>(T fileId)
    {
        return await heartBeatMonitor.IsAliveAsync(GetVectorizationKey(fileId));
    }
    
    /// <summary>
    /// Whether a website of a Knowledge room may be indexed again: when its indexing failed, or when it is in progress
    /// while no task holds it (<paramref name="taskAlive"/>), because the task stopped with its process or has not
    /// started yet.
    /// </summary>
    public static bool CanIndexKnowledgeWebsiteAgain(VectorizationStatus status, bool taskAlive)
    {
        return status switch
        {
            VectorizationStatus.Failed => true,
            VectorizationStatus.InProgress => !taskAlive,
            _ => false
        };
    }

    /// <summary>
    /// The ids of the websites that <see cref="CanIndexKnowledgeWebsiteAgain"/> allows, with one read of the
    /// heartbeats of those in progress.
    /// </summary>
    public async Task<IReadOnlySet<int>> GetKnowledgeWebsitesToIndexAgainAsync(IReadOnlyCollection<KnowledgeWebsite> websites)
    {
        var inProgress = websites
            .Where(w => w.VectorizationStatus == VectorizationStatus.InProgress)
            .Select(w => KnowledgeWebsiteVectors.GetHeartBeatKey(w.Id))
            .ToList();

        var alive = inProgress.Count == 0 ? new HashSet<string>() : await heartBeatMonitor.GetAliveAsync(inProgress);

        return websites
            .Where(w => CanIndexKnowledgeWebsiteAgain(w.VectorizationStatus, alive.Contains(KnowledgeWebsiteVectors.GetHeartBeatKey(w.Id))))
            .Select(w => w.Id)
            .ToHashSet();
    }

    public static string GetVectorizationKey<T>(T fileId)
    {
        return $"vectorization_{fileId}";
    }
}

public enum VectorizationAvailability
{
    Available,
    AccessDenied,
    AlreadyProcessed
}