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

namespace ASC.Web.Api.Tests.Tests._05_Security.LoginHistory;

/// <summary>
/// GET /api/2.0/security/audit/login/report - the status of the caller's own login history report,
/// built by the Files worker as an .xlsx in "My documents" and kept apart from the audit trail report.
/// </summary>
[Trait("Category", "Security")]
public class LoginHistoryReportStatusTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetLoginHistoryReport_Built_FileLandsInCallersDocuments()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        await _filesClient.Authenticate(Owner);
        await _loginHistoryApi.CreateLoginHistoryReportAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var finished = await ReportPolling.PollCompletedAsync(() => _loginHistoryApi.GetLoginHistoryReportAsync(TestContext.Current.CancellationToken));

        // Assert
        finished.Should().NotBeNull();
        finished!.IsCompleted.Should().BeTrue();
        finished.Error.Should().BeNullOrEmpty();
        finished.Percentage.Should().Be(100);
        finished.ResultFileName.Should().EndWith(".xlsx");

        var file = await _filesApi.GetFileInfoAsync(ReportPolling.ResultFileId(finished), cancellationToken: TestContext.Current.CancellationToken);
        file.Response.Title.Should().Be(finished.ResultFileName);
    }

    [Fact]
    public async Task GetLoginHistoryReport_StartedReport_IsNotReportedAsAuditTrailOne()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        await _loginHistoryApi.CreateLoginHistoryReportAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var login = (await _loginHistoryApi.GetLoginHistoryReportAsync(TestContext.Current.CancellationToken)).Response;
        var audit = (await _auditTrailDataApi.GetAuditTrailReportAsync(TestContext.Current.CancellationToken)).Response;

        // Assert
        login.Should().NotBeNull();
        audit.Should().BeNull();
    }
}
