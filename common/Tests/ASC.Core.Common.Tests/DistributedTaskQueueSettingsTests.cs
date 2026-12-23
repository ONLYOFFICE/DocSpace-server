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
/// How long a task of a queue stays in it after its last change: the value of the registration, unless the installation
/// sets <c>core:queue:&lt;task type name&gt;:timeUntilUnregisterInSeconds</c> for that queue, 30 to 86400 seconds.
/// </summary>
public sealed class DistributedTaskQueueSettingsTests
{
    [Theory]
    [InlineData(null, 60, false)]
    [InlineData("45", 45, false)]
    [InlineData("x", 60, true)]
    [InlineData("30", 30, false)]
    [InlineData("29", 30, true)]
    [InlineData("0", 30, true)]
    [InlineData("-5", 30, true)]
    [InlineData("86400", 86400, false)]
    [InlineData("86401", 86400, true)]
    public void TimeUntilUnregister_IsTheConfiguredValueWithinItsBounds(string? configured, int expected, bool warns)
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueFactoryOptions>();

        Options(configured, registered: 60, logger).TimeUntilUnregisterInSeconds.Should().Be(expected);
        logger.Warnings.Should().HaveCount(warns ? 1 : 0, "an unreadable value and one out of bounds are each reported once, a good one never");
    }

    [Theory]
    [InlineData(300)]
    [InlineData(0)]
    [InlineData(200000)]
    public void TimeUntilUnregister_NotConfigured_IsTheValueOfTheRegistration(int registered)
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueFactoryOptions>();

        Options(configured: null, registered, logger).TimeUntilUnregisterInSeconds.Should().Be(registered);
        logger.Warnings.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(200000, 86400)]
    public void TimeUntilUnregister_UnreadableValueOverARegistrationOutOfBounds_IsTheNearestBound(int registered, int expected)
    {
        var logger = new RecordingLogger<ASC.Common.Threading.DistributedTaskQueueFactoryOptions>();

        Options("x", registered, logger).TimeUntilUnregisterInSeconds.Should().Be(expected);
        logger.Warnings.Should().ContainSingle();
    }

    private static ASC.Common.Threading.DistributedTaskQueueFactoryOptions Options(string? configured, int registered,
        ILogger<ASC.Common.Threading.DistributedTaskQueueFactoryOptions> logger)
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton(logger);
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["core:queue:DistributedTask:timeUntilUnregisterInSeconds"] = configured })
            .Build());
        ASC.Common.Threading.DefaultDistributedTaskQueueFactoryExtension.RegisterQueue<ASC.Common.Threading.DistributedTask>(services, timeUntilUnregisterInSeconds: registered);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<ASC.Common.Threading.DistributedTaskQueueFactoryOptions>>()
            .Get(typeof(ASC.Common.Threading.DistributedTask).FullName);
    }
}
