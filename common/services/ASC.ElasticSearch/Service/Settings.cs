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

namespace ASC.ElasticSearch.Service;

[Singleton]
public class Settings
{
    public string Host { get; set; }
    public int? Port { get; set; }
    public string Scheme { get; set; }

    public int? Period
    {
        get => field ?? 1;
        set;
    }

    /// <summary>
    /// The default of <see cref="MaxContentLength"/>, in bytes. It was chosen while a list of files went out as portions of
    /// whole contents: its half, the bulk portion, held the base64 content of the largest file indexed by content
    /// (<see cref="DefaultMaxFileSize"/>, 13.3 MB as base64) with room for the JSON around it, and stayed within the 5-15 MiB
    /// bulk size OpenSearch recommends to start from. Measured then (2026-12-21): a reindex of 802 files (210 MB as base64)
    /// raised the working set of the indexing process by 260-355 MB with 100 MB, the earlier default, and by 125-185 MB
    /// with 30 MB, in the same 12.5-13.9 s; OpenSearch reserved 15 MB per request instead of 50 MB.
    /// </summary>
    public const long DefaultMaxContentLength = 30 * 1024 * 1024L;

    /// <summary>
    /// The default of <see cref="MaxFileSize"/>, in bytes: the content of a larger file is not indexed, only its metadata.
    /// </summary>
    public const long DefaultMaxFileSize = 10 * 1024 * 1024L;

    /// <summary>
    /// The size limit of a request to OpenSearch the indexer goes by, in bytes (elastic:MaxContentLength). BaseIndexer fills
    /// a bulk request with the content its documents carry (Document.Data) up to half of it, so with the JSON around the
    /// content the request stays under OpenSearch's http.max_content_length (100 MB by default); a document at least as long
    /// as the half goes alone. A file does not carry its content that way: a list sends each document whose content can be
    /// opened as a stream alone, by blocks (BaseIndexer.IndexWithContentAsync), and the portions of the file indexer hold
    /// files without a content.
    /// </summary>
    public long? MaxContentLength
    {
        get => field ?? DefaultMaxContentLength;
        set;
    }

    public long? MaxFileSize
    {
        get => field ?? DefaultMaxFileSize;
        set;
    }

    public int? Threads
    {
        get => field ?? 1;
        set;
    }

    public bool? HttpCompression
    {
        get => field ?? true;
        set;
    }

    public Authentication Authentication { get; set; }

    /// <summary>
    /// Whether an OpenSearch connection is configured: <see cref="Scheme"/>, <see cref="Host"/> and <see cref="Port"/> are set.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrEmpty(Scheme) && !string.IsNullOrEmpty(Host) && Port.HasValue;

    public ApiKey ApiKey { get; set; }

    public Settings(ConfigurationExtension configuration)
    {
        configuration.GetSetting("elastic", this);
    }
}

public class Authentication
{
    public string Username { get; set; }
    public string Password { get; set; }
}

public class ApiKey
{
    public string Id { get; set; }
    public string Value { get; set; }
}