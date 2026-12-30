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
/// Whether push messages have a sender: an installation without the Firebase keys sends none, and its notices are dropped
/// before they are built instead of failing one by one. That the sender is off is written to the log when the senders are
/// registered, once.
/// </summary>
[Trait("Category", "Notify")]
public class PushSenderRegistrationTests
{
    [Theory]
    [InlineData("", "", null, false)]
    [InlineData("key", "", null, false)]
    [InlineData("", "mail@example.com", null, false)]
    [InlineData("key", "mail@example.com", null, true)]
    [InlineData("", "", "log", true)]
    public void StartUp_RegistersThePushSender_OnlyWhenItCanSend(string privateKey, string clientEmail, string? postman, bool registered)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["firebase-mobile:privateKey"] = privateKey,
                ["firebase-mobile:clientEmail"] = clientEmail,
                ["core:notify:postman"] = postman
            })
            .Build();
        var context = new NotifyContext();
        var log = new LineCounter();
        var workContext = new WorkContext(configuration,
            new DispatchEngine(context, configuration, NullLoggerFactory.Instance),
            new NotifyEngine(context, NullLoggerFactory.Instance),
            context,
            null!,
            null!,
            Unused<NotifyServiceSender>(),
            Unused<TelegramSender>(),
            Unused<PushSender>(),
            null!,
            log);

        workContext.NotifyStartUp();
        workContext.NotifyStartUp();

        (context.GetSender(NotifyConstants.NotifyPushSenderSysName) != null).Should().Be(registered);
        context.GetSender(NotifyConstants.NotifyEMailSenderSysName).Should().NotBeNull();
        log.Lines.Should().Be(registered ? 0 : 1, "a sender that is off by the configuration is named in the log once");
    }

    private sealed class LineCounter : ILogger<WorkContext>
    {
        public int Lines { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Lines++;
        }
    }

    // the registration keeps the sender and calls nothing of it
    private static T Unused<T>() where T : class
    {
        return (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    }
}
