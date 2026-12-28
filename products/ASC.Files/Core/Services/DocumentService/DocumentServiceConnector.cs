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

using Microsoft.Net.Http.Headers;

namespace ASC.Web.Files.Services.DocumentService;

[Scope]
public class DocumentServiceConnector(ILogger<DocumentServiceConnector> logger,
    FilesLinkUtility filesLinkUtility,
    FileUtility fileUtility,
    PathProvider pathProvider,
    GlobalStore globalStore,
    BaseCommonLinkUtility baseCommonLinkUtility,
    TenantManager tenantManager,
    TenantExtra tenantExtra,
    CoreSettings coreSettings,
    IHttpClientFactory clientFactory)
{
    public static string GenerateRevisionId(string expectedKey)
    {
        return ASC.Files.Core.Helpers.DocumentService.GenerateRevisionId(expectedKey);
    }

    public async Task<(int ResultPercent, string ConvertedDocumentUri, string convertedFileType)> GetConvertedUriAsync(string documentUri,
                                      string fromExtension,
                                      string toExtension,
                                      string documentRevisionId,
                                      string password,
                                      string region,
                                      ThumbnailData thumbnail,
                                      SpreadsheetLayout spreadsheetLayout,
                                      Options options,
                                      bool isAsync,
                                      bool toForm)
    {
        logger.DebugDocServiceConvert(fromExtension, toExtension, documentUri, filesLinkUtility.DocServiceConverterUrl);
        try
        {
            return await ASC.Files.Core.Helpers.DocumentService.GetConvertedUriAsync(
                filesLinkUtility.DocServiceConverterUrl,
                documentUri,
                fromExtension,
                toExtension,
                GenerateRevisionId(documentRevisionId),
                password,
                region,
                thumbnail,
                spreadsheetLayout,
                options,
                isAsync,
                filesLinkUtility.DocServiceSignatureSecret,
                filesLinkUtility.DocServiceSignatureHeader,
                await filesLinkUtility.GetDocServiceSslVerificationAsync(),
                clientFactory,
                toForm);
        }
        catch (Exception ex)
        {
            // CustomizeError gives a plain Exception, a 500 on every route that converts (save as PDF, copy as another
            // format, saving an edited third-party file). The failures the source or the request cause become a 400, as in
            // GetConvertedFileAsync; the rest are failures of the document service, a 502. The 502 carries a fixed text
            // with the error code of the service at most: the message of the cause can name an internal address. The
            // cause stays inside: background callers read its error code (a password, a failed conversion).
            var error = CustomizeError(ex);
            if (ex is DocumentServiceException documentServiceException && GetCallerError(documentServiceException.Code) is not null)
            {
                throw new ArgumentException(error.Message, ex);
            }

            throw new CustomHttpException(HttpStatusCode.BadGateway, GetUpstreamError(ex), ex);
        }
    }

    public async Task<bool> CommandAsync(CommandMethod method,
                               string docKeyForTrack,
                               object fileId = null,
                               string callbackUrl = null,
                               List<string> users = null,
                               MetaData meta = null)
    {
        logger.DebugDocServiceCommand(method.ToStringFast(), fileId.ToString(), docKeyForTrack, callbackUrl, users != null ? string.Join(", ", users) : "null", JsonSerializer.Serialize(meta));

        try
        {
            var commandResponse = await CommandRequestAsync(
                filesLinkUtility.DocServiceCommandUrl,
                method,
                GenerateRevisionId(docKeyForTrack),
                callbackUrl,
                users,
                meta,
                filesLinkUtility.DocServiceSignatureSecret,
                filesLinkUtility.DocServiceSignatureHeader,
                await filesLinkUtility.GetDocServiceSslVerificationAsync(),
                clientFactory);

            if (commandResponse.Error == ErrorTypes.NoError)
            {
                return true;
            }

            if (commandResponse.Error == ErrorTypes.DocumentIdError)
            {
                logger.InfoDocServiceCommandResponse(commandResponse.Error, commandResponse.ErrorString);
            }
            else
            {
                logger.ErrorDocServiceCommandResponse(commandResponse.Error, commandResponse.ErrorString);
            }
        }
        catch (Exception e)
        {
            logger.ErrorDocServiceCommandError(e);
        }

        return false;
    }

    public async Task<(string BuilderKey, Dictionary<string, string> Urls)> DocbuilderRequestAsync(string requestKey,
                                           string inputScript,
                                           bool isAsync,
                                           CancellationToken cancellationToken = default)
    {
        string scriptUrl = null;
        if (!string.IsNullOrEmpty(inputScript))
        {
            if (System.IO.File.Exists(inputScript))
            {
                await using var stream = System.IO.File.OpenRead(inputScript);
                scriptUrl = await pathProvider.GetTempUrlAsync(stream, ".docbuilder");
            }
            else
            {
                using var stream = new MemoryStream();
                await using var writer = new StreamWriter(stream);
                await writer.WriteAsync(inputScript);
                await writer.FlushAsync();
                stream.Position = 0;
                scriptUrl = await pathProvider.GetTempUrlAsync(stream, ".docbuilder");
            }
            scriptUrl = ReplaceCommunityAddress(scriptUrl);
            requestKey = scriptUrl;
        }

        logger.DebugDocServiceBuilderRequestKey(requestKey, isAsync);
        try
        {
            return await ASC.Files.Core.Helpers.DocumentService.DocbuilderRequestAsync(
                filesLinkUtility.DocServiceDocbuilderUrl,
                GenerateRevisionId(requestKey),
                scriptUrl,
                isAsync,
                filesLinkUtility.DocServiceSignatureSecret,
                filesLinkUtility.DocServiceSignatureHeader,
                await filesLinkUtility.GetDocServiceSslVerificationAsync(),
                clientFactory,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller gave the request up: that is not an error of the document server. A request that timed
            // out is cancelled too, but not by this token, and is reported as the error below.
            throw;
        }
        catch (Exception ex)
        {
            throw CustomizeError(ex);
        }
    }

    /// <summary>
    /// Converts a file the portal already holds by uploading its content to the document service, instead of handing
    /// over an address for it to fetch. The conversion parameters travel as the document service defines them, and the
    /// answer is the converted document itself.
    /// </summary>
    public async Task<Stream> GetConvertedFileAsync(Stream file,
                                      string fileName,
                                      ConvertFromFileBody body)
    {
        var converterUrl = filesLinkUtility.DocServiceConverterFromFileUrl;
        var signatureSecret = filesLinkUtility.DocServiceSignatureSecret;
        var sslVerification = await filesLinkUtility.GetDocServiceSslVerificationAsync();

        logger.DebugDocServiceConvertFromFile(body.FileType, body.OutputType, fileName, converterUrl);
        try
        {
            return await ASC.Files.Core.Helpers.DocumentService.GetConvertedFileAsync(
                converterUrl,
                file,
                fileName,
                body,
                signatureSecret,
                sslVerification,
                clientFactory);
        }
        catch (DocumentServiceException ex) when (GetCallerError(ex.Code) is { } error)
        {
            throw new ArgumentException(error, ex);
        }
        catch (Exception ex)
        {
            // error -3 is generic: a damaged source cannot be told from a failure of the service
            logger.ErrorDocServiceError(ex);
            var error = GetUpstreamError(ex);
            if (ex is DocumentServiceException { Code: DocumentServiceException.ErrorCode.Convert })
            {
                error += ". The file may be damaged or its content may not match its extension";
            }

            throw new CustomHttpException(HttpStatusCode.BadGateway, error, ex);
        }
    }

    /// <summary>
    /// The conversion failures caused by the source or the request rather than by the document service, worded for
    /// the caller; any other code answers null.
    /// </summary>
    private static string GetCallerError(DocumentServiceException.ErrorCode code)
    {
        return code switch
        {
            DocumentServiceException.ErrorCode.ConvertPassword => "The document is protected with a password, and the password is missing or wrong",
            DocumentServiceException.ErrorCode.OutputType => "The document service cannot convert this file to the requested format",
            DocumentServiceException.ErrorCode.SizeLimit => "The file is too large for the document service to convert",
            _ => null
        };
    }

    /// <summary>
    /// Runs a document builder script by uploading it to the document service, instead of publishing it to the portal
    /// temporary storage and handing over an address for it to fetch.
    /// </summary>
    public async Task<(string BuilderKey, Dictionary<string, string> Urls)> DocbuilderRequestFromFileAsync(Stream script,
                                           string scriptFileName,
                                           BuilderFromFileBody body)
    {
        logger.DebugDocServiceBuilderRequestKey(body.Key, body.Async);
        try
        {
            return await ASC.Files.Core.Helpers.DocumentService.DocbuilderRequestFromFileAsync(
                filesLinkUtility.DocServiceDocbuilderFromFileUrl,
                script,
                scriptFileName,
                body,
                filesLinkUtility.DocServiceSignatureSecret,
                await filesLinkUtility.GetDocServiceSslVerificationAsync(),
                clientFactory);
        }
        catch (Exception ex)
        {
            throw CustomizeError(ex);
        }
    }

    public async Task<string> GetVersionAsync()
    {
        return (await GetVersionsAsync()).Version;
    }

    public async Task<DocServiceVersions> GetVersionsAsync()
    {
        logger.DebugDocServiceRequestVersion();
        try
        {
            var commandResponse = await CommandRequestAsync(
                filesLinkUtility.DocServiceCommandUrl,
                CommandMethod.Version,
                null,
                null,
                null,
                null,
                filesLinkUtility.DocServiceSignatureSecret,
                filesLinkUtility.DocServiceSignatureHeader,
                await filesLinkUtility.GetDocServiceSslVerificationAsync(),
                clientFactory);

            var version = commandResponse.Version;
            if (string.IsNullOrEmpty(version))
            {
                version = "0";
            }

            if (commandResponse.Error == ErrorTypes.NoError)
            {
                var aiToolsVersion = string.IsNullOrEmpty(commandResponse.AiToolsVersion) ? null : commandResponse.AiToolsVersion;
                return new DocServiceVersions(version, aiToolsVersion);
            }

            logger.ErrorDocServiceCommandResponse(commandResponse.Error, commandResponse.ErrorString);
        }
        catch (Exception e)
        {
            logger.ErrorDocServiceCommandError(e);
        }

        return new DocServiceVersions("4.1.5.1", null);
    }

    public async Task CheckDocServiceUrlAsync()
    {
        if (!string.IsNullOrEmpty(filesLinkUtility.DocServiceApiUrl))
        {
            try
            {
                var requestUri = Uri.IsWellFormedUriString(filesLinkUtility.DocServiceApiUrl, UriKind.Absolute)
                    ? filesLinkUtility.DocServiceApiUrl
                    : baseCommonLinkUtility.GetFullAbsolutePath(filesLinkUtility.DocServiceApiUrl);

                using var request = new HttpRequestMessage(HttpMethod.Head, requestUri);

                using var httpClient = await filesLinkUtility.GetDocServiceSslVerificationAsync()
                    ? clientFactory.CreateClient()
                    : clientFactory.CreateClient(CustomSslVerificationClient);

                using var response = await httpClient.SendAsync(request);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    throw new Exception("Api url is not available");
                }
            }
            catch (Exception ex)
            {
                logger.ErrorDocumentDocServiceCheckError(ex);

                throw new Exception("Api url: " + ex.Message);
            }
        }

        var docServiceHealthcheckUrl = filesLinkUtility.DocServiceHealthcheckUrl;
        if (!string.IsNullOrEmpty(docServiceHealthcheckUrl))
        {
            try
            {
                if (!await HealthcheckRequestAsync(docServiceHealthcheckUrl, clientFactory))
                {
                    throw new Exception("bad status");
                }
            }
            catch (Exception ex)
            {
                logger.ErrorDocServiceHealthcheck(ex);

                throw new Exception("Healthcheck url: " + ex.Message);
            }
        }

        if (!string.IsNullOrEmpty(filesLinkUtility.DocServiceConverterUrl))
        {
            string convertedFileUri;
            try
            {
                const string fileExtension = ".docx";
                var toExtension = fileUtility.GetInternalExtension(fileExtension);
                var url = pathProvider.GetEmptyFileUrl(fileExtension);

                var fileUri = ReplaceCommunityAddress(url);

                var key = GenerateRevisionId(Guid.NewGuid().ToString());

                var uriTuple = await ASC.Files.Core.Helpers.DocumentService.GetConvertedUriAsync(
                    filesLinkUtility.DocServiceConverterUrl,
                    fileUri,
                    fileExtension,
                    toExtension,
                    key,
                    null,
                    null,
                    null,
                    null,
                    null,
                    false,
                    filesLinkUtility.DocServiceSignatureSecret,
                    filesLinkUtility.DocServiceSignatureHeader,
                    await filesLinkUtility.GetDocServiceSslVerificationAsync(),
                    clientFactory,
                    false);

                convertedFileUri = uriTuple.ConvertedDocumentUri;
            }
            catch (Exception ex)
            {
                logger.ErrorConverterDocServiceCheckError(ex);

                throw new Exception("Converter url: " + ex.Message);
            }

            try
            {
                using var request1 = new HttpRequestMessage(HttpMethod.Get, convertedFileUri);
#pragma warning disable CA2000
                var httpClient = clientFactory.CreateClient();
#pragma warning restore CA2000
                using var response = await httpClient.SendAsync(request1);

                if (response.StatusCode != HttpStatusCode.OK)
                {
                    throw new Exception("Converted url is not available");
                }
            }
            catch (Exception ex)
            {
                logger.ErrorDocumentDocServiceCheckError(ex);

                throw new Exception("Document server: " + ex.Message);
            }
        }

        if (!string.IsNullOrEmpty(filesLinkUtility.DocServiceCommandUrl))
        {
            try
            {
                var key = GenerateRevisionId(Guid.NewGuid().ToString());

                await CommandRequestAsync(
                    filesLinkUtility.DocServiceCommandUrl,
                    CommandMethod.Version,
                    key,
                    null,
                    null,
                    null,
                    filesLinkUtility.DocServiceSignatureSecret,
                    filesLinkUtility.DocServiceSignatureHeader,
                    await filesLinkUtility.GetDocServiceSslVerificationAsync(),
                    clientFactory);
            }
            catch (Exception ex)
            {
                logger.ErrorCommandDocServiceCheckError(ex);

                throw new Exception("Command url: " + ex.Message);
            }
        }

        if (!string.IsNullOrEmpty(filesLinkUtility.DocServiceDocbuilderUrl))
        {
            try
            {
                var storeTemplate = await globalStore.GetStoreTemplateAsync();
                var scriptUri = await storeTemplate.GetUriAsync("", "test.docbuilder");
                var scriptUrl = baseCommonLinkUtility.GetFullAbsolutePath(scriptUri.ToString());
                scriptUrl = ReplaceCommunityAddress(scriptUrl);

                await ASC.Files.Core.Helpers.DocumentService.DocbuilderRequestAsync(
                    filesLinkUtility.DocServiceDocbuilderUrl,
                    null,
                    scriptUrl,
                    false,
                    filesLinkUtility.DocServiceSignatureSecret,
                    filesLinkUtility.DocServiceSignatureHeader,
                    await filesLinkUtility.GetDocServiceSslVerificationAsync(),
                    clientFactory);
            }
            catch (Exception ex)
            {
                logger.ErrorDocServiceCheck(ex);

                throw new Exception("Docbuilder url: " + ex.Message);
            }
        }
    }

    public string ReplaceCommunityAddress(string url)
    {
        var docServicePortalUrl = filesLinkUtility.GetDocServicePortalUrl();

        if (string.IsNullOrEmpty(url))
        {
            return url;
        }

        if (string.IsNullOrEmpty(docServicePortalUrl))
        {
            var tenant = tenantManager.GetCurrentTenant();
            if (!tenantExtra.Saas
                || string.IsNullOrEmpty(tenant.MappedDomain)
                || !url.StartsWith("https://" + tenant.MappedDomain))
            {
                return url;
            }

            docServicePortalUrl = "https://" + tenant.GetTenantDomain(coreSettings, false);
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var absoluteUri))
        {
            return url;
        }

        var uri = new UriBuilder(absoluteUri);
        if (new UriBuilder(baseCommonLinkUtility.ServerRootPath).Host != uri.Host)
        {
            return url;
        }

        var query = HttpUtility.ParseQueryString(uri.Query);
        query[HeaderNames.Origin.ToLower()] = uri.Scheme + Uri.SchemeDelimiter + uri.Host + ":" + uri.Port;
        uri.Query = query.ToString();

        var communityUrl = new UriBuilder(docServicePortalUrl);
        uri.Scheme = communityUrl.Scheme;
        uri.Host = communityUrl.Host;
        uri.Port = communityUrl.Port;

        return uri.ToString();
    }

    public string ReplaceDocumentAddress(string url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return url;
        }

        var publicUrl = filesLinkUtility.GetDocServiceUrl();
        var externalUri = baseCommonLinkUtility.GetFullAbsolutePath(publicUrl);
        var internalUri = baseCommonLinkUtility.GetFullAbsolutePath(filesLinkUtility.GetDocServiceUrlInternal());

        // A public address given as a path puts the service under the address of the portal, whichever one the
        // editor was opened by. The service names its files by that address, and the portal may build its own
        // links from another one it keeps, so a file is recognized by the path as well.
        return ReplaceDocumentAddress(url, externalUri, publicUrl, internalUri, filesLinkUtility.GetDocServiceUrlInternal());
    }

    /// <summary>
    /// <paramref name="url"/> with the public address of the editing service replaced by the internal one: when it
    /// starts with <paramref name="externalUri"/>, or, for a service kept under the portal's own address
    /// (<paramref name="publicUrl"/>, the public address as it is set, is a path other than "/" and not an http address), when
    /// its path starts with that path on any host and the internal address <paramref name="internalUrl"/> is an
    /// http address of its own. A url that starts with the internal address already, and any other one, is returned
    /// as it is.
    /// </summary>
    internal static string ReplaceDocumentAddress(string url, string externalUri, string publicUrl, string internalUri, string internalUrl)
    {
        var uri = new UriBuilder(url).ToString();
        if (uri.StartsWith(new UriBuilder(internalUri).ToString(), true, CultureInfo.InvariantCulture))
        {
            return url;
        }

        var external = new UriBuilder(externalUri).ToString();
        if (uri.StartsWith(external, true, CultureInfo.InvariantCulture))
        {
            return uri.Replace(external, internalUrl);
        }

        // a path is told from an address by its text: an absolute path parses as a file address on some systems
        var prefix = string.IsNullOrEmpty(publicUrl) || IsHttpAddress(publicUrl) ? null : "/" + publicUrl.Trim('/') + "/";
        if (prefix is { Length: > 2 } && IsHttpAddress(internalUrl) && IsHttpAddress(url) &&
            Uri.TryCreate(url, UriKind.Absolute, out var address) &&
            address.PathAndQuery.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return internalUrl.TrimEnd('/') + "/" + address.PathAndQuery[prefix.Length..];
        }

        return url;

        static bool IsHttpAddress(string value)
        {
            return value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// The text of a 502 for a failure of the document service: the fixed message and, for an answer of the service,
    /// its error code. The message of the cause stays out: a failed connection names the internal address of the
    /// service, and the service's own message can name the address of the source.
    /// </summary>
    internal static string GetUpstreamError(Exception ex)
    {
        var error = FilesCommonResource.ErrorMessage_DocServiceException;
        if (ex is DocumentServiceException documentServiceException)
        {
            error += string.Create(CultureInfo.InvariantCulture, $" (error {(int)documentServiceException.Code})");
        }

        return error;
    }

    private Exception CustomizeError(Exception ex)
    {
        var error = FilesCommonResource.ErrorMessage_DocServiceException;
        if (ex is DocumentServiceException documentServiceException)
        {
            error += $" ({ex.Message}, error {(int)documentServiceException.Code})";
        }
        else if (!string.IsNullOrEmpty(ex.Message))
        {
            error += $" ({ex.Message})";
        }

        logger.ErrorDocServiceError(ex);

        return new Exception(error, ex);
    }
}

/// <summary>
/// The versions reported by the ONLYOFFICE Docs "version" command.
/// </summary>
/// <param name="Version">The ONLYOFFICE Docs version.</param>
/// <param name="AiToolsVersion">The AI tools version, null when the AI tools are disabled or the editors do not report it.</param>
public record DocServiceVersions(string Version, string AiToolsVersion);
