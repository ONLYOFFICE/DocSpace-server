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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The logs of the data import outside a job: whose jobs a clear removes, what the removal of a portal deletes, and a
/// storage that fails.
/// </summary>
[Trait("Bug", "86188")]
public sealed class MigrationLogCleanupTests
{
    /// <summary>
    /// The list of the storage holds only the visible modules, and the logs of the data import are not one of them.
    /// </summary>
    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public void GetModules_OfARemovedPortal_HoldTheLogsOfTheImportOnce(string visible)
    {
        var modules = RemovePortalOperation.GetModules(GetConfig(new Dictionary<string, string?>
        {
            ["storage:module:0:name"] = "files",
            ["storage:module:1:name"] = "static",
            ["storage:module:1:visible"] = "false",
            ["storage:module:2:name"] = "migration_log",
            ["storage:module:2:visible"] = visible
        }));

        modules.Should().Equal("files", "migration_log");
    }

    /// <summary>A module the installation does not have would fail the removal of the portal.</summary>
    [Fact]
    public void GetModules_WithoutAModuleForTheLogs_HoldTheVisibleOnes()
    {
        var modules = RemovePortalOperation.GetModules(GetConfig(new Dictionary<string, string?>
        {
            ["storage:module:0:name"] = "files"
        }));

        modules.Should().Equal("files");
    }

    /// <summary>
    /// A clear or a cancel used to fail, and to leave the log and the upload of its portal, while a parse of another
    /// portal waited in the queue: that one has no operation yet.
    /// </summary>
    [Fact]
    public void GetJobs_ParseOfAnotherPortalIsQueued_HoldTheJobsOfThisPortal()
    {
        var queued = new MigrationOperation { TenantId = 2 };
        var parse = new MigrationOperation { TenantId = 1, MigrationApiInfo = new MigrationApiInfo { Operation = "parse" } };
        var import = new MigrationOperation { TenantId = 1, MigrationApiInfo = new MigrationApiInfo { Operation = "migration" } };

        MigrationWorker.GetJobs([queued, parse, import], 1, "parse").Should().Equal(parse);
        MigrationWorker.GetJobs([queued, parse, import], 1, "migration").Should().Equal(import);
    }

    /// <summary>A job starts and ends also when the storage of the logs is out of reach.</summary>
    [Fact]
    public async Task DeleteLogs_StorageFails_IsLoggedAndDoesNotThrow()
    {
        var recorder = new RecordingLogger<MigrationLogger>();
        await using var logger = new MigrationLogger(recorder, null, null, null);

        await logger.DeleteLogsAsync(1);
        await logger.DeleteLogsAsync(1, ["log"]);

        recorder.Warnings.Should().HaveCount(2);
    }

    private static StorageFactoryConfig GetConfig(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        return new StorageFactoryConfig(configuration, new StorageConfigExtension(configuration));
    }
}
