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

namespace ASC.Identity.Migration;

/// <summary>
/// Moves the Java service's data when the service starts (decision 10), as the Java service applied its own Flyway
/// migrations at start: off the start path, once per start, on one node at a time. A run moves only the rows no run has
/// moved before, so every start may run it; a new installation, without the Java tables, has nothing to move. A failure
/// is logged and the next start tries again; it never stops the host.
/// </summary>
public sealed class JavaDataMigrationService(
    IServiceScopeFactory scopeFactory,
    IDistributedLockProvider lockProvider,
    IdentitySettings settings,
    ILogger<JavaDataMigrationService> logger) : BackgroundService
{
    internal const string LockName = "identity:oauth:java-migration";

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return settings.JavaMigrationEnabled ? RunOnceAsync(stoppingToken) : Task.CompletedTask;
    }

    internal async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();

            if (!await scope.ServiceProvider.GetRequiredService<IJavaDataSource>().ExistsAsync(stoppingToken))
            {
                logger.DebugJavaTablesAbsent();

                return;
            }

            // With the clients in the DynamoDB table only the consents move, and they carry no secret.
            var encryption = settings.ClientStore == ClientStoreKind.DynamoDb ? JavaEncryption.None : settings.JavaMigrationEncryption;
            if (encryption == null)
            {
                logger.ErrorJavaMigrationSecretMissing();

                return;
            }

            // A node that gets the lock after another skips the rows it recorded and tries the waiting ones again; one that
            // waits longer than the lock timeout skips this start.
            await using (await lockProvider.TryAcquireLockAsync(LockName, ServerKeys.LockTimeout, cancellationToken: stoppingToken))
            {
                await scope.ServiceProvider.GetRequiredService<JavaDataMigrator>().MigrateAsync(encryption, stoppingToken);
            }
        }
        catch (DistributedLockException e)
        {
            logger.DebugJavaMigrationSkipped(e);
        }
        catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.ErrorJavaMigration(e);
        }
    }
}
