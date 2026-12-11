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

namespace ASC.Web.Files.Services.WCFService;

/// <summary>
/// The collection of the user access rights.
/// </summary>
public class AceCollection<T>
{
    /// <summary>
    /// The collection of shared files.
    /// </summary>
    public IEnumerable<T> Files { get; init; }

    /// <summary>
    /// The collection of shared folders.
    /// </summary>
    public IEnumerable<T> Folders { get; init; }

    /// <summary>
    /// The collection of access rights.
    /// </summary>
    public List<AceWrapper> Aces { get; init; }

    /// <summary>
    /// A message to send when notifying about the shared file.
    /// </summary>
    public string Message { get; init; }
}

/// <summary>
/// The parameters of the access rights.
/// </summary>
public class AceWrapper
{
    /// <summary>
    /// The user ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// The user email.
    /// </summary>
    public string Email { get; init; }

    /// <summary>
    /// The subject type.
    /// </summary>
    public SubjectType SubjectType { get; set; }

    /// <summary>
    /// The parameters of the file shared link.
    /// </summary>
    public FileShareOptions FileShareOptions { get; init; }

    /// <summary>
    /// The key material sent with an external link of an item in a private room; null for every other ace, and never
    /// filled when shares are read.
    /// </summary>
    [JsonIgnore]
    public LinkKeyMaterial KeyMaterial { get; init; }

    /// <summary>
    /// For a link of an item in a private room read by one who manages its links: the wrap of the link's secret made for
    /// that reader, or null when there is none.
    /// </summary>
    [JsonIgnore]
    public LinkSecretWrap OwnLinkSecretWrap { get; set; }

    /// <summary>For a link of an item in a private room: the public key of its key material, or null when it has none.</summary>
    [JsonIgnore]
    public string LinkPublicKey { get; set; }

    /// <summary>
    /// For a link of an item in a private room: the room owner and room managers the link's secret is not wrapped for.
    /// Null on every other link.
    /// </summary>
    [JsonIgnore]
    public List<Guid> ManagersWithoutLinkSecretWrap { get; set; }

    /// <summary>
    /// Specifies whether a user with the access rights to a file can edit it or not.
    /// </summary>
    public bool CanEditAccess { get; set; }

    /// <summary>
    /// Determines whether internal access can be edited.
    /// </summary>
    public bool CanEditInternal { get; set; }

    /// <summary>
    /// Indicates whether the expiration date of access permissions can be edited.
    /// </summary>
    public bool CanEditExpirationDate { get; set; }

    /// <summary>
    /// Indicates whether the access rights can be revoked.
    /// </summary>
    public bool CanRevoke { get; set; }

    /// <summary>
    /// Determines whether the user has permission to modify the deny download setting for the file share.
    /// </summary>
    public bool CanEditDenyDownload { get; set; } = true;

    /// <summary>
    /// The subject name.
    /// </summary>
    [JsonPropertyName("title")]
    public string SubjectName { get; set; }

    /// <summary>
    /// The external or invitation link.
    /// </summary>
    public string Link { get; set; }

    /// <summary>
    /// Specifies whether the subject type is a group or not.
    /// </summary>
    [JsonPropertyName("is_group")]
    public bool SubjectGroup { get; set; }

    /// <summary>
    /// Specifies whether the access rights subject is the owner or not.
    /// </summary>
    public bool Owner { get; set; }

    /// <summary>
    /// The access rights type.
    /// </summary>
    [JsonPropertyName("ace_status")]
    public FileShare Access { get; set; }

    /// <summary>
    /// Specifies if the access rights are locked or not.
    /// </summary>
    [JsonPropertyName("locked")]
    public bool LockedRights { get; set; }

    /// <summary>
    /// Specifies if the access rights can be removed or not.
    /// </summary>
    [JsonPropertyName("disable_remove")]
    public bool DisableRemove { get; set; }

    /// <summary>
    /// The request token of the access rights.
    /// </summary>
    public string RequestToken { get; set; }

    /// <summary>
    /// Specifies whether the subject type is a link or not.
    /// </summary>
    [JsonIgnore]
    public bool IsLink => SubjectType is SubjectType.InvitationLink or SubjectType.ExternalLink or SubjectType.PrimaryExternalLink || !string.IsNullOrEmpty(Link);
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.None, PropertyNameMappingStrategy = PropertyNameMappingStrategy.CaseInsensitive)]
public static partial class RoomInvitationMapper
{
    public static partial AceWrapper Map(this RoomInvitation source);
    public static partial List<AceWrapper> Map(this List<RoomInvitation> source);

}
