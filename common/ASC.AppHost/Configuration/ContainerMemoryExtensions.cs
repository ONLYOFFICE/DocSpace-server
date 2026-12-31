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

namespace ASC.AppHost.Configuration;

/// <summary>
/// Memory sizing for the containers the AppHost starts. Without it nothing bounds them: the JVMs
/// size their heaps from the whole Docker VM (25 % each for Identity), Server GC spreads one heap
/// per host core over every .NET service, and the idle graph measured 8.7 GiB on 2026-10-08 -
/// more than the 8 GB Docker Desktop allows on a Mac by default. The limits below are cgroup caps
/// (`--memory`), which also make .NET and the JVM derive their heap budgets from the cap instead
/// of the VM. Each value is roughly 2-3x what the container needs when idle, so it bounds growth
/// without getting in the way of normal development work.
/// </summary>
public static class ContainerMemoryExtensions
{
    /// <summary>
    /// A .NET service on Workstation GC idles at 150-300 MiB, but under the Files integration suite the Files
    /// container peaked at 738 MiB (2026-10-12), 96 % of the former 768m cap, with no large uploads in that
    /// traffic; the workers (backup restore, conversions) are driven by the job, not by idle.
    /// </summary>
    public const string DotNetServiceLimit = "1g";

    /// <summary>One Identity JVM, 492 MiB measured idle with <see cref="IdentityJavaOptions"/>.</summary>
    public const string IdentityLimit = "768m";

    /// <summary>DynamoDB local holding the identity client table in memory; the Identity JVM's limit, not measured.</summary>
    public const string DynamoDbLocalLimit = "768m";

    /// <summary>OpenSearch: 512 MiB heap plus Lucene off-heap and the ingest-attachment (Tika) parsers.</summary>
    public const string OpensearchLimit = "1536m";

    /// <summary>
    /// MySQL with performance_schema off idles at ~210 MiB. Measured 2026-10-12 under the full `test` profile
    /// (all 14 services in containers, the Playwright API suite registering ~2 900 portals in 20 min): cgroup
    /// peak 506 MiB at 79 connections; the Files integration suite on tmpfs showed 791-962 MiB, but that
    /// figure includes the datadir. 1g leaves 2x over the measured peak; a kill with a data volume would cost
    /// an InnoDB crash recovery on the next start.
    /// </summary>
    public const string MySqlLimit = "1g";

    /// <summary>The built-in forms database, 58 MiB measured idle; up to 300 connections, each a process of its own.</summary>
    public const string PostgresLimit = "1g";

    /// <summary>
    /// Document Server: ~720 MiB anonymous memory idle once the broker and database live in the AppHost
    /// containers, the rest of its 1.5 GiB being page cache the cap lets the kernel reclaim. Conversions are
    /// what sets the cap: a 59 MB CSV to XLSX was OOM-killed under 1280m (x2t SIGKILL, DS error -3) and passed
    /// under 2g in 35 s (2026-10-12). The developer edition of the test runs, capped at 4 converters, peaked at
    /// 1.6 GiB under the form and builder classes of the Files suite (2026-12-20).
    /// </summary>
    public const string EditorsLimit = "2g";

    /// <summary>
    /// Measured on identity-authorization: 706 -> 492 MiB idle, health UP. Serial GC and a small
    /// thread stack fit a dev instance that serves one developer; the default ergonomics would give
    /// each JVM a 2 GB max heap on an 8 GB Docker VM. Metaspace grows with the classes the OAuth paths load, not
    /// with the traffic: identity-registration ran out of a 160m metaspace about 30 s into the Web.Api
    /// integration suite (2026-11-19), answered 500 and then stopped, so the cap is 256m.
    /// </summary>
    public const string IdentityJavaOptions = "-Xmx384m -XX:MaxMetaspaceSize=256m -XX:+UseSerialGC -Xss512k";

    /// <summary>
    /// Measured: 1722 -> 1011 MiB idle against the image default of 1g. The content pipeline parses
    /// every attached file inside this heap. Measured 2026-12-21, while a list of files went out as
    /// bulk portions of whole base64 contents: OpenSearch admitted 10% of the heap per request (54 MB
    /// here), and a bulk of 67 MB of base64 documents came back 429; the indexer bulk portion was made
    /// smaller for this heap (<see cref="IndexerMaxContentLength"/>). A file with a content now goes
    /// out alone, its content written by blocks (BaseIndexer.IndexWithContentAsync), so a request with
    /// a file holds that one file, whose content `elastic:MaxFileSize` bounds
    /// (FileDao.OpenDocumentContentAsync), not `elastic:MaxContentLength`.
    /// Production keeps its own 4g in buildtools/install/docker/opensearch.yml.
    /// </summary>
    public const string OpensearchJavaOptions = "-Xms512m -Xmx512m";

    /// <summary>
    /// `elastic:MaxContentLength` for the services: BaseIndexer fills a bulk request with the content
    /// its documents carry (Document.Data) up to half of this value, and sends a document that carries
    /// at least that much alone. The default is 30 MB (Settings.DefaultMaxContentLength). It was set to
    /// 16 MB for the 512 MiB OpenSearch heap (<see cref="OpensearchJavaOptions"/>) while a list of files
    /// went out as such portions of whole base64 contents. A file does not carry its content that way
    /// now: one with a content goes out alone, by blocks (BaseIndexer.IndexWithContentAsync), and the
    /// portions of the file indexer hold files without a content.
    /// </summary>
    public const long IndexerMaxContentLength = 16 * 1024 * 1024L;

    /// <summary>
    /// Server GC was measured at 299 MiB idle for ASC.People against 214 MiB on Workstation GC, and
    /// 202 MiB with the conserve-memory hint; on a single developer machine the per-core heaps of
    /// Server GC buy nothing. Only the Docker-mode containers are affected - the csproj defaults stay.
    /// </summary>
    public static IResourceBuilder<T> WithWorkstationGc<T>(this IResourceBuilder<T> builder) where T : IResourceWithEnvironment
    {
        return builder
            .WithEnvironment("DOTNET_gcServer", "0")
            .WithEnvironment("DOTNET_GCConserveMemory", "5");
    }

    public static IResourceBuilder<T> WithMemoryLimit<T>(this IResourceBuilder<T> builder, string limit) where T : ContainerResource
    {
        return builder.WithContainerRuntimeArgs("--memory", limit);
    }
}
