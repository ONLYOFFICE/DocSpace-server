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

namespace ASC.Files.Core.Data;

[Scope(typeof(IDaoFactory))]
public class DaoFactory(IServiceProvider serviceProvider, IProviderDao providerDao) : IDaoFactory
{
    private static readonly object _notRegistered = new();

    // The DAOs are scoped, so the container answers every call of one scope with the same instance. The first answer
    // per DAO type is kept here: a listing asks for a DAO per entry and per step, and each of those was a resolution.
    private readonly ConcurrentDictionary<Type, object> _resolved = new();

    public IProviderDao ProviderDao { get; } = providerDao;

    public IFileDao<T> GetFileDao<T>()
    {
        return Get<IFileDao<T>>();
    }

    public IFileDao<T> GetCacheFileDao<T>()
    {
        return Get<ICacheFileDao<T>>() ??
               Get<IFileDao<T>>();
    }

    public IFolderDao<T> GetFolderDao<T>()
    {
        return Get<IFolderDao<T>>();
    }

    public IFolderDao<T> GetCacheFolderDao<T>()
    {
        return Get<ICacheFolderDao<T>>() ??
               Get<IFolderDao<T>>();
    }

    public ITagDao<T> GetTagDao<T>()
    {
        return Get<ITagDao<T>>();
    }

    public IMetadataDao<T> GetMetadataDao<T>()
    {
        return Get<IMetadataDao<T>>();
    }

    public IRoomGroupDao<T> GetRoomGroupDao<T>()
    {
        return Get<IRoomGroupDao<T>>();
    }

    public ISecurityDao<T> GetSecurityDao<T>()
    {
        return Get<ISecurityDao<T>>();
    }

    public ILinkDao<T> GetLinkDao<T>()
    {
        return Get<ILinkDao<T>>();
    }

    public IMappingId<T> GetMapping<T>()
    {
        return Get<IMappingId<T>>();
    }

    private TDao Get<TDao>() where TDao : class
    {
        var resolved = _resolved.GetOrAdd(typeof(TDao), static (_, provider) => provider.GetService<TDao>() ?? _notRegistered, serviceProvider);

        return resolved as TDao;
    }
}
