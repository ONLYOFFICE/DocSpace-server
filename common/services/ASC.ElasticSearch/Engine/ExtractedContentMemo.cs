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
/// one more parse. The key holds the tenant and the index, so a content is never taken from another portal, and
/// how many times the process has seen the index cleared: an index created in place of a cleared one numbers its
/// writes from the start, so a document there can repeat the write an entry names while it holds another content.
/// The process that clears an index counts it before the index goes away; another process counts it when the
/// notification arrives, which is sent once the new index exists (<c>BaseIndexer.ClearAsync</c>). Between the two
/// that process still reads the entries of the index that is gone, and a document of the new index whose id and
/// write repeat the ones an entry names gives it the extraction of the content that document holds now.
/// </remarks>
[Singleton]
public class ExtractedContentMemo(IFusionCacheProvider cacheProvider)
{
    /// <summary>A longer content is sent to the pipeline each time: the content is read once more to hash it.</summary>
    internal const int MaxContentLength = 1024 * 1024;

    /// <summary>A longer extraction is not kept in memory: it is read from the document it was made for.</summary>
    internal const int MaxKeptExtraction = 2 * 1024;

    /// <summary>
    /// An answer to a read of an extraction longer than this many bytes is not kept, and its read stops one byte
    /// past them, which tells it from an answer of that length: the text extracted from a content has no limit of
    /// its own (a packed document of <see cref="MaxContentLength"/> can hold far more text), and the answer is held
    /// in memory whole. A content with a longer one goes to the pipeline each time.
    /// </summary>
    internal const int MaxReadExtraction = MaxContentLength;

    /// <summary>How long a content is remembered after it was last parsed or first taken from its document.</summary>
    internal static readonly TimeSpan Duration = TimeSpan.FromMinutes(5);

    // the fields AttachmentPipeline reads and writes
    private const string DocumentField = "document";
    private const string AttachmentField = "attachment";
    private const string ErrorField = "attachmentError";

    internal static readonly string[] ExtractionFields = [$"{DocumentField}.{AttachmentField}", $"{DocumentField}.{ErrorField}"];

    private static readonly JsonSerializerOptions _json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IFusionCache _cache = cacheProvider.GetMemoryCache();

    /// <param name="cleared">How many times the process has seen the index cleared (<see cref="BaseIndexerHelper.ClearedCount"/>).</param>
    internal static string GetExtractedContentCacheKey(int tenantId, string indexName, int cleared, string hash)
    {
        return $"{tenantId}extractedcontent{indexName}:{cleared.ToString(CultureInfo.InvariantCulture)}:{hash}";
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

    internal async Task<KnownContent> FindAsync(int tenantId, string indexName, int cleared, string hash)
    {
        var known = await _cache.TryGetAsync<KnownContent>(GetExtractedContentCacheKey(tenantId, indexName, cleared, hash));

        return known.HasValue ? known.Value : null;
    }

    internal async Task RememberAsync(int tenantId, string indexName, int cleared, string hash, KnownContent known)
    {
        await _cache.SetAsync(GetExtractedContentCacheKey(tenantId, indexName, cleared, hash), known, Duration);
    }

    /// <summary>
    /// The extraction of a document, as JSON, from the answer to a read of that document. Null when the answer is not
    /// about the write that stored the parsed content (the document is gone or was written since), when the document
    /// has no extraction, or when its content could not be parsed.
    /// </summary>
    internal static byte[] ReadExtraction(ReadOnlyMemory<byte> answer, long sequenceNumber, long primaryTerm)
    {
        // walked as a document, not read into a type: the extraction is passed on as the JSON the index gave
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
/// <param name="TooLongToRead">The answer with the extraction of this content was longer than <see cref="ExtractedContentMemo.MaxReadExtraction"/>: the content is parsed for each document, and no document is asked for its extraction.</param>
internal sealed record KnownContent(string Id, long SequenceNumber, long PrimaryTerm, byte[] Attachment, bool TooLongToKeep = false, bool TooLongToRead = false);

/// <summary>What a read of an extraction gave.</summary>
/// <param name="Extraction">The extraction as JSON, or null when the document cannot give it.</param>
/// <param name="TooLong">The answer was longer than <see cref="ExtractedContentMemo.MaxReadExtraction"/> and was not read to its end.</param>
internal readonly record struct ExtractionRead(byte[] Extraction, bool TooLong);

/// <summary>The answer of OpenSearch as bytes, kept only when it is no longer than a limit.</summary>
public sealed class BoundedBytesResponse : OpenSearchResponseBase
{
    /// <summary>The body, or null when there was none or it is longer than the limit.</summary>
    public byte[] Body { get; init; }

    /// <summary>The body is longer than the limit: the rest of it was not read.</summary>
    public bool TooLong { get; init; }
}

/// <summary>
/// Reads an answer into a <see cref="BoundedBytesResponse"/> from the stream the client hands over, and stops one
/// byte past the limit. With trace logging of the client on (<see cref="Client"/> sets DisableDirectStreaming then)
/// the client itself has read the whole answer into memory before this: the limit then bounds what is kept, not
/// what is read (<c>DocumentKnownContentIndexTests</c> has a test of each).
/// </summary>
internal sealed class BoundedBytesResponseBuilder(int limit) : CustomResponseBuilderBase
{
    private const int BufferSize = 16 * 1024;

    public override object DeserializeResponse(IOpenSearchSerializer serializer, IApiCallDetails response, Stream stream)
    {
        using var body = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);

        try
        {
            // one byte past the limit is asked for at most, as the shared bounded read of the asynchronous path does: it
            // tells a longer answer from one of that length
            int read;
            while (body.Length <= limit && (read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, limit + 1L - body.Length))) > 0)
            {
                body.Write(buffer, 0, read);
            }

            if (body.Length > limit)
            {
                return new BoundedBytesResponse { TooLong = true };
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return new BoundedBytesResponse { Body = body.ToArray() };
    }

    public override async Task<object> DeserializeResponseAsync(IOpenSearchSerializer serializer, IApiCallDetails response, Stream stream, CancellationToken ctx = default)
    {
        // the shared bounded read stops one byte past the limit, which tells a longer answer from one of that length
        await using var body = await stream.ReadAtMostAsync(limit, ctx);

        return body.Length > limit ? new BoundedBytesResponse { TooLong = true } : new BoundedBytesResponse { Body = body.ToArray() };
    }
}
