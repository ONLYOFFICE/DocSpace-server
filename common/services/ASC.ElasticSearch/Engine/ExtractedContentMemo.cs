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

namespace ASC.ElasticSearch;

/// <summary>
/// What the attachment pipeline extracted from a content, remembered by the hash of the content, so that OpenSearch
/// does not parse the same bytes again for another document: a document made from the "new document" template, a copy
/// of a file. An entry first names the document the content was parsed for and the write that stored it; the next
/// document with the same content takes the extraction from that document, if it has not been written since, and a
/// short extraction is then kept in the entry itself. A document is usually written again soon after it is indexed
/// (an update of its title or of its folders), so when a content repeats and its document can no longer give the
/// extraction, the document parsed in its place is asked for its own extraction at once, before its next write.
/// </summary>
/// <remarks>
/// The entries live in the memory cache of the process: each process learns them for itself, and losing one costs
/// one more parse. The key holds the tenant and the index, so a content is never taken from another portal.
/// </remarks>
[Singleton]
public class ExtractedContentMemo(IFusionCacheProvider cacheProvider)
{
    /// <summary>A longer content is sent to the pipeline each time: the content is read once more to hash it.</summary>
    internal const int MaxContentLength = 1024 * 1024;

    /// <summary>A longer extraction is not kept in memory: it is read from the document it was made for.</summary>
    internal const int MaxKeptExtraction = 2 * 1024;

    /// <summary>How long a content is remembered after it was last parsed or first taken from its document.</summary>
    internal static readonly TimeSpan Duration = TimeSpan.FromMinutes(5);

    // the fields AttachmentPipeline reads and writes
    private const string DocumentField = "document";
    private const string AttachmentField = "attachment";
    private const string ErrorField = "attachmentError";

    internal static readonly string[] ExtractionFields = [$"{DocumentField}.{AttachmentField}", $"{DocumentField}.{ErrorField}"];

    private static readonly JsonSerializerOptions _json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    internal static string GetExtractedContentCacheKey(int tenantId, string indexName, string hash)
    {
        return tenantId + "extractedcontent" + indexName + hash;
    }

    /// <summary>
    /// The hash of the content, or null for a content that is not remembered. The stream is left at its start.
    /// </summary>
    internal static async Task<string> HashAsync(Stream content)
    {
        if (content.Length > MaxContentLength)
        {
            return null;
        }

        content.Position = 0;
        var hash = await SHA256.HashDataAsync(content);
        content.Position = 0;

        return Convert.ToHexString(hash);
    }

    internal async Task<KnownContent> FindAsync(int tenantId, string indexName, string hash)
    {
        var known = await _cache.TryGetAsync<KnownContent>(GetExtractedContentCacheKey(tenantId, indexName, hash));

        return known.HasValue ? known.Value : null;
    }

    internal async Task RememberAsync(int tenantId, string indexName, string hash, KnownContent known)
    {
        await _cache.SetAsync(GetExtractedContentCacheKey(tenantId, indexName, hash), known, Duration);
    }

    /// <summary>
    /// The extraction of a document, as JSON, from the answer to a read of that document. Null when the answer is not
    /// about the write that stored the parsed content (the document is gone or was written since), when the document
    /// has no extraction, or when its content could not be parsed.
    /// </summary>
    internal static byte[] ReadExtraction(ReadOnlyMemory<byte> answer, long sequenceNumber, long primaryTerm)
    {
        using var json = JsonDocument.Parse(answer);
        var root = json.RootElement;

        if (!root.TryGetProperty("found", out var found) || found.ValueKind != JsonValueKind.True
            || !root.TryGetProperty("_seq_no", out var seqNo) || seqNo.GetInt64() != sequenceNumber
            || !root.TryGetProperty("_primary_term", out var term) || term.GetInt64() != primaryTerm
            || !root.TryGetProperty("_source", out var source)
            || !source.TryGetProperty(DocumentField, out var document) || document.ValueKind != JsonValueKind.Object
            || document.TryGetProperty(ErrorField, out _)
            || !document.TryGetProperty(AttachmentField, out var attachment) || attachment.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return Encoding.UTF8.GetBytes(attachment.GetRawText());
    }

    /// <summary>
    /// The JSON of an item with the extraction in place of its content: the item was serialized with
    /// <paramref name="mark"/> as the content of its document.
    /// </summary>
    internal static byte[] WithExtraction(byte[] itemJson, string mark, byte[] attachment)
    {
        var item = JsonNode.Parse(itemJson)!.AsObject();
        var document = item.FirstOrDefault(p => p.Value is JsonObject o && o.Any(v => v.Value is JsonValue value && value.TryGetValue<string>(out var text) && text == mark)).Key
            ?? throw new InvalidOperationException("The serialized item has no document data.");

        item[document] = new JsonObject { [AttachmentField] = JsonNode.Parse(attachment) };

        return JsonSerializer.SerializeToUtf8Bytes(item, _json);
    }
}

/// <summary>A content the pipeline has parsed.</summary>
/// <param name="Id">The document the content was parsed for.</param>
/// <param name="SequenceNumber">The sequence number of the write that stored that document.</param>
/// <param name="PrimaryTerm">The primary term of that write.</param>
/// <param name="Attachment">The extraction as JSON, once it was read from the document and is short enough to keep.</param>
/// <param name="TooLongToKeep">The extraction of this content was read once and is longer than what is kept: a document parsed for it is not asked for its extraction again.</param>
internal sealed record KnownContent(string Id, long SequenceNumber, long PrimaryTerm, byte[] Attachment, bool TooLongToKeep = false);
