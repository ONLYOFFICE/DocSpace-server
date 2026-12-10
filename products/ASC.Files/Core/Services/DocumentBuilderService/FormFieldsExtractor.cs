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

/// <summary>
/// Reads the fields of a stored PDF form through the document builder, in the shape the editor submits them:
/// <c>{"formsdata": [...]}</c>. Also runs the other scripts that read a stored file into one text result.
/// </summary>
[Scope]
public class FormFieldsExtractor(
    IDaoFactory daoFactory,
    PathProvider pathProvider,
    DocumentServiceConnector documentServiceConnector,
    DocumentBuilderTask documentBuilderTask,
    IHttpClientFactory httpClientFactory,
    FilesLinkUtility filesLinkUtility)
{
    private const string ScriptName = "ExtractFormFieldsData.docbuilder";

    // The builder is polled with no limit of its own, and a run kept alive by its heartbeat would wait forever.
    private static readonly TimeSpan _maxBuildTime = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The most bytes of a text result read: the field data of a form is far smaller, the limit only bounds what an
    /// answer of the service can make us read.
    /// </summary>
    public const int MaxResultLength = 16 * 1024 * 1024;

    // The default encoder escapes "&", which the script engine does not decode in a string literal.
    private static readonly JsonSerializerOptions _scriptStringOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The forms data of the file version, with null forms data for a file that is not an ONLYOFFICE form.
    /// </summary>
    public Task<string> ExtractFieldsJsonAsync(File<int> file, CancellationToken cancellationToken)
    {
        return ReadFileAsync(file, ScriptName, _maxBuildTime, cancellationToken);
    }

    /// <summary>
    /// Runs a script template that opens the file at <c>${sourceFileUrl}</c> and saves one text result under
    /// <c>${tempFileName}</c>, and answers with that text. A refusal of the file itself comes as thrown
    /// (<see cref="IsFileError"/>), the end of <paramref name="maxBuildTime"/> as a <see cref="TimeoutException"/>, any
    /// other failure as a <see cref="DocumentBuilderFailedException"/>.
    /// </summary>
    public async Task<string> ReadFileAsync(File<int> file, string scriptName, TimeSpan maxBuildTime, CancellationToken cancellationToken)
    {
        // The builder sends no signature the stream handler would accept, so it gets a one-time temporary copy.
        string sourceUrl;
        await using (var stream = await daoFactory.GetFileDao<int>().GetFileStreamAsync(file))
        {
            sourceUrl = documentServiceConnector.ReplaceCommunityAddress(await pathProvider.GetTempUrlAsync(stream, FileUtility.GetFileExtension(file.Title)));
        }

        var script = await DocumentBuilderScriptHelper.ReadTemplateFromEmbeddedResource(scriptName)
            ?? throw new InvalidOperationException($"{scriptName} template not found.");
        var tempFileName = DocumentBuilderScriptHelper.GetTempFileName(".txt");

        script = script
            .Replace("${sourceFileUrl}", JsonSerializer.Serialize(sourceUrl, _scriptStringOptions))
            .Replace("${tempFileName}", tempFileName);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(maxBuildTime);

        try
        {
            var resultUrl = await documentBuilderTask.BuildFileAsync(new DocumentBuilderInputData(script, tempFileName, ""), deadline.Token);

            return await ReadResultAsync(resultUrl, deadline.Token);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The build did not finish within {maxBuildTime.TotalMinutes.ToString(CultureInfo.InvariantCulture)} minutes");
        }
        catch (Exception e) when (e is not OperationCanceledException && !IsFileError(e))
        {
            // An empty or unreadable answer of the service comes as a plain exception, as does its loss of the build.
            throw new DocumentBuilderFailedException(e);
        }
    }

    /// <summary>
    /// A text file the builder saved, read through the client of the document service and never past the limit.
    /// </summary>
    public async Task<string> ReadResultAsync(string url, CancellationToken cancellationToken)
    {
        // the client the build itself goes through, so that an installation without SSL verification reads it too
        var httpClient = httpClientFactory.CreateClient(GetHttpClientName(await filesLinkUtility.GetDocServiceSslVerificationAsync()));
        using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var limited = new MemoryStream();
        await DocumentBuilderScriptHelper.CopyLimitedAsync(response, limited, MaxResultLength, "The text the document service returned is too large", cancellationToken);

        // the text file the builder saves may start with a byte order mark
        return Encoding.UTF8.GetString(limited.GetBuffer(), 0, (int)limited.Length).Trim().TrimStart('﻿');
    }

    /// <summary>
    /// Whether the builder refused the file itself: it could not be opened or converted, is too large or has a password.
    /// Any other failure is the service's or the network's.
    /// </summary>
    public static bool IsFileError(Exception e)
    {
        for (; e != null; e = e.InnerException)
        {
            if (e is DocumentServiceException
                {
                    Code: DocumentServiceException.ErrorCode.Convert or DocumentServiceException.ErrorCode.SizeLimit or DocumentServiceException.ErrorCode.ConvertPassword
                })
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// The document builder failed to read a file for a reason of its own or of the network, not of the file.
/// </summary>
public class DocumentBuilderFailedException(Exception innerException)
    : Exception("The document builder failed to read the file", innerException);
