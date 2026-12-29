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
/// The effects of a change a bulk file operation has stored (<c>StoredChangeEffects</c>): the audit record comes
/// first and its failure is the operation's to report, the notifications after it fail each on their own.
/// </summary>
public sealed class StoredChangeEffectsTests
{
    private readonly List<string> _ran = [];
    private readonly List<Exception> _failures = [];

    private Func<Task> Effect(string name, Exception? failure = null)
    {
        return () =>
        {
            _ran.Add(name);

            return failure == null ? Task.CompletedTask : Task.FromException(failure);
        };
    }

    [Fact]
    public async Task Run_NothingFails_WritesTheAuditRecordBeforeTheNotifications()
    {
        var auditFailure = await StoredChangeEffects.RunAsync(Effect("audit"), [Effect("socket"), Effect("webhook")], _failures.Add);

        _ran.Should().Equal("audit", "socket", "webhook");
        auditFailure.Should().BeNull();
        _failures.Should().BeEmpty();
    }

    [Fact]
    public async Task Run_AuditFails_TheNotificationsAreStillSentAndTheFailureIsReturned()
    {
        var failure = new InvalidOperationException("the audit record cannot be written");

        var auditFailure = await StoredChangeEffects.RunAsync(Effect("audit", failure), [Effect("socket"), Effect("webhook")], _failures.Add);

        _ran.Should().Equal("audit", "socket", "webhook");
        auditFailure.Should().BeSameAs(failure);
        _failures.Should().Equal(failure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Run_ANotificationFails_TheAuditRecordAndTheOtherNotificationAreNotLost(bool cancelled)
    {
        // none of the effects takes the token of the operation, so a cancellation one of them throws is its own failure
        Exception failure = cancelled ? new OperationCanceledException() : new InvalidOperationException("the socket queue is closed");

        var auditFailure = await StoredChangeEffects.RunAsync(Effect("audit"), [Effect("socket", failure), Effect("webhook")], _failures.Add);

        _ran.Should().Equal("audit", "socket", "webhook");
        auditFailure.Should().BeNull();
        _failures.Should().Equal(failure);
    }

    [Fact]
    public async Task Run_NoAuditRecordAsked_SendsTheNotifications()
    {
        var failure = new InvalidOperationException("the socket queue is closed");

        var auditFailure = await StoredChangeEffects.RunAsync(null, [Effect("socket", failure), Effect("webhook")], _failures.Add);

        _ran.Should().Equal("socket", "webhook");
        auditFailure.Should().BeNull();
        _failures.Should().Equal(failure);
    }
}
