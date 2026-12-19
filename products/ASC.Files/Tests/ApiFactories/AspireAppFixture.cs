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

namespace ASC.Files.Tests.ApiFactories;

/// <summary>
/// The Files suite's Aspire host: Files itself, plus People for the members a test invites.
/// </summary>
public class AspireAppFixture : AspireHostFixture<PortalClients>
{
    // Web.Studio hosts the only subscriber that persists audit events, which the file and folder
    // history suites read back, and serves the stored files under /storage, which the storage access
    // suite requests directly. The identity services answer the deletion of a member: a test that deletes one before
    // they are up gets 502 "The OAuth service failed".
    protected override IEnumerable<string> Resources =>
        [ResourceNames.Files, ResourceNames.People, ResourceNames.WebStudio, ResourceNames.IdentityRegistration, ResourceNames.IdentityAuthorization];

    // The storage the third-party tests connect to rooms. It installs itself on every start, longer than the rest of the
    // stack takes to come up, and only those tests need it, so they wait for it themselves (NeedsLazyResources).
    protected override IEnumerable<string> LazyResources => [ResourceNames.Nextcloud];

    // The identity services go healthy some 13 seconds after Files (measured 2026-12-18), and neither the registration
    // of a portal nor the warm-up asks them anything, so the warm-up runs inside that wait.
    protected override IEnumerable<string> LateResources => [ResourceNames.IdentityRegistration, ResourceNames.IdentityAuthorization];

    protected override PortalClients CreateClients(PortalContext context)
    {
        return new PortalClients(context);
    }

    protected override async ValueTask WarmUpAsync(PortalClients clients)
    {
        await clients.FilesHttpClient.Authenticate(clients.Owner);

        // Touch the owner's root folder tree — it is provisioned lazily on first access, so this
        // warms that path too (the one every test hits right after registration).
        await clients.FoldersApi.GetRootFoldersAsync(cancellationToken: TestContext.Current.CancellationToken);

        await WarmUpWebhookAsync(clients);

        // Waited for no longer than the late services usually take; past that it goes on while the run starts.
        var conversion = WarmUpConversionAsync();
        await Task.WhenAny(conversion, Task.Delay(_conversionWarmUpWait, TestContext.Current.CancellationToken));
    }

    private static readonly TimeSpan _conversionWarmUpWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Subscribes the warm-up portal to a webhook, so the first subscription of the run is not a test's: the portal
    /// asks the target before it stores one, the target is a server inside this process that starts on first use, and
    /// that first subscription took a test 4.3 s against the usual 50 ms (measured 2026-12-19). Best effort, like the
    /// conversion below.
    /// </summary>
    private static async Task WarmUpWebhookAsync(PortalClients clients)
    {
        try
        {
            await Timing.Measure("warmup.webhook", async () =>
            {
                await clients.WebApiHttpClient.Authenticate(clients.Owner);
                await clients.WebhooksApi.CreateWebhookAsync(Tests.WebhookTarget.Subscription(WebhookTrigger.FormSubmit), TestContext.Current.CancellationToken);
            });
        }
        catch (Exception e)
        {
            Timing.Write($"warmup.webhook.failed({e.GetType().Name}: {e.Message})", 0);
        }
    }

    /// <summary>
    /// Converts one document on a portal of its own, so the first conversions of the run are not a test's: they took a
    /// test 4 to 5 seconds, later ones 1 to 2 (measured 2026-12-18). Best effort: a failure is written to the timing
    /// log and leaves the tests as they were.
    /// </summary>
    private async Task WarmUpConversionAsync()
    {
        try
        {
            await Timing.Measure("warmup.conversion", async () =>
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));

                await WaitForDocumentServerAsync().WaitAsync(timeout.Token);

                using var clients = await CreatePortalAsync(timeout.Token);
                await clients.FilesHttpClient.Authenticate(clients.Owner);

                var source = (await clients.FilesApi.CreateFileInMyDocumentsAsync(new CreateFileRequest("Warm up.docx"), timeout.Token)).Response;

                await clients.FilesApi.SaveFileAsPdfAsync(source.Id, new SaveAsPdfRequest(source.FolderId, "Warm up"), timeout.Token);
                await clients.FilesApi.CopyFileAsAsync(
                    source.Id,
                    new CopyAsRequest(destTitle: "Warm up.md", destFolderId: new CopyAsRequestDestFolderId(source.FolderId), enableExternalExt: true),
                    timeout.Token);
            });
        }
        catch (Exception e)
        {
            Timing.Write($"warmup.conversion.failed({e.GetType().Name}: {e.Message})", 0);
        }
    }
}
