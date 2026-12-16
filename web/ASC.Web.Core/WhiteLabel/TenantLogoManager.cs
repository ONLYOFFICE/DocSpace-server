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

using ASC.Web.Core.Files;

namespace ASC.Web.Core.WhiteLabel;

[Scope]
public class TenantLogoManager(
    TenantWhiteLabelSettingsHelper tenantWhiteLabelSettingsHelper,
    SettingsManager settingsManager,
    TenantInfoSettingsHelper tenantInfoSettingsHelper,
    TenantManager tenantManager,
    AuthContext authContext,
    IConfiguration configuration,
    IFusionCache hybridCache,
    CommonLinkUtility commonLinkUtility,
    IHttpClientFactory clientFactory,
    ILogger<TenantLogoManager> logger)
{
    // A logo is a few kilobytes: a fetch that takes longer than this is not going to succeed, and the
    // report waiting for it holds its queue.
    private static readonly TimeSpan _defaultLogoFetchTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _defaultLogoFailureDuration = TimeSpan.FromMinutes(5);

    // Bound from the configuration once for the scope: binding the list walks the configuration providers, and a
    // request asks more than once (the editor configuration takes three logos). An int, so that a reader running
    // next to the first one never sees a half-written answer: 0 is not asked yet, 1 enabled, 2 hidden.
    private int _whiteLabelEnabled;

    public bool WhiteLabelEnabled
    {
        get
        {
            var known = _whiteLabelEnabled;
            if (known != 0)
            {
                return known == 1;
            }

            var hideSettings = configuration.GetSection("web:hide-settings").Get<string[]>() ?? [];
            var enabled = !hideSettings.Contains("WhiteLabel", StringComparer.CurrentCultureIgnoreCase);
            _whiteLabelEnabled = enabled ? 1 : 2;

            return enabled;
        }
    }

    public async Task<string> GetFaviconAsync(bool timeParam, bool dark)
    {
        string faviconPath;
        var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();
        if (WhiteLabelEnabled)
        {
            faviconPath = await tenantWhiteLabelSettingsHelper.GetAbsoluteLogoPathAsync(tenantWhiteLabelSettings, WhiteLabelLogoType.Favicon, dark);
            if (timeParam)
            {
                var now = DateTime.Now;
                faviconPath = $"{faviconPath}?t={now.Ticks}";
            }
        }
        else
        {
            faviconPath = await tenantWhiteLabelSettingsHelper.GetAbsoluteDefaultLogoPathAsync(WhiteLabelLogoType.Favicon, dark);
        }

        return faviconPath;
    }

    public async Task<string> GetTopLogoAsync(bool dark)//LogoLightSmall
    {
        var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();

        if (WhiteLabelEnabled)
        {
            return await tenantWhiteLabelSettingsHelper.GetAbsoluteLogoPathAsync(tenantWhiteLabelSettings, WhiteLabelLogoType.LightSmall, dark);
        }
        return await tenantWhiteLabelSettingsHelper.GetAbsoluteDefaultLogoPathAsync(WhiteLabelLogoType.LightSmall, dark);
    }

    /// <summary>
    /// Returns the portal top logo (LogoLightSmall) as an absolute URL.
    /// </summary>
    public async Task<string> GetTopLogoAbsoluteUrlAsync(bool dark = false)
    {
        var logoPath = await GetTopLogoAsync(dark);
        return commonLinkUtility.GetFullAbsolutePath(logoPath.Split('?')[0]);
    }

    /// <summary>
    /// Whether the portal top logo (LogoLightSmall) is the built-in one rather than an uploaded
    /// white-label logo. The two are authored at different proportions, so consumers that lay the
    /// logo out into a box of their own have to tell them apart.
    /// </summary>
    public async Task<bool> IsDefaultTopLogoAsync()
    {
        if (!WhiteLabelEnabled)
        {
            return true;
        }

        var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();

        return tenantWhiteLabelSettings.GetIsDefault(WhiteLabelLogoType.LightSmall);
    }

    /// <summary>
    /// Returns the portal top logo (LogoLightSmall) as a self-contained base64 data URI
    /// (e.g. "data:image/svg+xml;base64,..."), for consumers that must embed the image rather than
    /// reference it by URL. The default logo is the same for every portal, so it is cached under a
    /// key carrying the version of the file it was built from.
    /// </summary>
    public async Task<string> GetTopLogoDataUriAsync(bool dark = false)
    {
        const WhiteLabelLogoType logoType = WhiteLabelLogoType.LightSmall;

        if (WhiteLabelEnabled)
        {
            var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();

            if (!tenantWhiteLabelSettings.GetIsDefault(logoType))
            {
                var logo = await tenantWhiteLabelSettingsHelper.GetWhitelabelLogoData(tenantWhiteLabelSettings, logoType);
                var data = await ReadStreamToByteArrayAsync(logo);
                if (data != null)
                {
                    return ToDataUri(data, tenantWhiteLabelSettings.GetExt(logoType, dark));
                }
            }
        }

        return await GetDefaultTopLogoDataUriAsync(dark);
    }

    // The default (or partner) logo is portal-independent, so it is fetched once and cached for all
    // of them. The key is the source path itself, which carries everything the bytes depend on: the
    // version query (the build number, or the ETag of a partner logo), the theme and the regional
    // variant of the file (web:logo:custom-cultures). Replacing the file changes that path, so the
    // new logo is picked up at once and the entry built from the old one simply ages out - keyed by
    // the theme alone, a replacement stayed invisible until the entry expired.
    private async Task<string> GetDefaultTopLogoDataUriAsync(bool dark)
    {
        try
        {
            var logoPath = await tenantWhiteLabelSettingsHelper.GetAbsoluteDefaultLogoPathAsync(WhiteLabelLogoType.LightSmall, dark);

            var queryIndex = logoPath.IndexOf('?');
            var ext = Path.GetExtension(queryIndex < 0 ? logoPath : logoPath[..queryIndex]).TrimStart('.');

            var cacheKey = $"toplogodatauri_default_{logoPath}";

            // The query carries the version of the file - the build number for the built-in logo,
            // the ETag for a partner one - and is what makes the caches in front of the storage
            // re-read a replaced file, so the request is made with it rather than without.
            var logoUrl = commonLinkUtility.GetFullAbsolutePath(logoPath);

            // The factory runs once for the reports that ask at the same time. The logo is fetched
            // from the portal's own address, which a server behind NAT without hairpinning, in a
            // closed network or with a name its own DNS does not know cannot reach. Such a fetch
            // fails slowly - up to the timeout - and would fail the same way for the next report, so
            // the failure is remembered too, as an empty entry, briefly enough for a fixed network
            // to be noticed soon; the caller falls back to the logo URL meanwhile.
            var dataUri = await hybridCache.GetOrSetAsync<string>(cacheKey, async (ctx, token) =>
            {
                try
                {
#pragma warning disable CA2000
                    var httpClient = clientFactory.CreateClient();
#pragma warning restore CA2000
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    cts.CancelAfter(_defaultLogoFetchTimeout);
                    var data = await httpClient.GetByteArrayAsync(logoUrl, cts.Token);

                    var result = ToDataUri(data, ext);
                    if (result is not null)
                    {
                        return result;
                    }
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    logger.ErrorWithException(ex);
                }

                ctx.Options.Duration = _defaultLogoFailureDuration;
                return string.Empty;
            }, TimeSpan.FromDays(1));

            return string.IsNullOrEmpty(dataUri) ? null : dataUri;
        }
        catch (Exception ex)
        {
            logger.ErrorWithException(ex);
            return null;
        }
    }

    private static string ToDataUri(byte[] data, string ext)
    {
        if (data is not { Length: > 0 })
        {
            return null;
        }

        var mime = (ext ?? string.Empty).ToLowerInvariant() switch
        {
            "svg" => "image/svg+xml",
            "jpg" or "jpeg" => "image/jpeg",
            "ico" => "image/x-icon",
            "gif" => "image/gif",
            _ => "image/png"
        };

        return $"data:{mime};base64,{Convert.ToBase64String(data)}";
    }

    public async Task<string> GetLogoDarkAsync(bool dark)
    {
        if (WhiteLabelEnabled)
        {
            var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();
            return await tenantWhiteLabelSettingsHelper.GetAbsoluteLogoPathAsync(tenantWhiteLabelSettings, WhiteLabelLogoType.Notification, dark);
        }

        /*** simple scheme ***/
        return await tenantInfoSettingsHelper.GetAbsoluteCompanyLogoPathAsync(await settingsManager.LoadAsync<TenantInfoSettings>());
        /***/
    }

    public async Task<string> GetLogoDocsEditorAsync(FileType fileType, bool dark)
    {
        var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();

        var logoType = WhiteLabelLogoTypeHelper.GetEditorLogoType(fileType, false);

        if (WhiteLabelEnabled)
        {
            return await tenantWhiteLabelSettingsHelper.GetAbsoluteLogoPathAsync(tenantWhiteLabelSettings, logoType, dark);
        }
        return await tenantWhiteLabelSettingsHelper.GetAbsoluteDefaultLogoPathAsync(logoType, dark);
    }

    public async Task<string> GetLogoDocsEditorEmbedAsync(FileType fileType, bool dark)
    {
        var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();

        var logoType = WhiteLabelLogoTypeHelper.GetEditorLogoType(fileType, true);

        if (WhiteLabelEnabled)
        {
            return await tenantWhiteLabelSettingsHelper.GetAbsoluteLogoPathAsync(tenantWhiteLabelSettings, logoType, dark);
        }
        return await tenantWhiteLabelSettingsHelper.GetAbsoluteDefaultLogoPathAsync(logoType, dark);
    }


    public async Task<string> GetLogoTextAsync()
    {
        if (WhiteLabelEnabled)
        {
            var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();

            return await tenantWhiteLabelSettings.GetLogoTextAsync(settingsManager);
        }
        return TenantWhiteLabelSettings.DefaultLogoText;
    }

    public async Task<bool> IsDefaultLogoSettingsAsync()
    {
        if (WhiteLabelEnabled)
        {
            var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();

            return await tenantWhiteLabelSettings.GetIsDefault(settingsManager);
        }
        return true;
    }

    public bool IsRetina(HttpRequest request)
    {
        var cookie = request?.Cookies["is_retina"];
        if (cookie != null && !string.IsNullOrEmpty(cookie) && bool.TryParse(cookie, out var result))
        {
            return result;
        }
        return !authContext.IsAuthenticated;
    }

    private async Task<bool> GetWhiteLabelPaidAsync()
    {
        return (await tenantManager.GetCurrentTenantQuotaAsync()).Customization;
    }

    public async Task<bool> GetEnableWhitelabelAsync()
    {
        return WhiteLabelEnabled && await GetWhiteLabelPaidAsync();
    }

    public async Task DemandWhiteLabelPermissionAsync()
    {
        if (!await GetEnableWhitelabelAsync())
        {
            throw new BillingException(Resource.ErrorNotAllowedOption);
        }
    }

    /// <summary>
    /// Get logo stream or null in case of default logo
    /// </summary>
    private async Task<Stream> GetWhitelabelMailLogoAsync()
    {
        if (WhiteLabelEnabled)
        {
            var tenantWhiteLabelSettings = await settingsManager.LoadAsync<TenantWhiteLabelSettings>();
            return await tenantWhiteLabelSettingsHelper.GetWhitelabelLogoData(tenantWhiteLabelSettings, WhiteLabelLogoType.Notification);
        }

        /*** simple scheme ***/
        return await tenantInfoSettingsHelper.GetStorageLogoData(await settingsManager.LoadAsync<TenantInfoSettings>());
        /***/
    }

    public async Task<NotifyMessageAttachment> GetMailLogoAsAttachmentAsync(CultureInfo cultureInfo)
    {
        var culture = cultureInfo.Name;

        var logoData = await GetMailLogoDataFromCacheAsync(culture);

        if (logoData == null)
        {
            var logoStream = await GetWhitelabelMailLogoAsync();
            logoData = await ReadStreamToByteArrayAsync(logoStream) ?? await GetDefaultMailLogoAsync(culture);

            if (logoData != null)
            {
                await InsertMailLogoDataToCacheAsync(logoData, culture);
            }
        }

        if (logoData != null)
        {
            var attachment = new NotifyMessageAttachment
            {
                FileName = "logo.png",
                Content = logoData,
                ContentId = MimeUtils.GenerateMessageId()
            };

            return attachment;
        }

        return null;
    }

    public async Task RemoveMailLogoDataFromCacheAsync()
    {
        var customCultures = GetLogoCustomCultures();

        foreach (var customCulture in customCultures)
        {
            await hybridCache.RemoveAsync(GetCacheKey(customCulture));
        }

        await hybridCache.RemoveAsync(GetCacheKey(string.Empty));
    }


    private async Task<byte[]> GetMailLogoDataFromCacheAsync(string culture)
    {
        return await hybridCache.GetOrDefaultAsync<byte[]>(GetCacheKey(culture));
    }

    private async Task InsertMailLogoDataToCacheAsync(byte[] data, string culture)
    {
        await hybridCache.SetAsync(GetCacheKey(culture), data, TimeSpan.FromDays(1));
    }

    private string GetCacheKey(string culture)
    {
        var tenantId = tenantManager.GetCurrentTenantId();
        var regionalPath = GetLogoRegionalPath(culture);
        return $"letterlogodata{tenantId}{regionalPath}";
    }

    private static async Task<byte[]> ReadStreamToByteArrayAsync(Stream inputStream)
    {
        if (inputStream == null)
        {
            return null;
        }

        await using (inputStream)
        {
            using var memoryStream = new MemoryStream();
            await inputStream.CopyToAsync(memoryStream);
            return memoryStream.ToArray();
        }
    }

    private async Task<byte[]> GetDefaultMailLogoAsync(string culture)
    {
        var regionalPath = GetLogoRegionalPath(culture);
        var myAssembly = Assembly.GetExecutingAssembly();
        await using var stream = myAssembly.GetManifestResourceStream($"ASC.Web.Core.PublicResources.logo{regionalPath}.png");
        if (stream != null)
        {
            using var memoryStream = new MemoryStream();
            await stream.CopyToAsync(memoryStream);
            return memoryStream.ToArray();
        }

        return null;
    }

    private string[] GetLogoCustomCultures()
    {
        return configuration.GetSection("web:logo:custom-cultures").Get<string[]>() ?? [];
    }

    private string GetLogoRegionalPath(string culture)
    {
        var customCultures = GetLogoCustomCultures();

        return customCultures.Contains(culture, StringComparer.InvariantCultureIgnoreCase)
            ? culture.ToLower()
            : string.Empty;
    }
}
