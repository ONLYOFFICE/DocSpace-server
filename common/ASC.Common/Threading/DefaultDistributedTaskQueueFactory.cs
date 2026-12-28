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

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ASC.Common.Threading;

public class DefaultDistributedTaskQueueFactory(IServiceProvider serviceProvider, IOptionsMonitor<DistributedTaskQueueFactoryOptions> options) : IDistributedTaskQueueFactory
{
    public DistributedTaskQueue<T> CreateQueue<T>() where T : DistributedTask
    {
        var option = options.Get(typeof(T).FullName ?? typeof(T).Name);
        var queue = serviceProvider.GetRequiredService<DistributedTaskQueue<T>>();

        queue.MaxThreadsCount = option.MaxThreadsCount;
        queue.Name = typeof(T).FullName ?? typeof(T).Name;
        queue.TimeUntilUnregisterInSeconds = option.TimeUntilUnregisterInSeconds;

        return queue;
    }
}

public static class DefaultDistributedTaskQueueFactoryExtension
{
    // The cleaner of the queue cancels a running task that has published nothing for this long, so a configured value
    // is half a minute at least.
    public const int MinTimeUntilUnregisterInSeconds = 30;
    public const int MaxTimeUntilUnregisterInSeconds = 86400;

    public static void RegisterQueue<T>(this IServiceCollection services, int? maxThreadsCount = 0, int? timeUntilUnregisterInSeconds = 60) where T : DistributedTask
    {
        services.TryAddSingleton(svc => svc.GetRequiredService<Channel<T>>().Reader);
        services.TryAddSingleton<DistributedTaskQueueService<T>>();
        services.AddHostedService<DistributedTaskQueueService<T>>();

        services.Configure<DistributedTaskQueueFactoryOptions>(typeof(T).FullName ?? typeof(T).Name, options =>
        {
            if (maxThreadsCount.HasValue)
            {
                options.MaxThreadsCount = maxThreadsCount.Value;
            }

            if (timeUntilUnregisterInSeconds.HasValue)
            {
                options.TimeUntilUnregisterInSeconds = timeUntilUnregisterInSeconds.Value;
            }
        });

        // How many tasks of the queue run at once is fixed in code; an installation can raise it for one queue with
        // core:queue:<task type name>:maxThreadsCount (e.g. core:queue:AuditReportTask:maxThreadsCount=4).
        services.AddOptions<DistributedTaskQueueFactoryOptions>(typeof(T).FullName ?? typeof(T).Name)
            .Configure<IConfiguration, ILogger<DistributedTaskQueueFactoryOptions>>((options, configuration, logger) =>
            {
                if (int.TryParse(configuration[$"core:queue:{typeof(T).Name}:maxThreadsCount"], out var configured) && configured > 0)
                {
                    options.MaxThreadsCount = configured;
                }

                // How long a task stays in the queue after its last change, in seconds: 30 to 86400 (a day), e.g. 60. The
                // queue then drops its record: a finished task is no longer readable; a running task that has published
                // nothing for that long is cancelled, so the value must outlast the longest step of a job between two
                // publications; a task still waiting for a thread is not cancelled and keeps its record while the process that
                // holds it runs and the cache takes its writes: the cleaner of that process writes the record again
                // before half that time has passed, when its passes come on time. Without the key the value of the
                // registration stays as it is.
                var lifetimeKey = $"core:queue:{typeof(T).Name}:timeUntilUnregisterInSeconds";
                if (configuration[lifetimeKey] != null)
                {
                    options.TimeUntilUnregisterInSeconds = configuration.ReadInt(
                        lifetimeKey, Math.Clamp(options.TimeUntilUnregisterInSeconds, MinTimeUntilUnregisterInSeconds, MaxTimeUntilUnregisterInSeconds),
                        MinTimeUntilUnregisterInSeconds, MaxTimeUntilUnregisterInSeconds, logger);
                }
            });
    }
}