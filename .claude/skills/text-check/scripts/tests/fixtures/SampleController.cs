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

namespace ASC.Sample;

/// <summary>
/// The sample controller.
/// </summary>
[ApiController]
public class SampleController : ControllerBase
{
    /// <summary>
    /// Get the room quota
    /// </summary>
    /// <remarks>
    /// Returns the storage quota of the room with the given <paramref name="roomId"/>, in bytes.
    /// The value comes from <see cref="T:ASC.Files.Core.RoomQuotaSettings"/>; see
    /// <see href="https://example.com/quotas">the quota guide</see> for the rules.
    /// <para>A caller without access to the room gets 403, and an unknown room returns 404.</para>
    /// <list type="bullet">
    /// <item><term>Owner</term><description>sees the quota and the usage.</description></item>
    /// <item>A guest sees nothing.</item>
    /// </list>
    /// The call is <c>GET api/2.0/files/rooms/{roomId}/quota</c>.
    /// </remarks>
    /// <param name="roomId">The room ID.</param>
    /// <returns>The quota, or <see langword="null"/> when none is set.</returns>
    /// <example>var q = await GetQuotaAsync(5);</example>
    [HttpGet("rooms/{roomId}/quota")]
    [SwaggerResponse(200, "The quota of the room", typeof(long))]
    [SwaggerResponse(403, "You don't have enough permission to view the quota")]
    [SwaggerResponse(404, @"The room ""was not"" found")]
    public async Task<long?> GetQuotaAsync(int roomId)
    {
        return await Task.FromResult<long?>(null);
    }

    // an ordinary comment the judge must never see
    public int Hidden { get; set; }

    /// <summary>The quota in bytes; 0 means no limit.</summary>
    public long Quota { get; set; }
}

/// <summary>The state of a quota.</summary>
public enum QuotaState
{
    /// <summary>The quota is not reached.</summary>
    Ok = 0,

    /// <summary>The quota is exceeded.</summary>
    Exceeded = 1,
}
