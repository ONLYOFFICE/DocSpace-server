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

namespace ASC.Web.Api.Tests.Tests._05_Security.AuditTrail;

/// <summary>
/// GET and DELETE /api/2.0/security/audit/events/report - the status of the caller's own audit trail
/// report, and cancelling it. The report is built by the Files worker as an .xlsx in the caller's
/// "My documents"; each administrator sees only the report they started.
/// </summary>
[Trait("Category", "Security")]
[SlowClass]
public class AuditTrailReportStatusTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    [Fact]
    public async Task GetAuditTrailReport_Built_FileLandsInCallersDocuments()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        await _filesClient.Authenticate(Owner);
        await _auditTrailDataApi.CreateAuditTrailReportAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var finished = await ReportPolling.PollCompletedAsync(() => _auditTrailDataApi.GetAuditTrailReportAsync(TestContext.Current.CancellationToken));

        // Assert
        finished.Should().NotBeNull();
        finished!.IsCompleted.Should().BeTrue();
        finished.Error.Should().BeNullOrEmpty();
        finished.Percentage.Should().Be(100);
        finished.ResultFileName.Should().EndWith(".xlsx");

        // the status claims a file was written; this is the only check that it is really there under that name
        var file = await _filesApi.GetFileInfoAsync(ReportPolling.ResultFileId(finished), cancellationToken: TestContext.Current.CancellationToken);
        file.Response.Title.Should().Be(finished.ResultFileName);
    }

    [Fact]
    public async Task GetAuditTrailReport_NothingStarted_ReturnsEmptyAnswer()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        var result = await _auditTrailDataApi.GetAuditTrailReportAsync(TestContext.Current.CancellationToken);

        // Assert
        result.Response.Should().BeNull();
    }

    [Fact]
    public async Task GetAuditTrailReport_ReportOfAnotherAdministrator_IsNotVisible()
    {
        // Arrange
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _webApiClient.Authenticate(admin);
        await _auditTrailDataApi.CreateAuditTrailReportAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var own = (await _auditTrailDataApi.GetAuditTrailReportAsync(TestContext.Current.CancellationToken)).Response;
        await _webApiClient.Authenticate(Owner);
        var asOwner = (await _auditTrailDataApi.GetAuditTrailReportAsync(TestContext.Current.CancellationToken)).Response;

        // Assert: the owner reads every audit event of the portal, and still the report is not theirs
        own.Should().NotBeNull();
        asOwner.Should().BeNull();
    }

    [Fact]
    public async Task TerminateAuditTrailReport_AfterReportWasBuilt_LeavesItsFileAlone()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        await _filesClient.Authenticate(Owner);
        await _auditTrailDataApi.CreateAuditTrailReportAsync(cancellationToken: TestContext.Current.CancellationToken);
        var built = await ReportPolling.PollCompletedAsync(() => _auditTrailDataApi.GetAuditTrailReportAsync(TestContext.Current.CancellationToken));
        built.Should().NotBeNull();
        built!.Status.Should().Be(DistributedTaskStatus.Completed, $"the report ended with: {built.Error}");

        // Act
        await _auditTrailDataApi.TerminateAuditTrailReportAsync(TestContext.Current.CancellationToken);

        // Assert
        var file = await _filesApi.GetFileInfoAsync(ReportPolling.ResultFileId(built), cancellationToken: TestContext.Current.CancellationToken);
        file.Response.Title.Should().Be(built.ResultFileName);
    }

    /// <summary>
    /// A cancel that arrives before the build starts takes the job out of the queue at once; one that catches a
    /// running build leaves the job in Canceled until the queue drops it (about 70 seconds in the TypeScript
    /// suite's measurement, not asserted here). Both end with an empty status, so the deadline is generous.
    /// </summary>
    [Fact]
    public async Task TerminateAuditTrailReport_WhileBuilding_ReportIsEventuallyGoneFromStatus()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);
        await _auditTrailDataApi.CreateAuditTrailReportAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        await _auditTrailDataApi.TerminateAuditTrailReportAsync(TestContext.Current.CancellationToken);
        var last = await ReportPolling.PollAsync(
            () => _auditTrailDataApi.GetAuditTrailReportAsync(TestContext.Current.CancellationToken),
            task => task is null,
            TimeSpan.FromSeconds(150),
            TimeSpan.FromSeconds(3));

        // Assert
        last.Should().BeNull("a cancelled report is dropped from the status, last seen: {0}", last?.Status);
    }

    [Fact]
    public async Task TerminateAuditTrailReport_NothingRunning_IsNotAnError()
    {
        // Arrange
        await _webApiClient.Authenticate(Owner);

        // Act
        var act = async () => await _auditTrailDataApi.TerminateAuditTrailReportAsync(TestContext.Current.CancellationToken);

        // Assert
        await act.Should().NotThrowAsync();
    }
}
