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

namespace ASC.Files.Core.Services.DocumentBuilderService;

public class DocumentBuilderScriptHelper
{
    public static string GetTempFileName(string ext)
    {
        return $"temp{DateTime.UtcNow.Ticks}{ext}";
    }

    // The script of a DocumentBuilderInputData is either a path to a temp file or the script itself;
    // File.Exists tells the two apart and never throws on a non-path value.
    public static void DeleteScriptFile(string script)
    {
        try
        {
            if (!string.IsNullOrEmpty(script) && System.IO.File.Exists(script))
            {
                System.IO.File.Delete(script);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Copies a body of the document service under the caller's deadline, never past <paramref name="limit"/>.
    /// </summary>
    public static async Task CopyLimitedAsync(HttpResponseMessage response, Stream target, long limit, string tooLarge, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > limit)
        {
            throw new InvalidOperationException(tooLarge);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);

        var buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            copied += read;
            if (copied > limit)
            {
                throw new InvalidOperationException(tooLarge);
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }

    // The report table style is declared by more than one report, so it lives in a script of its own
    // and is inlined into whichever template asks for it by this placeholder. The templates stay
    // standalone resources without carrying a copy of the declaration each.
    private const string TableStylePlaceholder = "${reportTableStyle}";
    private const string TableStyleTemplateFileName = "ReportTableStyle.docbuilder";

    public static async Task<string> ReadTemplateFromEmbeddedResource(string templateFileName)
    {
        var template = await ReadEmbeddedResourceAsync(templateFileName);

        if (template == null || !template.Contains(TableStylePlaceholder))
        {
            return template;
        }

        var tableStyle = await ReadEmbeddedResourceAsync(TableStyleTemplateFileName)
                         ?? throw new Exception($"Template not found: {TableStyleTemplateFileName}");

        return template.Replace(TableStylePlaceholder, tableStyle);
    }

    private static async Task<string> ReadEmbeddedResourceAsync(string templateFileName)
    {
        var templateNamespace = typeof(DocumentBuilderScriptHelper).Namespace;
        var resourceName = $"{templateNamespace}.ScriptTemplates.{templateFileName}";

        var assembly = Assembly.GetExecutingAssembly();
        await using var stream = assembly.GetManifestResourceStream(resourceName);

        if (stream == null)
        {
            return null;
        }

        using var streamReader = new StreamReader(stream);
        return await streamReader.ReadToEndAsync();
    }

    // The date cell format for the document builder: the culture's short date pattern plus its long
    // time pattern, with the .NET "tt" designator swapped for the builder's own AM/PM token. The only
    // place that mapping is done — everything that needs a date cell format goes through here.
    //
    // The long time pattern is deliberate: reports show seconds. Audit events and wallet operations
    // are ordered by time, so rows falling inside the same minute have to stay distinguishable. This
    // is the single format for every report — header lines and data cells alike.
    public static string GetLongDateTimeFormat(CultureInfo culture)
    {
        return $"{culture.DateTimeFormat.ShortDatePattern} {culture.DateTimeFormat.LongTimePattern.Replace("tt", "AM/PM")}";
    }

    public static int[] ConvertHtmlColorToRgb(string color, double opacity)
    {
        if (color[0] != '#' || color.Length != 7 || opacity < 0 || opacity > 1)
        {
            throw new ArgumentException();
        }

        return
        [
            ApplyOpacity(255, Convert.ToInt32(color.Substring(1, 2), 16), opacity),
            ApplyOpacity(255, Convert.ToInt32(color.Substring(3, 2), 16), opacity),
            ApplyOpacity(255, Convert.ToInt32(color.Substring(5, 2), 16), opacity)
        ];

        static int ApplyOpacity(int background, int overlay, double opacity)
        {
            return (int)((1 - opacity) * background + opacity * overlay);
        }
    }
}
