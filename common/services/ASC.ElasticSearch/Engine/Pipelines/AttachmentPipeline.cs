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

namespace ASC.ElasticSearch.Engine.Pipelines;

internal static class AttachmentPipeline
{
    public const string Name = "attachments";

    /// <summary>
    /// What the processor extracts: every property it knows but the language. Without a list it detects the language
    /// of each file, and the first detection loads the profiles of all languages into the heap of OpenSearch for good:
    /// 123 MB of live heap grew to 220 MB after two small documents, and to 131 MB without the language (OpenSearch
    /// 3.5.0, a 512 MB heap, measured 2026-12-21). No code reads the language; the search reads only the content.
    /// </summary>
    internal static readonly string[] Properties = ["content", "title", "author", "keywords", "date", "content_type", "content_length"];

    extension(OpenSearchClient client)
    {
        public void AddAttachmentPipeline()
        {
            client.Ingest.PutPipeline(Name, p =>
                p.Processors(pp =>
                    pp.Attachment<Attachment>(a =>
                            a.Field("document.data")
                                .TargetField("document.attachment")
                                .IndexedCharacters(-1)
                                .Properties(Properties)
                                .IgnoreMissing()
                                // Unreadable content - an encrypted or a damaged file - must not fail the whole
                                // index request: the document still has to be searchable by its metadata. The
                                // reason is kept on the document itself, so the affected files stay countable.
                                .OnFailure(of => of.Set<Document>(s => s
                                    .Field("document.attachmentError")
                                    .Value("{{_ingest.on_failure_message}}"))))
                        .Remove<Document>(x =>
                            x.Field("document.data")
                                .IgnoreMissing())));
        }
    }
}
