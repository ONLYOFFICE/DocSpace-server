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

using Amazon.DynamoDBv2.Model;

using ASC.Identity.Clients;
using ASC.Identity.Core.EF.Model;

using FluentAssertions;

namespace ASC.Identity.Tests.Clients;

/// <summary>The client item of the DynamoDB table in the Java format (ClientDynamoEntity, CoreDynamoClientRepository).</summary>
public class JavaClientItemTests
{
    private static readonly Guid _creator = Guid.Parse("4a515a15-d4d6-4b8e-828e-e0586f18f3a3");
    private static readonly Guid _editor = Guid.Parse("66faa6e4-f133-11ea-b126-00ffeec8b4ef");

    /// <summary>An item as the Java mapper toDynamoEntity writes it: names, types, the Java date strings, the enum names.</summary>
    private static Dictionary<string, AttributeValue> JavaItem() => new()
    {
        ["client_id"] = new() { S = "9b2e1f40-3a7c-4d5e-8f60-1a2b3c4d5e6f" },
        ["tenant_id"] = new() { N = "7" },
        ["client_secret"] = new() { S = "6zIv2SfqhuaHfzvHKQ4Ob6pO735yYKFYcTVmpK4snKFOClj8dqXFO0k2Geq0e7yYGEIU/sTJ1BVnsa9CVzp6kSUIaiTJdBn7tkM+fdseqAo=" },
        ["name"] = new() { S = "Reports" },
        ["description"] = new() { S = "Monthly reports" },
        ["logo"] = new() { S = "data:image/png;base64,iVBORw0KGgo=" },
        ["authentication_methods"] = new() { SS = ["DEFAULT_AUTHENTICATION", "PKCE_AUTHENTICATION"] },
        ["website_url"] = new() { S = "https://reports.example.com" },
        ["terms_url"] = new() { S = "https://reports.example.com/terms" },
        ["policy_url"] = new() { S = "https://reports.example.com/policy" },
        ["redirect_uris"] = new() { SS = ["https://reports.example.com/cb", "https://app.example.com/cb"] },
        ["allowed_origins"] = new() { SS = ["https://reports.example.com"] },
        ["logout_redirect_uri"] = new() { S = "https://reports.example.com/out" },
        ["accessible"] = new() { BOOL = true },
        ["enabled"] = new() { BOOL = false },
        ["scopes"] = new() { SS = ["files:read", "accounts:read"] },
        ["created_on"] = new() { S = "2026-11-02T08:41:07.531912Z[UTC]" },
        ["created_by"] = new() { S = _creator.ToString() },
        ["modified_on"] = new() { S = "2026-11-03T09:00Z[UTC]" },
        ["modified_by"] = new() { S = _editor.ToString() }
    };

    [Fact]
    public void ItemTheJavaServiceWrote_IsReadAsTheApplication()
    {
        var application = JavaClientItem.FromItem(JavaItem());

        application.Id.Should().Be("9b2e1f40-3a7c-4d5e-8f60-1a2b3c4d5e6f");
        application.ClientId.Should().Be(application.Id);
        application.TenantId.Should().Be(7);
        application.ClientSecret.Should().StartWith("6zIv2Sfq");
        application.EncryptedSecret.Should().Be(application.ClientSecret);
        application.DisplayName.Should().Be("Reports");
        application.Description.Should().Be("Monthly reports");
        application.Logo.Should().Be("data:image/png;base64,iVBORw0KGgo=");
        application.WebsiteUrl.Should().Be("https://reports.example.com");
        application.TermsUrl.Should().Be("https://reports.example.com/terms");
        application.PolicyUrl.Should().Be("https://reports.example.com/policy");
        application.AllowPkce.Should().BeTrue();
        application.RedirectUris.Should().Be("""["https://app.example.com/cb","https://reports.example.com/cb"]""");
        application.AllowedOrigins.Should().Be("""["https://reports.example.com"]""");
        application.PostLogoutRedirectUris.Should().Be("""["https://reports.example.com/out"]""");
        application.Permissions.Should().Contain("\"scp:accounts:read\"").And.Contain("\"scp:files:read\"").And.Contain("\"ept:token\"");
        application.IsPublic.Should().BeTrue();
        application.Enabled.Should().BeFalse();
        application.CreatedOn.Should().Be(new DateTime(2026, 11, 2, 8, 41, 7, DateTimeKind.Utc).AddTicks(5319120));
        application.CreatedBy.Should().Be(_creator);
        application.ModifiedOn.Should().Be(new DateTime(2026, 11, 3, 9, 0, 0, DateTimeKind.Utc));
        application.ModifiedBy.Should().Be(_editor);
    }

    [Fact]
    public void ItemTheJavaServiceWrote_IsWrittenBackAsItWas()
    {
        var item = JavaClientItem.ToItem(JavaClientItem.FromItem(JavaItem()));

        Describe(item).Should().BeEquivalentTo(Describe(JavaItem()));
    }

    [Fact]
    public void NewApplication_IsWrittenWithTheJavaTypes_TheCreationAsItsChange_AndNoEmptySet()
    {
        var application = new OAuthApplication
        {
            ClientId = "c1",
            TenantId = 12,
            DisplayName = "App",
            RedirectUris = """["https://a.example/cb"]""",
            Permissions = """["ept:token","scp:files:read"]""",
            AllowedOrigins = "[]",
            IsPublic = true,
            Enabled = true,
            CreatedOn = new DateTime(2026, 12, 14, 10, 15, 30, DateTimeKind.Utc).AddTicks(1234560),
            CreatedBy = _creator
        };

        var item = JavaClientItem.ToItem(application);

        Describe(item).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["client_id"] = "S:c1",
            ["tenant_id"] = "N:12",
            ["name"] = "S:App",
            ["authentication_methods"] = "SS:DEFAULT_AUTHENTICATION",
            ["redirect_uris"] = "SS:https://a.example/cb",
            ["scopes"] = "SS:files:read",
            ["accessible"] = "BOOL:True",
            ["enabled"] = "BOOL:True",
            ["created_on"] = "S:2026-12-14T10:15:30.123456Z[UTC]",
            ["created_by"] = "S:" + _creator,
            ["modified_on"] = "S:2026-12-14T10:15:30.123456Z[UTC]",
            ["modified_by"] = "S:" + _creator
        });
    }

    /// <summary>The strings of Java's ZonedDateTime.toString() in UTC, which the indexes sort on.</summary>
    [Theory]
    [InlineData(0, "2026-12-14T10:15:30Z[UTC]")]
    [InlineData(1_230_000, "2026-12-14T10:15:30.123Z[UTC]")]
    [InlineData(1_234_560, "2026-12-14T10:15:30.123456Z[UTC]")]
    [InlineData(1_234_567, "2026-12-14T10:15:30.123456700Z[UTC]")]
    [InlineData(1, "2026-12-14T10:15:30.000000100Z[UTC]")]
    public void Date_IsWrittenAsTheJavaString(long ticks, string expected)
    {
        JavaClientItem.FormatDate(new DateTime(2026, 12, 14, 10, 15, 30, DateTimeKind.Utc).AddTicks(ticks)).Should().Be(expected);
    }

    [Fact]
    public void Date_WithoutSecondsAndFraction_LeavesTheSecondsOut_AsJavaDoes()
    {
        JavaClientItem.FormatDate(new DateTime(2026, 12, 14, 10, 15, 0, DateTimeKind.Utc)).Should().Be("2026-12-14T10:15Z[UTC]");
        JavaClientItem.FormatDate(new DateTime(2026, 12, 14, 10, 15, 0, 500, DateTimeKind.Utc)).Should().Be("2026-12-14T10:15:00.500Z[UTC]");
    }

    [Theory]
    [InlineData("2026-12-14T10:15:30.123456Z[UTC]", 1_234_560)]
    [InlineData("2026-12-14T10:15:30.123456789Z[UTC]", 1_234_567)]
    [InlineData("2026-12-14T10:15:30Z", 0)]
    [InlineData("2026-12-14T13:15:30+03:00[Europe/Moscow]", 0)]
    public void JavaString_IsReadInUtc_DigitsPastTheTickCut(string value, long ticks)
    {
        JavaClientItem.ParseDate(value).Should().Be(new DateTime(2026, 12, 14, 10, 15, 30, DateTimeKind.Utc).AddTicks(ticks));
    }

    [Fact]
    public void JavaString_WithoutSeconds_IsReadAtTheMinute()
    {
        JavaClientItem.ParseDate("2026-11-03T09:00Z[UTC]").Should().Be(new DateTime(2026, 11, 3, 9, 0, 0, DateTimeKind.Utc));
        FluentActions.Invoking(() => JavaClientItem.ParseDate("03.11.2026")).Should().Throw<FormatException>();
    }

    private static Dictionary<string, string> Describe(Dictionary<string, AttributeValue> item)
    {
        return item.ToDictionary(p => p.Key, p => p.Value switch
        {
            { SS: not null } v => "SS:" + string.Join(",", v.SS.Order(StringComparer.Ordinal)),
            { BOOL: not null } v => "BOOL:" + v.BOOL,
            { N: not null } v => "N:" + v.N,
            var v => "S:" + v.S
        });
    }
}
