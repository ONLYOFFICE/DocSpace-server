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
public class DocumentServiceLicense(IFusionCacheProvider cacheProvider,
    ResiliencePipelineProvider<string> resiliencePipelineProvider,
    CoreBaseSettings coreBaseSettings,
    FilesLinkUtility filesLinkUtility,
    IHttpClientFactory clientFactory,
    IFusionCache fusionCache,
    ILogger<DocumentServiceLicense> logger)
{
    private static readonly TimeSpan _cacheExpiration = TimeSpan.FromMinutes(15);

    private async Task<CommandResponse> GetDocumentServiceLicenseAsync(bool useCache)
    {
        if (!coreBaseSettings.Standalone)
        {
            return null;
        }

        if (string.IsNullOrEmpty(filesLinkUtility.DocServiceCommandUrl))
        {
            return null;
        }

        return useCache
            ? await cacheProvider.GetMemoryCache().GetOrSetNotNullAsync(GetLicenseCacheKey(), async _ => await RequestLicenseAsync(), _cacheExpiration)
            : await RequestLicenseAsync();
    }

    private async Task<CommandResponse> RequestLicenseAsync()
    {
        return await CommandRequestAsync(
               filesLinkUtility.DocServiceCommandUrl,
               CommandMethod.License,
               null,
               null,
               null,
               null,
               filesLinkUtility.DocServiceSignatureSecret,
               filesLinkUtility.DocServiceSignatureHeader,
               await filesLinkUtility.GetDocServiceSslVerificationAsync(),
               clientFactory
               );
    }

    // The license is that of the installation's document server: the key carries no tenant id.
    private static string GetLicenseCacheKey()
    {
        return "DocumentServiceLicense";
    }

    public async Task<LicenseValidationResult> ValidateLicense(License license)
    {
        ArgumentNullException.ThrowIfNull(license);

        var pipeline = resiliencePipelineProvider.GetPipeline<LicenseValidationResult>(LicenseResiliencePipelineName);

        var errorMsg = string.Empty;

        var response = await pipeline.ExecuteAsync(async _ =>
        {
            var commandResponse = await GetDocumentServiceLicenseAsync(false);

            if (commandResponse == null)
            {
                return new LicenseValidationResult(true, null);
            }

            if (commandResponse.Error == ErrorTypes.ParseError)
            {
                errorMsg = commandResponse.ErrorString;
                return null; // Possible DocumentService behavior without a license when the response contains "end_date":null
            }

            if (commandResponse.Error != ErrorTypes.NoError)
            {
                return new LicenseValidationResult(false, commandResponse.ErrorString);
            }

            // A response without the resource key is not a match: Document Server re-reads the license file
            // with a delay, so right after the file is written it may still answer as if there were no license
            if (!string.IsNullOrEmpty(license.ResourceKey) &&
                commandResponse.License?.ResourceKey != license.ResourceKey)
            {
                errorMsg = $"Resource key mismatch: expected {license.ResourceKey}, got {commandResponse.License?.ResourceKey ?? "none"}";
                return null; // Document Server has not re-read the license file yet
            }

            if (commandResponse.License != null &&
                !string.IsNullOrEmpty(commandResponse.License.CustomerId) &&
                !string.IsNullOrEmpty(license.CustomerId) &&
                commandResponse.License.CustomerId != license.CustomerId)
            {
                errorMsg = $"Customer id mismatch: expected {license.CustomerId}, got {commandResponse.License.CustomerId}";
                return null; // Customer id mismatch. Possibly cached result
            }

            if (commandResponse.Server == null)
            {
                return new LicenseValidationResult(false, "Server is null");
            }

            return commandResponse.Server.ResultType is CommandResponse.ServerInfo.ResultTypes.Success or CommandResponse.ServerInfo.ResultTypes.SuccessLimit
                ? new LicenseValidationResult(true, null)
                : new LicenseValidationResult(false, $"ResultType is {commandResponse.Server.ResultType}");
        });

        return response ?? new LicenseValidationResult(false, $"Failure after several attempts. {errorMsg}");
    }

    /// <summary>
    /// Returns whether the editing service that <see cref="ValidateLicense"/> asks is taken to read the license file of
    /// this installation: it is when its command address is the one the deployment configures
    /// (<see cref="FilesLinkUtility.IsDeploymentCommandService"/>), as for the editing service installed with it. The
    /// address is the only thing decided on: the deployment's own editing service saved by the portal under another
    /// address text counts as another service, and an external one the deployment configures counts as the one that
    /// reads the file, which then only means the staged file reaches the path before it is validated.
    /// </summary>
    public async Task<bool> ReadsLicenseFileAsync()
    {
        return await filesLinkUtility.IsDefaultDocServiceCommandUrlAsync();
    }

    // The free Community Edition of the editors: they take no connector commands. SaaS editors are always licensed, and
    // editors that do not answer are taken for licensed.
    public async Task<bool> IsFreeEditionAsync()
    {
        try
        {
            var commandResponse = await GetDocumentServiceLicenseAsync(true);
            return commandResponse?.Server?.PackageType == CommandResponse.ServerInfo.PackageTypes.OpenSource;
        }
        catch (Exception e)
        {
            logger.ErrorDocServiceCommandError(e);
            return false;
        }
    }

    public async Task<(Dictionary<string, DateTime>, License)> GetLicenseQuotaAsync(bool useCache = true)
    {
        var commandResponse = await GetDocumentServiceLicenseAsync(useCache);
        return commandResponse == null ?
            (null, null) :
            (commandResponse.Quota?.Users?.ToDictionary(r => r.UserId, r => r.Expire), commandResponse.License);
    }

    /// <summary>
    /// Asks the editing service whether it runs its own trial, the state it is in while it has no license file.
    /// </summary>
    /// <param name="useCache">
    /// Whether a cached answer may be used; <see cref="DocsTrialCache"/> says how long answers and failures are kept.
    /// A fresh question with a known answer replaces the cached one for every process; one with an unknown answer
    /// leaves the cache alone.
    /// </param>
    /// <returns>
    /// <see cref="DocsTrialState.NotTrial"/> on an installation that has no editing service to ask;
    /// <see cref="DocsTrialState.Unknown"/> when the service cannot be reached or its answer cannot be read.
    /// </returns>
    public Task<DocsTrialCheck> GetTrialAsync(bool useCache)
    {
        return CreateTrialCache().GetAsync(RequestTrialAsync, useCache);
    }

    /// <summary>
    /// Returns the last answer of the editing service about its trial that the installation knows, without asking the
    /// service; <c>null</c> when none is known.
    /// </summary>
    public Task<DocsTrialCheck> GetLastKnownTrialAsync()
    {
        return CreateTrialCache().GetLastKnownAsync();
    }

    private DocsTrialCache CreateTrialCache()
    {
        return new DocsTrialCache(fusionCache, logger, DocsTrialCacheOptions.Default);
    }

    private async Task<DocsTrialCheck> RequestTrialAsync()
    {
        CommandResponse commandResponse;
        try
        {
            commandResponse = await GetDocumentServiceLicenseAsync(false);
        }
        catch (Exception ex)
        {
            logger.WarningDocsTrialRequest(ex);
            return DocsTrialCheck.Unknown;
        }

        var serviceConfigured = coreBaseSettings.Standalone && !string.IsNullOrEmpty(filesLinkUtility.DocServiceCommandUrl);
        var check = ClassifyAnswer(serviceConfigured, commandResponse, DateTime.UtcNow);
        if (check.State == DocsTrialState.Unknown)
        {
            logger.WarningDocsTrialUnreadable(
                commandResponse?.Error,
                commandResponse?.ErrorString,
                commandResponse?.Server?.ResultType,
                commandResponse?.License?.DueDate);
        }

        return check;
    }

    /// <summary>
    /// Reads the trial state from the answer to the license command, or from its absence.
    /// </summary>
    /// <param name="serviceConfigured">
    /// Whether there is an editing service to ask: a self-hosted installation with the address of its command service.
    /// </param>
    /// <param name="commandResponse">The answer read; <c>null</c> when nothing was asked or the body was <c>null</c>.</param>
    /// <param name="utcNow">The current UTC time.</param>
    /// <remarks>
    /// With no service to ask there is no trial to follow. With a service, a missing answer (a body of <c>null</c>)
    /// says nothing about its trial and is <see cref="DocsTrialState.Unknown"/>: read as "no trial", it would be kept as
    /// a known answer and make the wizard ask for a file the service never refused.
    /// </remarks>
    public static DocsTrialCheck ClassifyAnswer(bool serviceConfigured, CommandResponse commandResponse, DateTime utcNow)
    {
        if (!serviceConfigured)
        {
            return DocsTrialCheck.NotTrial;
        }

        return commandResponse == null ? DocsTrialCheck.Unknown : ClassifyTrial(commandResponse, utcNow);
    }

    /// <summary>
    /// Reads the trial state from the editing service's answer to the license command.
    /// </summary>
    /// <remarks>
    /// Only an answer that says <c>trial</c> describes a trial: the service also answers <c>ExpiredTrial</c> for a
    /// license file it cannot accept, with the fields of that file and no <c>trial</c> flag. An answer that cannot be
    /// read is <see cref="DocsTrialState.Unknown"/>, never an expired trial. The end of the trial is kept as a UTC
    /// date, because the service moves it by seconds when it restarts. An expired trial always ends before today, so
    /// the portal's tariff becomes unpaid at once.
    /// </remarks>
    public static DocsTrialCheck ClassifyTrial(CommandResponse commandResponse, DateTime utcNow)
    {
        if (commandResponse is not { Error: ErrorTypes.NoError })
        {
            return DocsTrialCheck.Unknown;
        }

        if (commandResponse.License is not { Trial: true } license)
        {
            return DocsTrialCheck.NotTrial;
        }

        if (commandResponse.Server == null || license.DueDate == default)
        {
            return DocsTrialCheck.Unknown;
        }

        // The service writes the dates it computes in UTC with a zone, but echoes the dates of a license file as they
        // are, possibly without one: a date without a zone is read as UTC, not as the time zone of this server
        var end = license.DueDate.Kind == DateTimeKind.Unspecified ? license.DueDate : license.DueDate.ToUniversalTime();
        var dueDate = DateTime.SpecifyKind(end.Date, DateTimeKind.Utc);

        switch (commandResponse.Server.ResultType)
        {
            case CommandResponse.ServerInfo.ResultTypes.Success:
            case CommandResponse.ServerInfo.ResultTypes.SuccessLimit:
            case CommandResponse.ServerInfo.ResultTypes.Connections:
            case CommandResponse.ServerInfo.ResultTypes.UsersCount:
                return new DocsTrialCheck(DocsTrialState.Active, new DocsTrialLicense(dueDate));

            case CommandResponse.ServerInfo.ResultTypes.ExpiredTrial:
            case CommandResponse.ServerInfo.ResultTypes.Expired:
            case CommandResponse.ServerInfo.ResultTypes.ExpiredLimited:
                var yesterday = utcNow.Date.AddDays(-1);
                return new DocsTrialCheck(DocsTrialState.Expired, new DocsTrialLicense(dueDate < yesterday ? dueDate : yesterday));

            default:
                return DocsTrialCheck.Unknown;
        }
    }
}

/// <summary>
/// The state of the editing service's own trial.
/// </summary>
public enum DocsTrialState
{
    /// <summary>The service could not be asked, or its answer cannot be read.</summary>
    Unknown,

    /// <summary>The service runs under a license file, or there is no service to ask.</summary>
    NotTrial,

    /// <summary>The service runs its trial.</summary>
    Active,

    /// <summary>The service's trial has ended.</summary>
    Expired
}

/// <summary>
/// The state of the editing service's own trial, with the trial when the state is <see cref="DocsTrialState.Active"/>
/// or <see cref="DocsTrialState.Expired"/>.
/// </summary>
public record DocsTrialCheck(DocsTrialState State, DocsTrialLicense Trial)
{
    public static readonly DocsTrialCheck Unknown = new(DocsTrialState.Unknown, null);

    public static readonly DocsTrialCheck NotTrial = new(DocsTrialState.NotTrial, null);
}
