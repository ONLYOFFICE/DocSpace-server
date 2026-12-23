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

using static ASC.Files.Core.Security.FileSecurity;

namespace ASC.Files.Core;

/// <summary>
/// The file entry parameters.
/// </summary>
public abstract class FileEntry : ICloneable
{
    [JsonIgnore]
    public IServiceProvider ServiceProvider { get; set; }

    protected FileEntry() { }

    protected FileEntry(IServiceProvider serviceProvider)
    {
        ServiceProvider = serviceProvider;
    }

    /// <summary>
    /// The file entry title.
    /// </summary>
    public virtual string Title { get; set; }

    /// <summary>
    /// The ID of the user who created the file entry.
    /// </summary>
    public Guid CreateBy { get; set; }

    /// <summary>
    /// Identifies the user who has shared the file entry.
    /// </summary>
    public Guid? SharedBy { get; set; }

    /// <summary>
    /// The name of the user who created the file entry.
    /// </summary>
    [JsonIgnore]
    public string CreateByString
    {
        get => !CreateBy.Equals(Guid.Empty) ? ServiceProvider.GetService<Global>().GetUserNameAsync(CreateBy).Result : field;
        set;
    }

    /// <summary>
    /// The ID of the user who modified the file entry.
    /// </summary>
    public Guid ModifiedBy { get; set; }

    /// <summary>
    /// The name of the user who modified the file entry.
    /// </summary>
    [JsonIgnore]
    public string ModifiedByString
    {
        get => !ModifiedBy.Equals(Guid.Empty) ? ServiceProvider.GetService<Global>().GetUserNameAsync(ModifiedBy).Result : field;
        set;
    }

    /// <summary>
    /// The time when the file entry was created on.
    /// </summary>
    [JsonIgnore]
    public string CreateOnString => CreateOn.Equals(default) ? null : CreateOn.ConvertNumerals("g");

    /// <summary>
    /// The time when the file entry was modified on.
    /// </summary>
    [JsonIgnore]
    public string ModifiedOnString => ModifiedOn.Equals(default) ? null : ModifiedOn.ConvertNumerals("g");

    /// <summary>
    /// The error message of the file entry.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// The access rights of the file entry.
    /// </summary>
    public FileShare Access { get; set; }

    /// <summary>
    /// Specifies if the file entry shared via link or not.
    /// </summary>
    public bool Shared { get; set; }

    /// <summary>
    /// Specifies if the file entry shared for user or not.
    /// </summary>
    public bool SharedForUser { get; set; }

    /// <summary>
    /// Specifies if the file entry is shared via a public (non-internal) external link.
    /// </summary>
    public bool SharedExternal { get; set; }

    /// <summary>
    /// Indicates whether the parent entity is shared.
    /// </summary>
    public bool ParentShared { get; set; }

    [JsonIgnore]
    public bool FullShared => Shared || ParentShared;

    /// <summary>
    /// Sets <see cref="Shared"/>, <see cref="SharedForUser"/> and <see cref="SharedExternal"/> from the share records of the entry.
    /// </summary>
    internal void SetShareFlags(IReadOnlyCollection<UserShareInfo> shares)
    {
        Shared = shares.Any(r => r.SubjectType is SubjectType.ExternalLink or SubjectType.PrimaryExternalLink);
        SharedForUser = shares.Any(r => r.SubjectType is SubjectType.Group or SubjectType.User);
        SharedExternal = shares.Any(r => (r.SubjectType is SubjectType.ExternalLink or SubjectType.PrimaryExternalLink) && r.Internal is false);
    }

    /// <summary>
    /// The provider ID.
    /// </summary>
    public int ProviderId { get; set; }

    /// <summary>
    /// The provider key.
    /// </summary>
    public string ProviderKey { get; set; }

    /// <summary>
    /// Specifies if the file is the provider entry or not.
    /// </summary>
    [JsonIgnore]
    public bool ProviderEntry => !string.IsNullOrEmpty(ProviderKey);

    /// <summary>
    /// The date and time when the file entry was created.
    /// </summary>
    public DateTime CreateOn { get; set; }

    /// <summary>
    /// The date and time when the file entry was modified.
    /// </summary>
    public DateTime ModifiedOn { get; set; }

    /// <summary>
    /// The root folder type of the file entry.
    /// </summary>
    public FolderType RootFolderType { get; set; }

    /// <summary>
    /// The parent room type of the file entry.
    /// </summary>
    public FolderType? ParentRoomType { get; set; }

    /// <summary>
    /// Indicates the unique identifier of the user who created the parent room, if applicable.
    /// </summary>
    public Guid? ParentRoomCreatedBy { get; set; }

    /// <summary>
    /// The ID of the user who created the root folder of the file entry.
    /// </summary>
    public Guid RootCreateBy { get; set; }

    /// <summary>
    /// Specifies whether the file entry is new or not.
    /// </summary>
    public abstract bool IsNew { get; set; }

    /// <summary>
    /// The file entry type.
    /// </summary>
    public FileEntryType FileEntryType { get; set; }

    /// <summary>
    /// The list of the file entry tags.
    /// </summary>
    public IEnumerable<Tag> Tags { get; set; }

    /// <summary>
    /// The origin title of the file entry.
    /// </summary>
    public string OriginTitle { get; set; }

    /// <summary>
    /// The origin room title of the file entry.
    /// </summary>
    public string OriginRoomTitle { get; set; }

    /// <summary>
    /// The order of the file entry.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Converts the file entry object to the string.
    /// </summary>
    public override string ToString()
    {
        return Title;
    }

    /// <summary>
    /// Clones the file entry object.
    /// </summary>
    public object Clone()
    {
        PrepareClone();

        return MemberwiseClone();
    }

    /// <summary>
    /// Runs before the entry is copied field by field: creates what the copy shares with the entry.
    /// </summary>
    protected virtual void PrepareClone()
    {
    }
}

/// <summary>
/// The file entry parameters.
/// </summary>
public abstract class FileEntry<T> : FileEntry, IEquatable<FileEntry<T>>
{
    /// <summary>
    /// The file entry ID.
    /// </summary>
    public T Id { get; set; }

    /// <summary>
    /// The file entry parent ID.
    /// </summary>
    public T ParentId { get; set; }

    /// <summary>
    /// The file entry origin ID.
    /// </summary>
    public T OriginId { get; set; }

    /// <summary>
    /// The file entry origin room ID.
    /// </summary>
    public T OriginRoomId { get; set; }

    /// <summary>
    /// Specifies if the file entry ID is mutable or not.
    /// </summary>
    public bool MutableId { get; set; }

    /// <summary>
    /// The record of the file entry sharing settings.
    /// </summary>
    public FileShareRecord<T> ShareRecord { get; set; }

    /// <summary>
    /// The actions that can be performed with the file entry.
    /// </summary>
    public IDictionary<FilesSecurityActions, bool> Security { get; set; }

    private ConcurrentDictionary<Guid, IDictionary<FilesSecurityActions, bool>> _securityByUsers;

    /// <summary>
    /// The actions computed for the entry, by user. The table is created at the first read, so an entry nobody
    /// computes actions for carries none; after null is assigned, the next read creates an empty one.
    /// </summary>
    public ConcurrentDictionary<Guid, IDictionary<FilesSecurityActions, bool>> SecurityByUsers
    {
        get => _securityByUsers
               ?? Interlocked.CompareExchange(ref _securityByUsers, new ConcurrentDictionary<Guid, IDictionary<FilesSecurityActions, bool>>(1, 1), null)
               ?? _securityByUsers;
        set => _securityByUsers = value;
    }

    /// <summary>
    /// Gives the actions computed for the user. Unlike a read of <see cref="SecurityByUsers"/>, it creates no table
    /// for an entry that has none.
    /// </summary>
    public bool TryGetSecurity(Guid userId, out IDictionary<FilesSecurityActions, bool> security)
    {
        var byUsers = _securityByUsers;

        if (byUsers == null)
        {
            security = null;
            return false;
        }

        return byUsers.TryGetValue(userId, out security);
    }

    // A copy shares the table with the entry it was made from, as it did while the table was created with the entry.
    protected override void PrepareClone()
    {
        _ = SecurityByUsers;
    }


    protected FileEntry() { }

    protected FileEntry(IServiceProvider serviceProvider) : base(serviceProvider)
    {
    }

    /// <summary>
    /// The folder ID display.
    /// </summary>
    public T FolderIdDisplay
    {
        get => !EqualityComparer<T>.Default.Equals(field, default) ? field : ParentId;
        set;
    }

    /// <summary>
    /// The root ID.
    /// </summary>
    public T RootId { get; set; }

    [JsonIgnore]
    public virtual string UniqID => $"{GetType().Name.ToLower()}_{Id}";

    public override bool Equals(object obj)
    {
        return obj is FileEntry<T> f && f.FileEntryType == FileEntryType && Equals(f.Id, Id);
    }

    public bool Equals(FileEntry<T> obj)
    {
        return obj != null && Equals(obj.Id, Id);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Id, FileEntryType);
    }

    public override string ToString()
    {
        return Title;
    }

    public Guid GetFileQuotaOwner()
    {
        return
            RootFolderType == FolderType.VirtualRooms ?
                ASC.Core.Configuration.Constants.CoreSystem.ID :

                RootFolderType is FolderType.USER or FolderType.DEFAULT or FolderType.TRASH ?
                    RootCreateBy :

                    RootFolderType == FolderType.Privacy && CreateBy == ServiceProvider.GetService<SecurityContext>().CurrentAccount.ID ?
                        CreateBy :
                        ASC.Core.Configuration.Constants.CoreSystem.ID;

    }
}