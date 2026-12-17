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

[Scope]
public class FilesLinkUtility
{
    public const string FilesBaseVirtualPath = "~/";
    public const string EditorPage = "doceditor";
    public TimeSpan DefaultLinkLifeTime { get; }
    public const int MaxLinkLifeTimeInYears = 10;

    private readonly CommonLinkUtility _commonLinkUtility;
    private readonly BaseCommonLinkUtility _baseCommonLinkUtility;
    private readonly CoreBaseSettings _coreBaseSettings;
    private readonly CoreSettings _coreSettings;
    private readonly IConfiguration _configuration;
    private readonly InstanceCrypto _instanceCrypto;
    private readonly TenantManager _tenantManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public FilesLinkUtility(
        CommonLinkUtility commonLinkUtility,
        BaseCommonLinkUtility baseCommonLinkUtility,
        CoreBaseSettings coreBaseSettings,
        CoreSettings coreSettings,
        IConfiguration configuration,
        InstanceCrypto instanceCrypto,
        TenantManager tenantManager,
        IHttpContextAccessor httpContextAccessor = null)
    {
        _httpContextAccessor = httpContextAccessor;
        _commonLinkUtility = commonLinkUtility;
        _baseCommonLinkUtility = baseCommonLinkUtility;
        _coreBaseSettings = coreBaseSettings;
        _coreSettings = coreSettings;
        _configuration = configuration;
        _instanceCrypto = instanceCrypto;
        _tenantManager = tenantManager;
        DefaultLinkLifeTime = !TimeSpan.TryParse(configuration["externalLink:defaultLifetime"], out var defaultLifetime) ? TimeSpan.FromDays(7) : defaultLifetime;
    }

    public string FilesBaseAbsolutePath => _baseCommonLinkUtility.ToAbsolute(FilesBaseVirtualPath);

    public const string FileId = "fileid";
    public const string FolderId = "folderid";
    public const string Version = "version";
    public const string FileUri = "fileuri";
    public const string FileTitle = "title";
    public const string Action = "action";
    public const string TryParam = "try";
    public const string FolderUrl = "folderurl";
    public const string OutType = "outputtype";
    public const string AuthKey = "stream_auth";
    public const string Anchor = "anchor";
    public const string ShareKey = "share";
    public const string IsFile = "is_file";
    public const string View = "view";
    public const string ShardKey = "shardkey";
    public const string FillingSessionId = "fillingSessionId";

    public string FileHandlerPath => FilesBaseAbsolutePath + "filehandler.ashx";


    public string GetDocServiceUrl(bool defaultTenant = false)
    {
        var url = GetUrlSetting(FilesUrlKeys.Public, defaultTenant);
        if (!string.IsNullOrEmpty(url) && url != "/")
        {
            url = url.TrimEnd('/') + "/";
        }

        return url;
    }

    public async Task SetDocServiceUrlAsync(string value)
    {
        await SetUrlSettingAsync(FilesUrlKeys.Api);

        value = (value ?? "").Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(value))
        {
            value = value.TrimEnd('/') + "/";
            if (!new Regex(@"(^https?:\/\/)|^\/", RegexOptions.CultureInvariant).IsMatch(value))
            {
                value = "http://" + value;
            }
        }

        await SetUrlSettingAsync(FilesUrlKeys.Public, value);
    }

    public string GetDocServiceUrlInternal()
    {
        var url = GetUrlSetting(FilesUrlKeys.Internal);
        if (string.IsNullOrEmpty(url))
        {
            url = GetDocServiceUrl();
        }
        else
        {
            url = url.TrimEnd('/') + "/";
        }

        return url;
    }

    public async Task SetDocServiceUrlInternalAsync(string value)
    {
        await SetUrlSettingAsync(FilesUrlKeys.Converter);
        await SetUrlSettingAsync(FilesUrlKeys.Storage);
        await SetUrlSettingAsync(FilesUrlKeys.Command);
        await SetUrlSettingAsync(FilesUrlKeys.Docbuilder);

        value = (value ?? "").Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(value))
        {
            value = value.TrimEnd('/') + "/";
            if (!new Regex(@"(^https?:\/\/)", RegexOptions.CultureInvariant).IsMatch(value))
            {
                value = "http://" + value;
            }
        }

        if (GetDocServiceUrlInternal() != value)
        {
            await SetUrlSettingAsync(FilesUrlKeys.Internal, value);
        }
    }


    public string DocServiceApiUrl
    {
        get
        {
            var url = GetUrlSetting(FilesUrlKeys.Api);
            if (string.IsNullOrEmpty(url))
            {
                url = GetDocServiceUrl();
                if (!string.IsNullOrEmpty(url))
                {
                    url += "web-apps/apps/api/documents/api.js";
                }
            }
            return url;
        }
    }

    public string DocServicePreloadUrl
    {
        get
        {
            var url = GetUrlSetting(FilesUrlKeys.Preload);
            if (string.IsNullOrEmpty(url))
            {
                url = GetDocServiceUrl();
                if (!string.IsNullOrEmpty(url))
                {
                    url += "web-apps/apps/api/documents/preload.html";
                }
            }
            return url;
        }
    }

    public string DocServiceConverterUrl
    {
        get
        {
            var url = GetUrlSetting(FilesUrlKeys.Converter);
            if (string.IsNullOrEmpty(url))
            {
                url = GetDocServiceUrlInternal();
                if (!string.IsNullOrEmpty(url))
                {
                    url += "converter";
                }
            }
            return url;
        }
    }

    public string DocServiceConverterFromFileUrl
    {
        get
        {
            var url = DocServiceConverterUrl;
            if (!string.IsNullOrEmpty(url))
            {
                url = url.TrimEnd('/') + "/from-file";
            }
            return url;
        }
    }

    public string DocServiceCommandUrl
    {
        get
        {
            var url = GetUrlSetting(FilesUrlKeys.Command);
            if (string.IsNullOrEmpty(url))
            {
                url = GetDocServiceUrlInternal();
                if (!string.IsNullOrEmpty(url))
                {
                    url += "command";
                }
            }
            return url;
        }
    }

    public string DocServiceDocbuilderUrl
    {
        get
        {
            var url = GetUrlSetting(FilesUrlKeys.Docbuilder);
            if (string.IsNullOrEmpty(url))
            {
                url = GetDocServiceUrlInternal();
                if (!string.IsNullOrEmpty(url))
                {
                    url += "docbuilder";
                }
            }
            return url;
        }
    }

    public string DocServiceDocbuilderFromFileUrl
    {
        get
        {
            var url = DocServiceDocbuilderUrl;
            if (!string.IsNullOrEmpty(url))
            {
                url = url.TrimEnd('/') + "/from-file";
            }
            return url;
        }
    }

    public string DocServiceHealthcheckUrl
    {
        get
        {
            var url = GetUrlSetting(FilesUrlKeys.Healthcheck);
            if (string.IsNullOrEmpty(url))
            {
                url = GetDocServiceUrlInternal();
                if (!string.IsNullOrEmpty(url))
                {
                    url += "healthcheck";
                }
            }
            return url;
        }
    }

    public string DocServiceSignatureSecret
    {
        get
        {
            var result = GetSignatureSetting(SignatureSecretKey);

            if (string.IsNullOrWhiteSpace(result))
            {
                result = "";
            }

            return result;
        }
    }

    public string DocServiceSignatureHeader
    {
        get
        {
            var result = GetSignatureSetting(SignatureHeaderKey);

            if (string.IsNullOrWhiteSpace(result))
            {
                result = "Authorization";
            }

            return result;
        }
    }

    public string GetDocServicePortalUrl()
    {
        return GetUrlSetting(FilesUrlKeys.Portal);
    }

    public async Task SetDocServicePortalUrlAsync(string value)
    {
        value = (value ?? "").Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(value))
        {
            value = value.TrimEnd('/') + "/";
            if (!new Regex(@"(^https?:\/\/)", RegexOptions.CultureInvariant).IsMatch(value))
            {
                value = "http://" + value;
            }
        }

        await SetUrlSettingAsync(FilesUrlKeys.Portal, value);
    }

    private const string SignatureSecretKey = "secret:value";

    public async Task<string> GetDocServiceSignatureSecretAsync()
    {
        return await GetSignatureSettingAsync(SignatureSecretKey);
    }

    public async Task SetDocServiceSignatureSecretAsync(string value)
    {
        await SetSignatureSettingAsync(SignatureSecretKey, value);
    }

    private const string SignatureHeaderKey = "secret:header";

    public async Task<string> GetDocServiceSignatureHeaderAsync()
    {
        return await GetSignatureSettingAsync(SignatureHeaderKey);
    }

    public async Task SetDocServiceSignatureHeaderAsync(string value)
    {
        await SetSignatureSettingAsync(SignatureHeaderKey, value);
    }

    private const string SslVerificationKey = "sslverification";

    public async Task<bool> GetDocServiceSslVerificationAsync()
    {
        return await GetSslVerificationSettingAsync();
    }

    public async Task SetDocServiceSslVerificationAsync(bool value)
    {
        await SetSslVerificationSettingAsync(value);
    }

    /// <summary>
    /// Returns whether the commands of the portal (the license command among them) go to the editing service the
    /// deployment configures, not to one at an address the portal sets. See <see cref="IsDeploymentCommandService"/>.
    /// </summary>
    public async Task<bool> IsDefaultDocServiceCommandUrlAsync()
    {
        var chain = new List<(bool SetByPortal, bool SetByDeployment)>();
        foreach (var key in (FilesUrlKeys[])[FilesUrlKeys.Command, FilesUrlKeys.Internal, FilesUrlKeys.Public])
        {
            chain.Add((!await IsDefaultUrlSettingAsync(key.ToStringLowerFast()), !string.IsNullOrEmpty(GetDefaultUrlSetting(key))));
        }

        return IsDeploymentCommandService(chain);
    }

    /// <summary>
    /// Decides whether the command service is the one the deployment configures, from the addresses that lead to it in
    /// the order <see cref="DocServiceCommandUrl"/> takes them: the command address, the internal and the public one.
    /// The first address set, by the portal or by the deployment, is the one used; it is the deployment's unless the
    /// portal set it. With no address set at all there is no other service either.
    /// </summary>
    /// <param name="chain">Per address, in that order: whether the portal sets it and whether the deployment does.</param>
    public static bool IsDeploymentCommandService(IEnumerable<(bool SetByPortal, bool SetByDeployment)> chain)
    {
        foreach (var (setByPortal, setByDeployment) in chain)
        {
            if (setByPortal)
            {
                return false;
            }

            if (setByDeployment)
            {
                return true;
            }
        }

        return true;
    }

    public async Task<bool> IsDefaultAsync()
    {
        if (!await IsDefaultUrlSettingAsync(FilesUrlKeys.Public.ToStringLowerFast()))
        {
            return false;
        }

        if (!await IsDefaultUrlSettingAsync(FilesUrlKeys.Internal.ToStringLowerFast()))
        {
            return false;
        }

        if (!await IsDefaultUrlSettingAsync(FilesUrlKeys.Portal.ToStringLowerFast()))
        {
            return false;
        }

        if (!await IsDefaultSignatureSettingAsync(SignatureSecretKey))
        {
            return false;
        }

        if (!await IsDefaultSignatureSettingAsync(SignatureHeaderKey))
        {
            return false;
        }

        if (!await IsDefaultSslVerificationAsync())
        {
            return false;
        }

        return true;
    }

    public string FileDownloadUrlString => FileHandlerPath + "?" + Action + "=download&" + FileId + "={0}";

    public string GetFileDownloadUrl(object fileId)
    {
        return GetFileDownloadUrl(fileId, 0, string.Empty);
    }

    public string GetFileDownloadUrl(object fileId, int fileVersion, string convertToExtension)
    {
        return string.Format(FileDownloadUrlString, HttpUtility.UrlEncode(fileId.ToString()))
               + (fileVersion > 0 ? "&" + Version + "=" + fileVersion : string.Empty)
               + (string.IsNullOrEmpty(convertToExtension) ? string.Empty : "&" + OutType + "=" + convertToExtension);
    }

    public string FileWebViewerUrlString => $"{FileWebEditorUrlString}&{Action}=view";

    public string FileWebViewerExternalUrlString => FilesBaseAbsolutePath + EditorPage + "?" + FileUri + "={0}&" + FileTitle + "={1}&" + FolderUrl + "={2}";

    public string FileWebEditorUrlString => $"/{EditorPage}?{FileId}={{0}}";

    public string GetFileWebEditorUrl<T>(T fileId, int fileVersion = 0)
    {
        return string.Format(FileWebEditorUrlString, HttpUtility.UrlEncode(fileId.ToString()))
            + (fileVersion > 0 ? "&" + Version + "=" + fileVersion : string.Empty);
    }

    public string FileWebEditorExternalUrlString => FileHandlerPath + "?" + Action + "=create&" + FileUri + "={0}&" + FileTitle + "={1}";

    public string GetFileWebPreviewUrl(FileUtility fileUtility, string fileTitle, object fileId, int fileVersion = 0, bool external = false)
    {
        if (fileUtility.CanImageView(fileTitle) || fileUtility.CanMediaView(fileTitle))
        {
            return GetFileWebMediaViewUrl(fileId, external);
        }

        if (fileUtility.CanWebView(fileTitle))
        {
            if (fileUtility.ExtsMustConvert.Contains(FileUtility.GetFileExtension(fileTitle)))
            {
                return string.Format(FileWebViewerUrlString, HttpUtility.UrlEncode(fileId.ToString()));
            }

            return GetFileWebEditorUrl(fileId, fileVersion);
        }

        return GetFileDownloadUrl(fileId);
    }

    public string FileRedirectPreviewUrlString => FileHandlerPath + "?" + Action + "=redirect";

    public string FileThumbnailUrlString => FileHandlerPath + "?" + Action + "=thumb&" + FileId + "={0}";

    public string GetFileThumbnailUrl(object fileId, int fileVersion)
    {
        return string.Format(FileThumbnailUrlString, HttpUtility.UrlEncode(fileId.ToString()))
               + (fileVersion > 0 ? "&" + Version + "=" + fileVersion : string.Empty);
    }


    public async Task<string> GetInitiateUploadSessionUrlAsync(int tenantId, object folderId, object fileId, string fileName, long contentLength, bool encrypted, SecurityContext securityContext)
    {
        var queryString = string.Format("?initiate=true&{0}={1}&fileSize={2}&tid={3}&userid={4}&culture={5}&encrypted={6}",
                                        FileTitle,
                                        HttpUtility.UrlEncode(fileName),
                                        contentLength,
                                        tenantId,
                                        HttpUtility.UrlEncode(await _instanceCrypto.EncryptAsync(securityContext.CurrentAccount.ID.ToString())),
                                        CultureInfo.CurrentUICulture.Name,
                                        encrypted.ToString().ToLower());

        if (fileId != null)
        {
            queryString = queryString + "&" + FileId + "=" + HttpUtility.UrlEncode(fileId.ToString());
        }

        if (folderId != null)
        {
            queryString = queryString + "&" + FolderId + "=" + HttpUtility.UrlEncode(folderId.ToString());
        }

        return _commonLinkUtility.GetFullAbsolutePath(FileUploaderHandlerVirtualPath + queryString);
    }

    public string GetUploadChunkLocationUrl(string uploadId)
    {
        var queryString = "?uid=" + uploadId;
        return _commonLinkUtility.GetFullAbsolutePath(FileUploaderHandlerVirtualPath + queryString);
    }

    private string FileUploaderHandlerVirtualPath => "/ChunkedUploader.ashx";


    private int GetCurrentTenantId(bool defaultTenant = false)
    {
        return _coreBaseSettings.Standalone || defaultTenant ? Tenant.DefaultTenant : _tenantManager.GetCurrentTenantId();
    }

    // An address is asked many times for every file of a page (each list of extensions of FileUtility starts with one),
    // and every answer is a read of the settings cache with a decryption. An address read while a request is
    // served is kept for the request; a save made through this instance drops what it keeps.
    private readonly ConcurrentDictionary<(int Tenant, FilesUrlKeys Key), string> _urlSettingsOfScope = new();

    private string GetUrlSetting(FilesUrlKeys key, bool defaultTenant = false)
    {
        var tenant = GetCurrentTenantId(defaultTenant);

        if (_urlSettingsOfScope.TryGetValue((tenant, key), out var known))
        {
            return known;
        }

        var value = _coreSettings.GetSetting(GetSettingsKey(key.ToStringLowerFast()), tenant);

        if (string.IsNullOrEmpty(value))
        {
            value = GetDefaultUrlSetting(key);
        }

        // a scope without a request can run on after another process saved a new address, so it keeps nothing
        if (_httpContextAccessor?.HttpContext != null)
        {
            _urlSettingsOfScope[(tenant, key)] = value;
        }

        return value;
    }

    private async Task<string> GetUrlSettingAsync(FilesUrlKeys key)
    {
        var value = await _coreSettings.GetSettingAsync(GetSettingsKey(key.ToStringLowerFast()), GetCurrentTenantId());

        if (string.IsNullOrEmpty(value))
        {
            value = GetDefaultUrlSetting(key);
        }

        return value;
    }

    private async Task<bool> IsDefaultUrlSettingAsync(string key)
    {
        var value = await _coreSettings.GetSettingAsync(GetSettingsKey(key), GetCurrentTenantId());

        return string.IsNullOrEmpty(value);
    }

    private readonly ConcurrentDictionary<string, string> _urlSettings = new();

    private string GetDefaultUrlSetting(FilesUrlKeys key)
    {
        var confKey = $"files:docservice:url:{key.ToStringLowerFast()}";
        var value = _urlSettings.GetOrAdd(confKey, c => _configuration[c]);
        if (!string.IsNullOrEmpty(value))
        {
            value = value.TrimEnd('/') + "/";
        }
        return value;
    }

    private async Task SetUrlSettingAsync(FilesUrlKeys key, string value = null)
    {
        value = (value ?? "").Trim();
        if (string.IsNullOrEmpty(value))
        {
            value = null;
        }

        if (value != null)
        {
            var def = GetDefaultUrlSetting(key);
            if (def == value)
            {
                value = null;
            }
        }

        if (await GetUrlSettingAsync(key) != value)
        {
            await _coreSettings.SaveSettingAsync(GetSettingsKey(key.ToStringLowerFast()), value, GetCurrentTenantId());
        }

        _urlSettingsOfScope.Clear();
    }

    private string GetSignatureSetting(string key)
    {
        var value = _coreSettings.GetSetting(GetSettingsKey(key), GetCurrentTenantId());

        if (string.IsNullOrEmpty(value))
        {
            value = GetDefaultSignatureSetting(key);
        }

        return value;
    }

    private async Task<string> GetSignatureSettingAsync(string key)
    {
        var value = await _coreSettings.GetSettingAsync(GetSettingsKey(key), GetCurrentTenantId());

        if (string.IsNullOrEmpty(value))
        {
            value = GetDefaultSignatureSetting(key);
        }

        return value;
    }

    private async Task<bool> IsDefaultSignatureSettingAsync(string key)
    {
        var value = await _coreSettings.GetSettingAsync(GetSettingsKey(key), GetCurrentTenantId());

        return string.IsNullOrEmpty(value);
    }

    private string GetDefaultSignatureSetting(string key)
    {
        return _configuration[$"files:docservice:{key}"];
    }

    private async Task SetSignatureSettingAsync(string key, string value)
    {
        value = (value ?? "").Trim();
        if (string.IsNullOrEmpty(value))
        {
            value = null;
        }

        if (value != null)
        {
            var def = GetDefaultSignatureSetting(key);
            if (def == value)
            {
                value = null;
            }
        }

        if (await GetSignatureSettingAsync(key) != value)
        {
            await _coreSettings.SaveSettingAsync(GetSettingsKey(key), value, GetCurrentTenantId());
        }
    }

    private async Task<bool> GetSslVerificationSettingAsync()
    {
        var value = await _coreSettings.GetSettingAsync(GetSettingsKey(SslVerificationKey), GetCurrentTenantId());

        if (bool.TryParse(value, out var result))
        {
            return result;
        }

        return GetDefaultSslVerificationSetting();
    }

    private async Task<bool> IsDefaultSslVerificationAsync()
    {
        var value = await _coreSettings.GetSettingAsync(GetSettingsKey(SslVerificationKey), GetCurrentTenantId());

        return !bool.TryParse(value, out _);
    }

    private bool GetDefaultSslVerificationSetting()
    {
        var value = _configuration[$"files:docservice:{SslVerificationKey}"];

        return bool.TryParse(value, out var result) ? result : true;
    }

    private async Task SetSslVerificationSettingAsync(bool value)
    {
        var def = GetDefaultSslVerificationSetting();

        await _coreSettings.SaveSettingAsync(GetSettingsKey(SslVerificationKey), def == value ? null : value.ToString(), GetCurrentTenantId());
    }

    private string GetSettingsKey(string key)
    {
        return "DocKey_" + key;
    }

    private string GetFileWebMediaViewUrl(object fileId, bool external = false)
    {
        var id = HttpUtility.UrlEncode(fileId.ToString());

        if (external)
        {
            return FilesBaseAbsolutePath + $"share/preview/{id}";
        }

        return FilesBaseAbsolutePath + $"media/view/{id}";
    }

    public static string AddQueryString(string uri, Dictionary<string, string> queryString)
    {
        var uriToBeAppended = uri;
        var anchorText = string.Empty;

        var anchorIndex = uri.IndexOf('#');
        if (anchorIndex != -1)
        {
            anchorText = uriToBeAppended.Substring(anchorIndex);
            uriToBeAppended = uriToBeAppended.Substring(0, anchorIndex);
        }

        var hasQuery = uriToBeAppended.Contains('?');

        var sb = new StringBuilder();
        sb.Append(uriToBeAppended);
        foreach (var parameter in queryString)
        {
            if (parameter.Value == null)
            {
                continue;
            }

            sb.Append(hasQuery ? '&' : '?');
            sb.Append(HttpUtility.UrlEncode(parameter.Key));
            sb.Append('=');
            sb.Append(HttpUtility.UrlEncode(parameter.Value));
            hasQuery = true;
        }

        sb.Append(anchorText);
        return sb.ToString();
    }
}


[EnumExtensions]
internal enum FilesUrlKeys
{
    Public,
    Api,
    Internal,
    Portal,
    Preload,
    Converter,
    Command,
    Docbuilder,
    Healthcheck,
    Storage
}
