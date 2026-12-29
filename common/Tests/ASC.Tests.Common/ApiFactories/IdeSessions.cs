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
/// Who starts the services of the stack: Aspire itself, or the IDE the tests were started from.
/// </summary>
/// <remarks>
/// <para>An IDE with an Aspire plugin (Rider, Visual Studio) hands the test process the <c>DEBUG_SESSION_*</c>
/// variables. With them Aspire does not start the project resources itself: it asks the IDE to, so that they can be
/// debugged. The IDE starts each of them as a run session of its own, with what it attaches to every run session: in
/// Rider, Hot Reload and Dynamic Program Analysis, which records a stack for every request and every database
/// command of every service.</para>
/// <para>A run from the IDE without a debugger gains nothing from that and pays for it: measured on the Files suite
/// on 2026-12-27, the same tests took about twice the server time of a run from the command line. So the variables
/// are taken away unless a debugger is attached to the test process, and Aspire starts the services as it does from
/// the command line. <c>DOCSPACE_TEST_IDE_SESSIONS</c> decides it by hand: <c>true</c> leaves the services to the IDE,
/// <c>false</c> never does; any other value is not read and the debugger decides.</para>
/// </remarks>
internal static class IdeSessions
{
    public const string Variable = "DOCSPACE_TEST_IDE_SESSIONS";

    private static readonly string[] _sessionVariables =
    [
        "DEBUG_SESSION_PORT",
        "DEBUG_SESSION_TOKEN",
        "DEBUG_SESSION_SERVER_CERTIFICATE",
        "DEBUG_SESSION_RUN_MODE",
        "DEBUG_SESSION_INFO"
    ];

    /// <summary>
    /// Whether the IDE starts the services: what <paramref name="configured"/> says when it is <c>true</c> or
    /// <c>false</c>, otherwise only under a debugger.
    /// </summary>
    internal static bool LeftToIde(string? configured, bool debuggerAttached)
    {
        if (bool.TryParse(configured, out var value))
        {
            return value;
        }

        return debuggerAttached;
    }

    /// <summary>
    /// Takes the session variables of the IDE away from this process, before the AppHost is built and reads them,
    /// unless <see cref="LeftToIde"/> says the IDE starts the services.
    /// </summary>
    public static void Apply()
    {
        var configured = Environment.GetEnvironmentVariable(Variable);

        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(_sessionVariables[0]))
            || LeftToIde(configured, Debugger.IsAttached))
        {
            return;
        }

        foreach (var name in _sessionVariables)
        {
            Environment.SetEnvironmentVariable(name, null);
        }

        var reason = bool.TryParse(configured, out _)
            ? $"{Variable}={configured}"
            : string.IsNullOrEmpty(configured)
                ? "no debugger is attached to the tests"
                : $"no debugger is attached to the tests ({Variable}={configured} is neither true nor false and is not read)";

        Console.WriteLine($"The services of the stack are started by Aspire, not by the IDE: {reason}. {Variable}=true leaves them to the IDE.");
    }
}
