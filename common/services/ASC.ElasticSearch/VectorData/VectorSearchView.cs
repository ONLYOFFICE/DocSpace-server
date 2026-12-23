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

#nullable enable

namespace ASC.ElasticSearch.VectorData;

public class VectorSearchView<TRecord> where TRecord : class
{
    // ReSharper disable once StaticMemberInGenericType
    private static readonly PropertyInfo[] _vectorProperties = OpenSearchVectorMapper.GetVectorProperties(typeof(TRecord));

    private readonly OpenSearchClient? _openSearchClient;
    private readonly IReadOnlyCollection<string> _names;
    private readonly string _collectionName;

    public VectorSearchView(OpenSearchClient? openSearchClient, IReadOnlyCollection<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);

        if (names.Count == 0)
        {
            throw new ArgumentException(@"At least one index name must be specified.", nameof(names));
        }

        _openSearchClient = openSearchClient;
        _names = names;
        _collectionName = string.Join(',', names);
    }

    public async IAsyncEnumerable<TRecord> HybridSearchAsync(
        HybridSearchQuery<TRecord> searchQuery,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        EnsureClientConfigured();
        ValidateHybridSearchQuery(searchQuery);

        var vectorField = ResolveFieldName(searchQuery.VectorField);
        var lexicalFields = searchQuery.LexicalFields
            .Select(ResolveFieldName)
            .ToArray();

        var k = searchQuery.K ?? searchQuery.Top;

        QueryContainer lexicalQuery = new MultiMatchQuery
        {
            Query = searchQuery.LexicalQuery,
            Fields = lexicalFields
        };

        var knnQuery = new KnnQuery
        {
            Field = vectorField,
            Vector = searchQuery.Vector,
            K = k
        };

        if (searchQuery.Filter != null)
        {
            var translator = new OpenSearchFilterTranslator<TRecord>(_openSearchClient!.Infer);
            var filter = translator.Translate(searchQuery.Filter);

            lexicalQuery = new BoolQuery { Must = [lexicalQuery], Filter = [filter] };
            knnQuery.Filter = filter;
        }

        var request = new SearchRequest(Indices.Index([.. _names]))
        {
            IgnoreUnavailable = true,
            Size = searchQuery.Top,
            SearchPipeline = HybridSearchPipeline.Name,
            Query = new HybridQuery { Queries = [lexicalQuery, knnQuery] },
            Source = WithoutVectors()
        };

        var response = await OperationHandler.RunAsync<ISearchResponse<TRecord>, OpenSearchClientException>(
            _collectionName,
            "hybrid_search",
            async () => await _openSearchClient!.SearchAsync<TRecord>(request, cancellationToken));

        foreach (var hit in response.Hits)
        {
            if (hit.Source != null)
            {
                yield return hit.Source;
            }
        }
    }

    // Restoring a vector from k-NN derived source fails with "Already closed: MemorySegmentIndexInput" after
    // segment merges, so search responses must not ask for it (OpenSearch 3.5, fixed in 3.6):
    // https://github.com/opensearch-project/k-NN/issues/3191
    // https://github.com/opensearch-project/k-NN/pull/3138
    private static SourceFilter WithoutVectors()
    {
        return new SourceFilter { Excludes = _vectorProperties };
    }

    private void EnsureClientConfigured()
    {
        if (_openSearchClient is null)
        {
            throw new InvalidOperationException("OpenSearch is not configured. Check the OpenSearch connection settings.");
        }
    }

    private static void ValidateSearchArguments(Expression<Func<TRecord, object>> propertySelector, float[] vector, int top)
    {
        ArgumentNullException.ThrowIfNull(propertySelector);
        ArgumentNullException.ThrowIfNull(vector);

        if (top <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(top), @"Top must be greater than 0.");
        }
    }

    private static void ValidateHybridSearchQuery(HybridSearchQuery<TRecord> searchQuery)
    {
        ArgumentNullException.ThrowIfNull(searchQuery);
        ValidateSearchArguments(searchQuery.VectorField, searchQuery.Vector, searchQuery.Top);
        ArgumentException.ThrowIfNullOrWhiteSpace(searchQuery.LexicalQuery);
        ArgumentNullException.ThrowIfNull(searchQuery.LexicalFields);

        if (searchQuery.LexicalFields.Count <= 0)
        {
            throw new ArgumentException(@"At least one lexical field must be specified.", nameof(searchQuery));
        }

        if (searchQuery.K is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(searchQuery), @"K must be greater than 0.");
        }
    }

    private string ResolveFieldName(Expression<Func<TRecord, object>> selector)
    {
        var property = selector.Body switch
        {
            MemberExpression { Member: PropertyInfo propertyInfo } => propertyInfo,
            UnaryExpression
            {
                NodeType: ExpressionType.Convert, Operand: MemberExpression
                {
                    Member: PropertyInfo propertyInfo
                }
            } => propertyInfo,
            _ => throw new NotSupportedException("Only direct property selectors are supported.")
        };

        return _openSearchClient!.Infer.Field(property);
    }
}
