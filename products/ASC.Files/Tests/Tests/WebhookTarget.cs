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

namespace ASC.Files.Tests.Tests;

/// <summary>
/// A webhook target that answers every request with 200, for a subscription whose journal is read from the database:
/// a subscription is saved only when its address answers the HEAD probe. It listens on the loopback alias the
/// integration-test blacklist leaves open (<c>Constants.WebhookReceiverHost</c>), on the port this run draws for
/// <c>Constants.FilesWebhookTargetPort</c> (<c>HostPorts.Of</c>), so neither the receiver of the Web.Api suite nor
/// another run of this suite takes it. A run in the docker mode takes the fixed port, as it takes every other one, and
/// runs alone. One server serves every class of the suite.
/// </summary>
public static class WebhookTarget
{
    private static readonly Lazy<WireMock.Server.WireMockServer> _server = new(() =>
    {
        var server = WireMock.Server.WireMockServer.Start(new WireMock.Settings.WireMockServerSettings
        {
            Urls = [$"http://{ASC.AppHost.Configuration.Constants.WebhookReceiverHost}:{ASC.AppHost.Configuration.HostPorts.Of(ASC.AppHost.Configuration.Constants.FilesWebhookTargetPort)}"]
        });

        server.Given(WireMock.RequestBuilders.Request.Create().UsingAnyMethod())
            .RespondWith(WireMock.ResponseBuilders.Response.Create().WithStatusCode(200).WithBody("ok"));

        return server;
    });

    /// <summary>A subscription of the portal to <paramref name="triggers"/> at a new address of the target.</summary>
    public static CreateWebhooksConfigRequestDto Subscription(WebhookTrigger triggers)
    {
        return new CreateWebhooksConfigRequestDto(
            name: $"webhook-{Guid.NewGuid():N}"[..20],
            uri: $"{_server.Value.Url}/hooks/{Guid.NewGuid():N}",
            // the secret passes the password rules of the portal: 8 to 30 Latin letters
            secretKey: "Secret" + new string([.. Guid.NewGuid().ToString("N").Select(c => (char)('a' + (c % 26)))])[..20],
            enabled: true,
            ssl: false,
            triggers: triggers);
    }
}
