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
namespace ASC.Files.Core.Text;

public interface ITextExtractor
{
    /// <summary>
    /// The text of a document: <see langword="null"/> when the document could not be parsed, an empty string when it
    /// was parsed and holds no text, such as a blank document.
    /// A request the extraction service fails throws; it is not read as a document without text.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">Cancels a waiting or a running extraction.</param>
    Task<string?> ExtractAsync(DocumentContent document, CancellationToken cancellationToken);
}

/// <summary>
/// Who waits for an extraction: the key under which <see cref="ITextExtractor"/> and <see cref="DocumentTextExtractor"/>
/// are registered, and the queue of <see cref="TextExtractionPool"/> the built-in extractor of that key uses.
/// </summary>
public enum ExtractionPriority
{
    /// <summary>A request waits for the text, such as a chat attachment.</summary>
    Interactive,

    /// <summary>A background job waits for the text, such as the vectorization of a knowledge file.</summary>
    Background
}