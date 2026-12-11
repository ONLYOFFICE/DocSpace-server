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


namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// The recovery key leaves a record in the audit trail: its creation records <c>RecoveryKeyCreated</c> naming the
/// caller and the key, a refused creation records nothing.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyAuditTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    [Fact]
    public async Task KeyCreated_IsRecordedOnce_NamingTheOwnerAndTheKey()
    {
        var key = await CreateRecoveryKeyAsOwner();
        var id = key.GetProperty("id").GetGuid();

        (await PollUntil(() => AuditRecords(RecoveryKeyCreatedAction, id), count => count > 0)).Should().Be(1);
        (await AuditRecordsOf(RecoveryKeyCreatedAction, Owner.Id)).Should().Be(1);
    }

    [Fact]
    public async Task CreationRefused_RecordsNothing()
    {
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(admin);
        (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(403);

        var first = await CreateRecoveryKeyAsOwner();
        (await CreateRecoveryKey(new { publicKey = NewPublicKey() })).Status.Should().Be(409);

        // The creation that went through is the marker that the records of the refused calls would be in by now.
        await PollUntil(() => AuditRecords(RecoveryKeyCreatedAction, first.GetProperty("id").GetGuid()), count => count > 0);
        (await AuditRecordsOf(RecoveryKeyCreatedAction)).Should().Be(1);
    }

    [Fact]
    public async Task BothActions_AreAuditTrailMappers()
    {
        await _webApiClient.Authenticate(Owner);

        var mappers = (await _auditTrailDataApi.GetAuditTrailMappersAsync(cancellationToken: TestContext.Current.CancellationToken)).Response;
        var actions = mappers.SelectMany(p => p.Modules).SelectMany(m => m.Actions).Select(a => a.MessageAction).ToList();

        actions.Should().Contain(["RecoveryKeyCreated", "RecoveryKeyWrapsStored"]);
    }
}
