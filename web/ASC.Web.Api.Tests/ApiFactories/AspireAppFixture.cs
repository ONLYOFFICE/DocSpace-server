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

namespace ASC.Web.Api.Tests.ApiFactories;

/// <summary>
/// The Web.Api suite's Aspire host: Web.Api itself is always started by the base fixture, plus
/// People (members and guests a test invites) and the identity service the OAuth2 suites talk to;
/// Web.Studio and Files only for the webhook tests, which wait for them themselves.
/// </summary>
public class AspireAppFixture : AspireHostFixture<PortalClients>
{
    // Web.Studio hosts the only subscriber that persists audit events published to the event bus,
    // which the Apps audit trail suite reads back.
    protected override IEnumerable<string> Resources =>
        [ResourceNames.People, ResourceNames.WebStudio, .. IdentityResources];

    // the webhook tests (NeedsLazyResources) wait for these themselves. Web.Studio runs the sender, and Files publishes
    // the file events of the payload tests; Files is the slowest service to come up, and the rest of the suite does
    // not need it
    protected override IEnumerable<string> LazyResources =>
        [ResourceNames.WebStudio, ResourceNames.Files];

    // A member is deleted at the identity service through the router.
    protected override bool NeedsRouter => true;

    protected override PortalClients CreateClients(PortalContext context)
    {
        return new PortalClients(context);
    }

    // Webhooks may still be delivered until the services stop, so the receiver outlives them.
    protected override ValueTask OnStoppedAsync()
    {
        Tests._02_Settings.Webhooks.WebhookReceiver.StopServer();

        return ValueTask.CompletedTask;
    }

    protected override async ValueTask WarmUpAsync(PortalClients clients)
    {
        await clients.WebApiHttpClient.Authenticate(clients.Owner);

        // Touch the settings path — the one every test hits right after signing in.
        await clients.CommonSettingsApi.GetPortalSettingsAsync(cancellationToken: TestContext.Current.CancellationToken);

        await WarmUpWebhookAsync(clients);
    }

    /// <summary>
    /// Subscribes the warm-up portal to a webhook, so the receiver inside this process answers its first request here and
    /// not under the first burst of tests: there it took 15 s, and every subscription asked for meanwhile was refused,
    /// since the portal waits 10 s for its probe (measured 2026-12-20). Best effort: a failure is written to the timing
    /// log and leaves the tests as they were.
    /// </summary>
    private static async Task WarmUpWebhookAsync(PortalClients clients)
    {
        try
        {
            await Timing.Measure("warmup.webhook", async () =>
            {
                var subscription = Tests._02_Settings.Webhooks.WebhooksTestData.CreateWebhookDto(enabled: true);
                subscription.Uri = Tests._02_Settings.Webhooks.WebhookReceiver.Create().TargetUri;

                await clients.WebhooksApi.CreateWebhookAsync(subscription, TestContext.Current.CancellationToken);
            });
        }
        catch (Exception e)
        {
            Timing.Write($"warmup.webhook.failed({e.GetType().Name}: {e.Message})", 0);
        }
    }
}
