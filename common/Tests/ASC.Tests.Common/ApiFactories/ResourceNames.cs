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

namespace ASC.Tests.Common.ApiFactories;

/// <summary>
/// The Aspire resource names, as declared in <c>common/ASC.AppHost/Program.cs</c>. A fixture waits
/// for these to go healthy and resolves their base addresses.
/// </summary>
public static class ResourceNames
{
    /// <summary>Portal registration. Always started: every test needs its own portal.</summary>
    public const string ApiSystem = "onlyoffice-apisystem";

    /// <summary>Authentication and portal settings. Always started: every test signs in.</summary>
    public const string WebApi = "onlyoffice-web-api";

    /// <summary>
    /// The single-process host that runs every .NET service of the stack. Only the Monolith stack has it
    /// (<see cref="AspireHostFixture{TClients}.Monolith"/>), where it stands for each of the services below.
    /// </summary>
    public const string Monolith = "onlyoffice-monolith";

    public const string Files = "onlyoffice-files";
    public const string People = "onlyoffice-people";
    public const string Ai = "onlyoffice-ai";

    /// <summary>
    /// The AI worker: it writes the files a text-to-docx export produces and runs the vectorization. Without it an
    /// export is accepted (202) and never lands.
    /// </summary>
    public const string AiWorker = "onlyoffice-ai-worker";

    /// <summary>The Node chat service (common/ASC.AI.Chat) that serves <c>/api/2.0/ai</c> and talks to the model.</summary>
    public const string AiChat = "onlyoffice-aiChat";
    public const string Backup = "onlyoffice-data-backup";
    public const string BackupWorker = "onlyoffice-data-backup-worker";

    /// <summary>
    /// Audit-event persistence: Web.Studio hosts the only subscriber to
    /// <c>EventDataIntegrationEvent</c>, so a suite that reads any <c>/log</c> endpoint has to start
    /// it or the history it asserts on is never written.
    /// </summary>
    public const string WebStudio = "onlyoffice-web-studio";

    /// <summary>
    /// The document server container (conversions, editors). Not something a suite lists in <c>Resources</c>: it has
    /// no health check, so <see cref="AspireHostFixture{TClients}.WaitForDocumentServerAsync"/> is the wait for it.
    /// </summary>
    public const string Editors = "onlyoffice-editors";

    /// <summary>
    /// The DocSpace MCP server container that offers the AI chat its DocSpace REST tools. Not every launch profile starts
    /// it; <see cref="AspireHostFixture{TClients}.HasResource"/> tells.
    /// </summary>
    public const string DocSpaceMcp = "onlyoffice-docspace-mcp";

    /// <summary>
    /// The identity (OAuth2) service: by default the .NET one (common/services/ASC.Identity) under the registration
    /// name alone; with IDENTITY_JAVA=true the two Spring containers built from common/ASC.Identity.
    /// </summary>
    public const string IdentityRegistration = "onlyoffice-identity-registration";
    public const string IdentityAuthorization = "onlyoffice-identity-authorization";

    /// <summary>
    /// The DocSpace database, for a suite that talks to it directly rather than through a service —
    /// also the name its connection string is published under.
    /// </summary>
    public const string Database = "docspace";

    /// <summary>The mail server the letter tests deliver to. Endpoints: <c>smtp</c> and <c>http</c>.</summary>
    public const string MailPit = "mailpit";

    /// <summary>
    /// The Redis the services keep their distributed cache and locks in, for a suite that has to plant or read a
    /// value no API call writes - also the name its connection string is published under.
    /// </summary>
    public const string Cache = "cache";

    /// <summary>The RabbitMQ the services publish their events on.</summary>
    public const string Messaging = "messaging";

    /// <summary>
    /// The Nextcloud the third-party storage tests connect to. A suite that lists it gets
    /// <c>NEXTCLOUD_URL</c>, <c>NEXTCLOUD_LOGIN</c> and <c>NEXTCLOUD_PASSWORD</c> in its process
    /// environment once the container is up — unless they were set already, which keeps a real
    /// account configured from outside in charge.
    /// </summary>
    public const string Nextcloud = "nextcloud";
}
