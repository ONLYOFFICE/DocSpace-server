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

namespace ASC.Web.Core;

public class WebItemContext
{
    public SpaceUsageStatManager SpaceUsageStatManager { get; init; }

    /// <summary>
    /// The space usage manager of the product for the scope of <paramref name="serviceProvider"/>, null when the
    /// product has none. <see cref="WebItemManager"/> is a singleton and loads the products once, from the root
    /// container, so <see cref="SpaceUsageStatManager"/> itself was built outside any request and does not know the
    /// caller's portal. A caller that works for a portal asks here with the provider of its request or of its job.
    /// </summary>
    public SpaceUsageStatManager GetSpaceUsageStatManager(IServiceProvider serviceProvider)
    {
        if (SpaceUsageStatManager == null)
        {
            return null;
        }

        return serviceProvider.GetService(SpaceUsageStatManager.GetType()) as SpaceUsageStatManager ?? SpaceUsageStatManager;
    }

    public Func<string> GetCreateContentPageAbsoluteUrl { get; set; } = () => string.Empty;

    public ISubscriptionManager SubscriptionManager { get; set; }

    public Func<List<string>> UserOpportunities { get; set; }

    public Func<List<string>> AdminOpportunities { get; set; }

    public string SmallIconFileName { get; set; }

    public string DisabledIconFileName { get; set; }

    public string IconFileName { get; init; }

    public string LargeIconFileName { get; init; }

    public int DefaultSortOrder { get; init; }

    public bool HasComplexHierarchyOfAccessRights { get; set; }

    public bool CanNotBeDisabled { get; set; }
}