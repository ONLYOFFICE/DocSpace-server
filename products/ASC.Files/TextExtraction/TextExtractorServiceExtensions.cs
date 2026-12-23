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


namespace ASC.Files.TextExtraction;

public static class TextExtractorServiceExtensions
{
    /// <summary>
    /// Registers the <see cref="ITextExtractor"/> and the <see cref="DocumentTextExtractor"/> of the process, keyed by
    /// <see cref="ExtractionPriority"/>: <see cref="OpenSearchTextExtractor"/> for both keys when an OpenSearch connection
    /// is configured (<see cref="Settings.IsConfigured"/>), otherwise a <see cref="BuiltinTextExtractor"/> per key, both
    /// on the one <see cref="TextExtractionPool"/>. The <see cref="DocumentTextExtractor"/> takes the size limit of
    /// <see cref="TextExtractionSettings.MaxInputBytes"/> and the read deadline of <see cref="TextExtractionSettings.ReadTimeout"/>
    /// for its plain-text files with either, and reads as many of them at once as
    /// <see cref="TextExtractionSettings.Threads"/>, counted per key and apart from the documents of the pool. The choice
    /// is made when an extractor is first resolved and kept for the life of the process: an OpenSearch that is configured
    /// but down is not replaced by the built-in extractor. A second call does nothing, so the Monolith, which runs the AI
    /// server and the AI worker in one process, gets one thread pool.
    /// </summary>
    public static IServiceCollection AddTextExtractor(this IServiceCollection services)
    {
        AddKeyed(services, ExtractionPriority.Interactive);
        AddKeyed(services, ExtractionPriority.Background);

        return services;
    }

    private static void AddKeyed(IServiceCollection services, ExtractionPriority priority)
    {
        services.TryAddKeyedSingleton<ITextExtractor>(priority, (provider, _) => provider.GetRequiredService<Settings>().IsConfigured
            ? provider.GetRequiredService<OpenSearchTextExtractor>()
            : ActivatorUtilities.CreateInstance<BuiltinTextExtractor>(provider, priority));

        services.TryAddKeyedSingleton(priority, (provider, _) =>
        {
            var settings = provider.GetRequiredService<TextExtractionSettings>();

            return new DocumentTextExtractor(
                provider.GetRequiredKeyedService<ITextExtractor>(priority),
                settings.MaxInputBytes,
                settings.ReadTimeout,
                settings.Threads,
                provider.GetRequiredService<ILogger<DocumentTextExtractor>>());
        });
    }
}
