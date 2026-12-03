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

namespace ASC.Files.Core.Services.TemplateGalleryService;

/// <summary>
/// The template gallery settings.
/// </summary>
public class TemplateGallerySettings
{
    /// <summary>
    /// The template gallery domain.
    /// </summary>
    public string Domain { get; set; }

    /// <summary>
    /// The template gallery path.
    /// </summary>
    public string Path { get; set; }

    /// <summary>
    /// The template gallery dashboard.
    /// </summary>
    public string Dashboard { get; set; }

    /// <summary>
    /// The form signature.
    /// </summary>
    public string Signature { get; set; }

    /// <summary>
    /// The settings for uploading a form to the template gallery.
    /// </summary>
    public TemplateGallerySettings Upload { get; set; }
}

/// <summary>
/// Where the template gallery is configured. Before 4.1 the sections were named <c>files:oform</c> and
/// <c>csp:oform</c>; each is still read while its new section is absent.
/// </summary>
public static class TemplateGalleryConfiguration
{
    public const string SectionKey = "files:template-gallery";
    public const string LegacySectionKey = "files:oform";
    public const string CspSectionKey = "csp:template-gallery";
    public const string LegacyCspSectionKey = "csp:oform";

    /// <summary>
    /// The signature the editor writes into a PDF form; <c>signature</c> of the section overrides it.
    /// </summary>
    public const string DefaultFormSignature = "ONLYOFFICEFORM";

    public static IConfigurationSection GetSection(IConfiguration configuration)
    {
        return Pick(configuration, SectionKey, LegacySectionKey);
    }

    public static IConfigurationSection GetCspSection(IConfiguration configuration)
    {
        return Pick(configuration, CspSectionKey, LegacyCspSectionKey);
    }

    /// <summary>
    /// The configured form signature, or <see cref="DefaultFormSignature"/> when none is configured.
    /// </summary>
    public static string GetFormSignature(IConfiguration configuration)
    {
        var signature = GetSection(configuration)["signature"];

        return string.IsNullOrEmpty(signature) ? DefaultFormSignature : signature;
    }

    /// <summary>
    /// Whether a section is read under its pre-4.1 name.
    /// </summary>
    public static bool UsesLegacySection(IConfiguration configuration)
    {
        return IsLegacy(configuration, SectionKey, LegacySectionKey) || IsLegacy(configuration, CspSectionKey, LegacyCspSectionKey);
    }

    private static bool IsLegacy(IConfiguration configuration, string key, string legacyKey)
    {
        return !configuration.GetSection(key).Exists() && configuration.GetSection(legacyKey).Exists();
    }

    private static IConfigurationSection Pick(IConfiguration configuration, string key, string legacyKey)
    {
        return IsLegacy(configuration, key, legacyKey) ? configuration.GetSection(legacyKey) : configuration.GetSection(key);
    }
}
