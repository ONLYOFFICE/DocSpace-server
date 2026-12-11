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

using ASC.Identity.ApiModels.ResponseDto;
using ASC.Identity.Clients;

using FluentAssertions;

namespace ASC.Identity.Tests.Clients;

/// <summary>The paging parameters of the lists and the order of the scope catalogue. No host, no database.</summary>
public class PagingTests
{
    [Theory]
    [InlineData("1", 1)]
    [InlineData("50", 50)]
    public void Limit_Is1To50(string value, int expected)
    {
        PageRequest.Limit(value).Should().Be(expected);
    }

    [Theory]
    [InlineData("0", "limit must be at least 1")]
    [InlineData("-1", "limit must be at least 1")]
    [InlineData("51", "limit must be at most 50")]
    public void LimitOutOfRange_IsAFieldError(string value, string message)
    {
        var problem = FluentActions.Invoking(() => PageRequest.Limit(value)).Should().Throw<IdentityProblemException>().Which;

        problem.Status.Should().Be(400);
        problem.Message.Should().Be("Validation failed");
        problem.Errors.Should().ContainSingle().Which.Should().BeEquivalentTo(new FieldErrorDto { Field = "limit", Code = "ErrorName", Message = message });
    }

    [Theory]
    [InlineData("1.5", "Invalid value for parameter 'limit'")]
    [InlineData("many", "Invalid value for parameter 'limit'")]
    [InlineData("", "Required request parameter 'limit' for method parameter type int is not present")]
    [InlineData(null, "Required request parameter 'limit' for method parameter type int is not present")]
    public void LimitThatIsNotANumber_OrMissingWhereRequired_Is400WithoutFieldErrors(string? value, string detail)
    {
        var problem = FluentActions.Invoking(() => PageRequest.Limit(value!)).Should().Throw<IdentityProblemException>().Which;

        problem.Status.Should().Be(400);
        problem.Message.Should().Be(detail);
        problem.Errors.Should().BeNull();
    }

    [Fact]
    public void MissingLimit_IsTheDefault_WhereOneIsGiven()
    {
        PageRequest.Limit(null!, 30).Should().Be(30);
        FluentActions.Invoking(() => PageRequest.Limit("51", 30)).Should().Throw<IdentityProblemException>();
    }

    [Theory]
    [InlineData("2026-12-11T14:30:00Z")]
    [InlineData("2026-12-11T17:30:00+03:00")]
    [InlineData("2026-12-11T14:30:00")]
    public void Moment_IsReadAsUtc(string value)
    {
        var moment = PageRequest.Moment(value, "last_created_on");

        moment.Should().Be(new DateTime(2026, 12, 11, 14, 30, 0, DateTimeKind.Utc));
        moment!.Value.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Moment_IsNullWhenNotSent_And400WhenNotADateTime()
    {
        PageRequest.Moment(null!, "last_created_on").Should().BeNull();
        FluentActions.Invoking(() => PageRequest.Moment("yesterday", "last_created_on")).Should().Throw<IdentityProblemException>()
            .Which.Message.Should().Be("Invalid value for parameter 'last_created_on'");
    }

    [Fact]
    public void Scopes_AreOrderedByNameWithoutCase_OpenIdLast()
    {
        var ordered = ScopeService.Order(new[] { "rooms:read", "openid", "Files:write", "accounts:read", "files:read" }.Select(n => new ScopeDto { Name = n }));

        ordered.Select(s => s.Name).Should().Equal("accounts:read", "files:read", "Files:write", "rooms:read", "openid");
    }
}
