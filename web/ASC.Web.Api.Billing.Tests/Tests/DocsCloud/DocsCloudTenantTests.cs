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


namespace ASC.Web.Api.Billing.Tests.Tests.DocsCloud;

/// <summary>
/// The portal's DocsCloud tenant as the DocsCloud service reports it (<c>settings/docscloud/tenant</c>,
/// <c>.../tenant/info</c>, <c>.../tenant/config</c>, <c>.../tenant/quota</c>), asked about under the portal's payment key.
/// </summary>
public class DocsCloudTenantTests(AspireAppFixture fixture) : BaseTest(fixture)
{
    private const string ConfigRoute = "api/2.0/settings/docscloud/tenant/config";

    private const string TrialInfo =
        """{"license":{"valid":"2027-01-01T00:00:00Z","trial":true,"buildDate":"2026-10-01T00:00:00Z"},"server":{"version":"9.1.0","packageType":"Developer"},"usersLimit":{"edit":20,"view":40}}""";

    [Fact]
    public async Task GetTenant_ActivatedTenant_ReturnsItAskedForThePortal()
    {
        // Arrange
        Payments.On(PaymentService.DocsCloud, "GET", "/tenant",
            """{"dedicatedResourceExId":7,"alias":"docs-portal","name":"Docs portal","isActive":true,"address":"https://docs-portal.example.com","endDate":"2027-01-01T00:00:00Z"}""");

        // Act
        var tenant = (await _docsCloudApi.GetTenantAsync(true, TestContext.Current.CancellationToken)).Response;

        // Assert
        tenant.Alias.Should().Be("docs-portal");
        tenant.IsActive.Should().BeTrue();
        tenant.Address.Should().Be("https://docs-portal.example.com");

        var request = PaymentCalls.Should().ContainSingle(call => call.Service == PaymentService.DocsCloud && call.Route == "/tenant").Subject;
        HttpUtility.ParseQueryString(request.Query)["portalId"].Should().Be(Payments.PortalId);
    }

    [Fact]
    public async Task GetTenant_NeverActivated_ReturnsNothing()
    {
        // Act
        var tenant = (await _docsCloudApi.GetTenantAsync(true, TestContext.Current.CancellationToken)).Response;

        // Assert
        tenant.Should().BeNull();
    }

    [Fact]
    public async Task GetTenantInfo_TrialLicense_IsShownAsTrial()
    {
        // Arrange
        Payments.On(PaymentService.DocsCloud, "GET", "/tenant/info", TrialInfo);

        // Act
        var info = (await _docsCloudApi.GetTenantInfoAsync(true, TestContext.Current.CancellationToken)).Response;

        // Assert
        info.License.Trial.Should().BeTrue();
        info.UsersLimit.Edit.Should().Be(20);
    }

    [Fact]
    public async Task GetTenantInfo_TrialLicenseOfAPortalPayingForDocsCloud_IsNotShownAsTrial()
    {
        // Arrange
        Payments.Paid(Plans.DocsCloudProductId, quantity: 5, DateTime.UtcNow.Date.AddMonths(1))
            .On(PaymentService.DocsCloud, "GET", "/tenant/info", TrialInfo);
        await _portalQuotaApi.GetPortalTariffAsync(true, TestContext.Current.CancellationToken);

        // Act
        var info = (await _docsCloudApi.GetTenantInfoAsync(true, TestContext.Current.CancellationToken)).Response;

        // Assert
        info.License.Trial.Should().BeFalse("the DocsCloud service still has the trial licence of a portal that has paid since");
    }

    [Fact]
    [Trait("Bug", "83321")]
    public async Task GetTenantInfo_NeverActivated_ThrowsBadRequest()
    {
        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _docsCloudApi.GetTenantInfoAsync(true, TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);
        exception.ErrorContent!.ToString().Should().Contain("DocsCloud resource not found");
    }

    [Fact]
    public async Task UpdateTenantConfig_ChangesTheConfigTheNextReadReturns()
    {
        // Arrange
        var stored = """{"tenantName":"Docs portal","wopi":{"enable":false}}""";
        Payments
            .On(PaymentService.DocsCloud, "GET", "/tenant/config", _ => PaymentServiceAnswer.Json(stored))
            .On(PaymentService.DocsCloud, "PUT", "/tenant/config", call =>
            {
                stored = call.Body!;
                return PaymentServiceAnswer.Json(stored);
            });

        var before = (await _docsCloudApi.GetTenantConfigAsync(true, TestContext.Current.CancellationToken)).Response;

        // Act
        var updated = (await _docsCloudApi.UpdateTenantConfigAsync(
            new DocsCloudConfigRequestDto(tenantName: "Docs portal", wopi: new DocsCloudWopiConfigRequest(true)),
            TestContext.Current.CancellationToken)).Response;

        // Assert
        before.Wopi.Enable.Should().BeFalse();
        updated.Wopi.Enable.Should().BeTrue();

        // The cached config is dropped with the change, so a read without refresh already sees it.
        var after = (await _docsCloudApi.GetTenantConfigAsync(false, TestContext.Current.CancellationToken)).Response;
        after.Wopi.Enable.Should().BeTrue();
    }

    // Raw JSON: the SDK of this branch is not regenerated, so its DTOs have no `converter` section yet. Once they
    // have, the converter cases go through the SDK like the ones around them.
    [Theory]
    [Trait("Bug", "71310")]
    [InlineData("""{"maxDownloadBytes":1,"inputLimits":{"document":1,"spreadsheet":1,"presentation":1,"diagram":1}}""")]
    [InlineData("""{"maxDownloadBytes":209715200,"inputLimits":{"document":104857600,"spreadsheet":314572800,"presentation":157286400,"diagram":52428800}}""")]
    public async Task UpdateTenantConfig_ConverterLimits_ReachDocsCloudAndComeBack(string converter)
    {
        // Arrange
        var stored = """{"tenantName":"Docs portal"}""";
        Payments
            .On(PaymentService.DocsCloud, "GET", "/tenant/config", _ => PaymentServiceAnswer.Json(stored))
            .On(PaymentService.DocsCloud, "PUT", "/tenant/config", call =>
            {
                stored = call.Body!;
                return PaymentServiceAnswer.Json(stored);
            });

        var webApi = new RawApiClient(_webApiClient);
        var expected = JsonNode.Parse(converter);

        // Act
        using var updated = await webApi.PutRawAsync(ConfigRoute, $$"""{"converter":{{converter}}}""", TestContext.Current.CancellationToken);
        var updatedBody = await updated.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        updated.StatusCode.Should().Be(HttpStatusCode.OK, updatedBody);

        // DocsCloud got the section as it was sent and no section the request left out.
        JsonNode.DeepEquals(JsonNode.Parse(stored), JsonNode.Parse($$"""{"converter":{{converter}}}""")).Should().BeTrue(stored);
        JsonNode.DeepEquals(JsonNode.Parse(updatedBody)!["response"]!["converter"], expected).Should().BeTrue(updatedBody);

        using var read = await webApi.GetAsync(ConfigRoute, TestContext.Current.CancellationToken);
        var readBody = await read.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        JsonNode.DeepEquals(JsonNode.Parse(readBody)!["response"]!["converter"], expected).Should().BeTrue(readBody);
    }

    [Theory]
    [Trait("Bug", "71310")]
    [InlineData("""{"wopi":{"enable":true}}""")]
    [InlineData("""{"converter":{}}""")]
    public async Task UpdateTenantConfig_ConverterLeftOutOrEmpty_ReachesDocsCloudThatWay(string body)
    {
        // Arrange
        string? sent = null;
        Payments.On(PaymentService.DocsCloud, "PUT", "/tenant/config", call =>
        {
            sent = call.Body;
            return PaymentServiceAnswer.Json("""{"tenantName":"Docs portal"}""");
        });

        // Act
        using var response = await new RawApiClient(_webApiClient).PutRawAsync(ConfigRoute, body, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonNode.DeepEquals(JsonNode.Parse(sent!), JsonNode.Parse(body)).Should().BeTrue(sent);
    }

    [Fact]
    [Trait("Bug", "71310")]
    public async Task UpdateTenantConfig_ConverterLimitDocsCloudRefuses_ReturnsBadRequestWithItsReason()
    {
        // Arrange
        const string reason = "converter.maxDownloadBytes must be between 1 and 524288000 bytes";
        Payments.On(PaymentService.DocsCloud, "PUT", "/tenant/config", _ => PaymentServiceAnswer.Text(HttpStatusCode.BadRequest, reason));

        // Act
        using var response = await new RawApiClient(_webApiClient).PutRawAsync(
            ConfigRoute,
            """{"converter":{"maxDownloadBytes":629145600}}""",
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonNode.Parse(body)!["error"]!["message"]!.GetValue<string>().Should().Be($"Docs Connect refused the configuration: {reason}");
    }

    [Fact]
    public async Task GetTenantQuota_ReturnsTheEditorsAndViewersOfThePeriod()
    {
        // Arrange
        Payments.On(PaymentService.DocsCloud, "GET", "/tenant/quota",
            """{"users":[{"userId":"u1","expire":"2026-12-01"},{"userId":"u2","expire":"2026-12-02"}],"usersView":[{"userId":"v1","expire":"2026-12-03"}]}""");

        // Act
        var quota = (await _docsCloudApi.GetTenantQuotaAsync(true, TestContext.Current.CancellationToken)).Response;

        // Assert
        quota.Users.Select(user => user.UserId).Should().Equal("u1", "u2");
        quota.UsersView.Select(user => user.UserId).Should().Equal("v1");
    }
}
