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
/// Data annotation coverage for the DocsCloud tenant configuration a portal owner can write through
/// PUT api/2.0/settings/docscloud/tenant/config. The validation runs the same way MVC runs it on the bound
/// model, so a rule that throws here answers 500 there instead of rejecting the request with 400.
/// </summary>
public class DocsCloudConfigValidationTests
{
    private const long MaxFileSizeLimit = 209715200;
    private const int MaxStringLength = 255;

    /// <summary>
    /// Every string the configuration carries, with the type it lives on. The property names are distinct across
    /// those types, so one name identifies both the model to build and the member the error must point at.
    /// </summary>
    public static TheoryData<string> LengthLimitedFields =>
    [
        nameof(DocsCloudConfig.TenantName),
        nameof(DocsCloudSecurityConfig.Secret),
        nameof(DocsCloudSecurityConfig.Header),
        nameof(DocsCloudIpFilterRule.Address)
    ];

    /// <summary>
    /// A file size limit above <see cref="int.MaxValue"/> used to be declared with the int overload of
    /// <see cref="RangeAttribute"/>, whose conversion overflowed on a long value — the attribute threw instead of
    /// reporting a validation error, so the request failed with 500 Internal Server Error. The range now matches
    /// the property type and the value is simply rejected.
    /// </summary>
    [Fact]
    [Trait("Bug", "83326")]
    public void FileSizeLimit_AboveInt32Range_IsRejectedInsteadOfThrowing()
    {
        Validate(9999999999).Should().ContainSingle()
            .Which.MemberNames.Should().Contain(nameof(DocsCloudServerConfig.FileSizeLimit));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(104857600)]
    [InlineData(MaxFileSizeLimit)]
    public void FileSizeLimit_WithinTheAllowedRange_IsAccepted(long fileSizeLimit)
    {
        Validate(fileSizeLimit).Should().BeEmpty();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(MaxFileSizeLimit + 1)]
    [InlineData(long.MaxValue)]
    public void FileSizeLimit_OutsideTheAllowedRange_IsRejected(long fileSizeLimit)
    {
        Validate(fileSizeLimit).Should().ContainSingle()
            .Which.MemberNames.Should().Contain(nameof(DocsCloudServerConfig.FileSizeLimit));
    }

    /// <summary>
    /// The upper bound of a converter limit is a setting of DocsCloud, so only a value that is no size at all is
    /// rejected here.
    /// </summary>
    [Theory]
    [Trait("Bug", "71310")]
    [InlineData(null)]
    [InlineData(1L)]
    [InlineData(long.MaxValue)]
    public void ConverterLimit_UnsetOrPositive_IsAccepted(long? limit)
    {
        Validate(new DocsCloudConverterConfig { MaxDownloadBytes = limit }).Should().BeEmpty();
        Validate(InputLimits(limit)).Should().BeEmpty();
    }

    [Theory]
    [Trait("Bug", "71310")]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void ConverterLimit_BelowOne_IsRejected(long limit)
    {
        Validate(new DocsCloudConverterConfig { MaxDownloadBytes = limit }).Should().ContainSingle()
            .Which.MemberNames.Should().Contain(nameof(DocsCloudConverterConfig.MaxDownloadBytes));

        Validate(InputLimits(limit)).SelectMany(r => r.MemberNames).Should().BeEquivalentTo(
            nameof(DocsCloudInputLimitsConfig.Document),
            nameof(DocsCloudInputLimitsConfig.Spreadsheet),
            nameof(DocsCloudInputLimitsConfig.Presentation),
            nameof(DocsCloudInputLimitsConfig.Diagram));
    }

    /// <summary>
    /// None of the strings the configuration carries had a length rule, so an arbitrarily long tenant name, secret,
    /// header name or IP filter address was accepted and forwarded to DocsCloud. They are now capped.
    /// </summary>
    [Theory]
    [Trait("Bug", "83327")]
    [MemberData(nameof(LengthLimitedFields))]
    public void StringField_LongerThanTheLimit_IsRejected(string field)
    {
        Validate(field, MaxStringLength + 1).Should().ContainSingle()
            .Which.MemberNames.Should().Contain(field);
    }

    [Theory]
    [MemberData(nameof(LengthLimitedFields))]
    public void StringField_AtTheLimit_IsAccepted(string field)
    {
        Validate(field, MaxStringLength).Should().BeEmpty();
    }

    private static DocsCloudInputLimitsConfig InputLimits(long? limit)
    {
        return new DocsCloudInputLimitsConfig { Document = limit, Spreadsheet = limit, Presentation = limit, Diagram = limit };
    }

    private static List<ValidationResult> Validate(long fileSizeLimit)
    {
        return Validate(new DocsCloudServerConfig { FileSizeLimit = fileSizeLimit });
    }

    private static List<ValidationResult> Validate(string field, int length)
    {
        var value = new string('a', length);

        return Validate(field switch
        {
            nameof(DocsCloudConfig.TenantName) => new DocsCloudConfig { TenantName = value },
            nameof(DocsCloudSecurityConfig.Secret) => new DocsCloudSecurityConfig { Secret = value },
            nameof(DocsCloudSecurityConfig.Header) => new DocsCloudSecurityConfig { Header = value },
            nameof(DocsCloudIpFilterRule.Address) => new DocsCloudIpFilterRule { Address = value },
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown configuration field")
        });
    }

    /// <summary>
    /// Validates one configuration object the way MVC validates a bound model: every property, attribute by
    /// attribute. MVC additionally walks into nested objects and collection items, which is how these rules are
    /// reached from the request body.
    /// </summary>
    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);

        return results;
    }
}
