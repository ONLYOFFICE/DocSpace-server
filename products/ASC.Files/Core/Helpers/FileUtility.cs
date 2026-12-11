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

namespace ASC.Files.Core.Helpers;

[Singleton]
public class FileUtilityConfiguration
{
    public readonly List<FileFormatConfig> Formats;
    public readonly List<string> ExtsIndexing;
    public readonly List<string> ExtsImagePreviewed;
    public readonly List<string> ExtsMediaPreviewed;
    public readonly List<string> ExtsWebPreviewed = [];
    public readonly List<string> ExtsWebEdited = [];
    public readonly List<string> ExtsWebEncrypt = [];
    public readonly List<string> ExtsWebReviewed = [];
    public readonly List<string> ExtsWebCustomFilterEditing = [];
    public readonly List<string> ExtsWebRestrictedEditing = [];
    public readonly List<string> ExtsWebCommented = [];
    public readonly List<string> ExtsWebTemplate;
    public readonly List<string> ExtsMustConvert = [];

    /// <summary>
    /// The extensions each format converts to, by the extension of the format, as the <c>FileFormats</c> section
    /// lists them. Filled by the constructor and not changed afterwards.
    /// </summary>
    public readonly IDictionary<string, List<string>> ExtsConvertible;
    public readonly string MasterFormExtension;
    public readonly List<LogoColor> LogoColors;
    private readonly string _forceSave;
    public readonly int MaxPinnedRooms;
    public readonly Dictionary<FileType, string> InternalExtension;

    public FileUtilityConfiguration(IConfiguration configuration)
    {
        Formats = configuration.GetSection("FileFormats").Get<List<FileFormatConfig>>() ?? [];

        foreach (var format in Formats)
        {
            var newFormatName = $".{format.Name.TrimStart('.')}";
            if (format.Actions.Contains("auto-convert"))
            {
                ExtsMustConvert.Add(newFormatName);
            }

            if (format.Actions.Contains("edit"))
            {
                ExtsWebEdited.Add(newFormatName);
            }

            if (format.Actions.Contains("view"))
            {
                ExtsWebPreviewed.Add(newFormatName);
            }

            if (format.Actions.Contains("comment"))
            {
                ExtsWebCommented.Add(newFormatName);
            }

            if (format.Actions.Contains("review"))
            {
                ExtsWebReviewed.Add(newFormatName);
            }

            if (format.Actions.Contains("encrypt"))
            {
                ExtsWebEncrypt.Add(newFormatName);
            }

            if (format.Actions.Contains("customfilter"))
            {
                ExtsWebCustomFilterEditing.Add(newFormatName);
            }

            if (format.Actions.Contains("fill"))
            {
                ExtsWebRestrictedEditing.Add(newFormatName);
            }
        }

        ExtsConvertible = BuildExtsConvertible(Formats);

        ExtsWebTemplate = configuration.GetSection("files:docservice:template-docs").Get<List<string>>() ?? [];
        MasterFormExtension = configuration["files:docservice:internal-form"] ?? ".docxf";

        ExtsIndexing = configuration.GetSection("files:index").Get<List<string>>() ?? [];
        ExtsImagePreviewed = configuration.GetSection("files:viewed-images").Get<List<string>>() ?? [];
        ExtsMediaPreviewed = configuration.GetSection("files:viewed-media").Get<List<string>>() ?? [];

        LogoColors = configuration.GetSection("logocolors").Get<List<LogoColor>>() ?? [];
        _forceSave = configuration["files:docservice:forcesave"];
        MaxPinnedRooms = int.Parse(configuration["files:pin"] ?? "10");
        InternalExtension = new Dictionary<FileType, string>
        {
            { FileType.Document, configuration["files:docservice:internal-doc"] ?? ".docx" },
            { FileType.Spreadsheet, configuration["files:docservice:internal-xls"] ?? ".xlsx" },
            { FileType.Presentation, configuration["files:docservice:internal-ppt"] ?? ".pptx" },
            { FileType.Pdf, configuration["files:docservice:internal-pdf"] ?? ".pdf" }
        };
    }

    /// <summary>
    /// The outputs of each format under its extension: lower case with the dot, the outputs with the dot. A format
    /// listed more than once joins its outputs, and one with no output has no entry.
    /// </summary>
    internal static Dictionary<string, List<string>> BuildExtsConvertible(IEnumerable<FileFormatConfig> formats)
    {
        var extsConvertible = new Dictionary<string, List<string>>();

        foreach (var format in formats)
        {
            var input = $".{format.Name.ToLower().TrimStart('.')}";

            foreach (var output in format.Convert)
            {
                if (string.IsNullOrEmpty(output))
                {
                    continue;
                }

                if (!extsConvertible.TryGetValue(input, out var outputs))
                {
                    extsConvertible[input] = outputs = [];
                }

                outputs.Add($".{output.TrimStart('.')}");
            }
        }

        return extsConvertible;
    }

    internal bool GetCanForcesave()
    {
        return !bool.TryParse(_forceSave ?? "", out var canForcesave) || canForcesave;
    }
}

public class LogoColor
{
    public byte R { get; set; }
    public byte G { get; set; }
    public byte B { get; set; }
}

/// <summary>
/// The file accessibility.
/// </summary>
public enum Accessibility
{
    [Description("Image view")]
    ImageView = 0,

    [Description("Media view")]
    MediaView = 1,

    [Description("Web view")]
    WebView = 2,

    [Description("Web edit")]
    WebEdit = 3,

    [Description("Web review")]
    WebReview = 4,

    [Description("Web custom filter editing")]
    WebCustomFilterEditing = 5,

    [Description("Web restricted editing")]
    WebRestrictedEditing = 6,

    [Description("Web comment")]
    WebComment = 7,

    [Description("Can convert")]
    CanConvert = 9,

    [Description("Must convert")]
    MustConvert = 10
}

[Scope]
public class FileUtility(
        FileUtilityConfiguration fileUtilityConfiguration,
        FilesLinkUtility filesLinkUtility,
        DaoFactory daoFactory)
{
    #region method

    public static string GetFileExtension(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return string.Empty;
        }

        string extension = null;
        try
        {
            extension = Path.GetExtension(fileName);
        }
        catch (Exception)
        {
            var position = fileName.LastIndexOf('.');
            if (0 <= position)
            {
                extension = fileName[position..].Trim().ToLower();
            }
        }
        return extension == null ? string.Empty : extension.Trim().ToLower();
    }

    public string GetInternalExtension(string fileName)
    {
        var extension = GetFileExtension(fileName);
        return InternalExtension.GetValueOrDefault(GetFileTypeByExtention(extension), extension);
    }

    public string GetGoogleDownloadableExtension(string googleExtension)
    {
        googleExtension = GetFileExtension(googleExtension);
        if (googleExtension.Equals(".gdraw"))
        {
            return ".pdf";
        }

        return GetInternalExtension(googleExtension);
    }

    public string GetInternalConvertExtension(string fileName)
    {
        return "ooxml";
    }

    /// <summary>
    /// Whether the value is a bare file extension: ASCII letters and digits, with at most one leading dot. A value from a
    /// request that becomes part of a file name is checked with it, so that no path separator or ".." gets in.
    /// </summary>
    public static bool IsBareExtension(string extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return false;
        }

        var span = extension.AsSpan();
        if (span[0] == '.')
        {
            span = span[1..];
        }

        if (span.IsEmpty)
        {
            return false;
        }

        foreach (var c in span)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether a requested target format may go into a file name: no format at all (the file is not converted), or
    /// a bare extension (<see cref="IsBareExtension"/>).
    /// </summary>
    public static bool IsAllowedTargetFormat(string extension)
    {
        return string.IsNullOrEmpty(extension) || IsBareExtension(extension);
    }

    public static string ReplaceFileExtension(string fileName, string newExtension)
    {
        newExtension = string.IsNullOrEmpty(newExtension) ? string.Empty : newExtension;
        return Path.GetFileNameWithoutExtension(fileName)
                 + "." + newExtension.TrimStart('.');
    }

    public static FileType GetFileTypeByFileName(string fileName)
    {
        return GetFileTypeByExtention(GetFileExtension(fileName));
    }

    public static FileType GetFileTypeByExtention(string extension)
    {
        extension = extension.ToLower();

        if (ExtsPdf.Contains(extension))
        {
            return FileType.Pdf;
        }

        if (ExtsDocument.Contains(extension))
        {
            return FileType.Document;
        }

        if (ExtsSpreadsheet.Contains(extension))
        {
            return FileType.Spreadsheet;
        }

        if (ExtsPresentation.Contains(extension))
        {
            return FileType.Presentation;
        }

        if (ExtsImage.Contains(extension))
        {
            return FileType.Image;
        }

        if (ExtsArchive.Contains(extension))
        {
            return FileType.Archive;
        }

        if (ExtsAudio.Contains(extension))
        {
            return FileType.Audio;
        }

        if (ExtsVideo.Contains(extension))
        {
            return FileType.Video;
        }

        if (ExtsDiagram.Contains(extension))
        {
            return FileType.Diagram;
        }

        return FileType.Unknown;
    }

    public async Task<IDictionary<Accessibility, bool>> GetAccessibility<T>(File<T> file)
    {
        var fileName = file.Title;

        var result = new Dictionary<Accessibility, bool>();

        foreach (var r in Enum.GetValues<Accessibility>())
        {
            var val = r switch
            {
                Accessibility.ImageView => CanImageView(fileName),
                Accessibility.MediaView => CanMediaView(fileName),
                Accessibility.WebView => GetWebViewAccessibility(fileName),
                Accessibility.WebEdit => CanWebEdit(fileName),
                Accessibility.WebReview => CanWebReview(fileName),
                Accessibility.WebCustomFilterEditing => CanWebCustomFilterEditing(fileName),
                Accessibility.WebRestrictedEditing => CanWebRestrictedEditing(fileName),
                Accessibility.WebComment => CanWebComment(fileName),
                Accessibility.CanConvert => await CanConvert(file),
                Accessibility.MustConvert => MustConvert(fileName),
                _ => false
            };

            result.Add(r, val);
        }

        return result;
    }

    public bool CanImageView(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsImagePreviewed.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    public bool CanMediaView(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsMediaPreviewed.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    public bool GetWebViewAccessibility(string fileName)
    {
        var ext = GetFileExtension(fileName).ToLower();
        return !ext.Equals(".pdf") && ExtsWebPreviewed.Contains(ext);
    }

    public bool CanWebView(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsWebPreviewed.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    public bool CanWebEdit(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsWebEdited.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    public bool CanWebReview(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsWebReviewed.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase)) && CanWebEdit(fileName);
    }

    public bool CanWebCustomFilterEditing(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsWebCustomFilterEditing.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase)) && CanWebEdit(fileName);
    }

    public bool CanWebRestrictedEditing(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsWebRestrictedEditing.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    public bool CanWebComment(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsWebCommented.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase)) && CanWebEdit(fileName);
    }

    public async Task<bool> CanConvert<T>(File<T> file)
    {
        var folderDao = daoFactory.GetCacheFolderDao<T>();
        var room = await DocSpaceHelper.GetParentRoom(file, folderDao);

        if (room is { SettingsPrivate: true })
        {
            return false;
        }

        if (DocSpaceHelper.IsWatermarkEnabled(room))
        {
            return false;
        }

        var ext = GetFileExtension(file.Title);
        return (await GetExtsConvertibleAsync()).ContainsKey(ext);
    }

    public bool MustConvert(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsMustConvert.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    public bool CanIndex(string fileName)
    {
        var ext = GetFileExtension(fileName);
        return ExtsIndexing.Exists(r => r.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    #endregion

    #region member

    private static readonly Task<IDictionary<string, List<string>>> _noExtsConvertible =
        Task.FromResult<IDictionary<string, List<string>>>(new Dictionary<string, List<string>>());

    private static Task<IDictionary<string, List<string>>> _extsConvertible;

    /// <summary>
    /// The extensions a file of each extension converts to, and no extension at all when the conversion service has
    /// no address. Which of the two it is, the first call decides for the process.
    /// </summary>
    public Task<IDictionary<string, List<string>>> GetExtsConvertibleAsync()
    {
        // Both tables are filled before the first call: a caller gets one of them as it is, with no table to fill
        // and no lock to wait for.
        return _extsConvertible ??= string.IsNullOrEmpty(filesLinkUtility.DocServiceConverterUrl)
            ? _noExtsConvertible
            : Task.FromResult(fileUtilityConfiguration.ExtsConvertible);
    }

    public List<string> ExtsUploadable
    {
        get
        {
            if (field == null)
            {
                field = [];
                field.AddRange(ExtsWebPreviewed);
                field.AddRange(ExtsWebEdited);
                field.AddRange(ExtsImagePreviewed);
                field = field.Distinct().ToList();
            }
            return field;
        }
    }

    private List<string> ExtsIndexing => fileUtilityConfiguration.ExtsIndexing;

    public List<string> ExtsImagePreviewed => fileUtilityConfiguration.ExtsImagePreviewed;

    public List<string> ExtsMediaPreviewed => fileUtilityConfiguration.ExtsMediaPreviewed;

    public List<string> ExtsWebPreviewed
    {
        get
        {
            if (string.IsNullOrEmpty(filesLinkUtility.DocServiceApiUrl))
            {
                return [];
            }

            return fileUtilityConfiguration.ExtsWebPreviewed;
        }
    }

    public List<string> ExtsWebEdited
    {
        get
        {
            if (string.IsNullOrEmpty(filesLinkUtility.DocServiceApiUrl))
            {
                return [];
            }

            return fileUtilityConfiguration.ExtsWebEdited;
        }
    }

    public List<string> ExtsWebEncrypt => fileUtilityConfiguration.ExtsWebEncrypt;

    public List<string> ExtsWebReviewed
    {
        get
        {
            if (string.IsNullOrEmpty(filesLinkUtility.DocServiceApiUrl))
            {
                return [];
            }

            return fileUtilityConfiguration.ExtsWebReviewed;
        }
    }

    public List<string> ExtsWebCustomFilterEditing
    {
        get
        {
            if (string.IsNullOrEmpty(filesLinkUtility.DocServiceApiUrl))
            {
                return [];
            }

            return fileUtilityConfiguration.ExtsWebCustomFilterEditing;
        }
    }

    public List<string> ExtsWebRestrictedEditing
    {
        get
        {
            if (string.IsNullOrEmpty(filesLinkUtility.DocServiceApiUrl))
            {
                return [];
            }

            return fileUtilityConfiguration.ExtsWebRestrictedEditing;
        }
    }

    public List<string> ExtsWebCommented
    {
        get
        {
            if (string.IsNullOrEmpty(filesLinkUtility.DocServiceApiUrl))
            {
                return [];
            }

            return fileUtilityConfiguration.ExtsWebCommented;
        }
    }

    public List<string> ExtsWebTemplate => fileUtilityConfiguration.ExtsWebTemplate;

    public List<string> ExtsMustConvert
    {
        get
        {
            if (string.IsNullOrEmpty(filesLinkUtility.DocServiceConverterUrl))
            {
                return [];
            }

            return fileUtilityConfiguration.ExtsMustConvert;
        }
    }

    public static readonly ImmutableList<string> ExtsArchive = new List<string>
    {
                ".zip", ".rar", ".ace", ".arc", ".arj",
                ".bh", ".cab", ".enc", ".gz", ".ha",
                ".jar", ".lha", ".lzh", ".pak", ".pk3",
                ".tar", ".tgz", ".gz", ".uu", ".uue", ".xxe",
                ".z", ".zoo"
            }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsVideo = new List<string>
    {
                ".3gp", ".asf", ".avi", ".f4v",
                ".fla", ".flv", ".m2ts", ".m4v",
                ".mkv", ".mov", ".mp4", ".mpeg",
                ".mpg", ".mts", ".ogv", ".svi",
                ".vob", ".webm", ".wmv"
            }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsAudio = new List<string>
    {
                ".aac", ".ac3", ".aiff", ".amr",
                ".ape", ".cda", ".flac", ".m4a",
                ".mid", ".mka", ".mp3", ".mpc",
                ".oga", ".ogg", ".pcm", ".ra",
                ".raw", ".wav", ".wma"
            }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsImage = new List<string>
    {
                ".bmp", ".cod", ".gif", ".ief", ".jpe", ".jpeg", ".jpg",
                ".jfif", ".tiff", ".tif", ".cmx", ".ico", ".pnm", ".pbm",
                ".png", ".ppm", ".rgb", ".svg", ".xbm", ".xpm", ".xwd",
                ".svgt", ".svgy", ".gdraw", ".webp", ".heic", ".heif"
            }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsSpreadsheet = new List<string>
    {
                ".xls", ".xlsx", ".xlsm",
                ".xlt", ".xltx", ".xltm",
                ".ods", ".fods", ".ots", ".csv",
                ".sxc", ".et", ".ett",
                ".xlst", ".xlsy", ".xlsb",
                ".gsheet",
                ".numbers"
            }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsPresentation = new List<string>
    {
                ".pps", ".ppsx", ".ppsm",
                ".ppt", ".pptx", ".pptm",
                ".pot", ".potx", ".potm",
                ".odp", ".fodp", ".otp",
                ".dps", ".dpt", ".sxi",
                ".pptt", ".ppty",
                ".gslides",
                ".key", ".odg"
            }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsDocument = new List<string>
    {
                ".doc", ".docx", ".docm",
                ".dot", ".dotx", ".dotm",
                ".odt", ".fodt", ".ott", ".rtf", ".txt",
                ".html", ".htm", ".mht", ".mhtml", ".xml",
                ".pdf", ".djvu", ".fb2", ".epub", ".xps",".oxps",
                ".sxw", ".stw", ".wps", ".wpt",
                ".doct", ".docy",
                ".gdoc",
                ".drawio",
                ".md", ".markdown",
                ".oform",
                ".pages", ".hwp", ".hwpx"
            }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsPdf = new List<string>
    {
                ".pdf"
            }.ToImmutableList();

    /// <summary>
    /// Extensions the product creates verbatim instead of rewriting to the internal office format:
    /// they are editable document types whose native format is the point of choosing them.
    /// </summary>
    public static readonly ImmutableList<string> ExtsKeepOnCreate = new List<string>
    {
                ".md", ".markdown"
            }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsTemplate = new List<string>
    {
                ".ott", ".ots", ".otp",
                ".dot", ".dotm", ".dotx",
                ".xlt", ".xltm", ".xltx",
                ".pot", ".potm", ".potx"
    }.ToImmutableList();

    public static readonly ImmutableList<string> ExtsDiagram = new List<string>
    {
                ".vsdm", ".vsdx", ".vssm",
                ".vssx", ".vstm", ".vstx"
            }.ToImmutableList();

    public const string WatermarkedDocumentExt = ".pdf";

    public Dictionary<FileType, string> InternalExtension => fileUtilityConfiguration.InternalExtension;

    public string MasterFormExtension => fileUtilityConfiguration.MasterFormExtension;

    public enum CsvDelimiter
    {
        None = 0,
        Tab = 1,
        Semicolon = 2,
        Colon = 3,
        Comma = 4,
        Space = 5
    }

    public bool GetCanForcesave() => fileUtilityConfiguration.GetCanForcesave();

    #endregion
}
