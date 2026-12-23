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
/// The dates in the answers of ASC.ApiSystem are written with the Z of UTC: the Go and Java SDKs cannot read a
/// `date-time` without a zone. MySQL gives a stored date back without a kind, and a date written so has no zone.
/// </summary>
public class ApiSystemAnswerDateTests
{
    private const string Written = "2026-03-04T05:06:07Z";

    // what Startup of ASC.ApiSystem sets on top of the defaults of the framework
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly DateTime _utc = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

    /// <summary>
    /// The same moment without a kind, as UTC, and as the local time of the host, which is how the JSON reader gives a
    /// date with an offset.
    /// </summary>
    public static TheoryData<DateTimeKind> Kinds => [DateTimeKind.Unspecified, DateTimeKind.Utc, DateTimeKind.Local];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Portal_Dates_AreWrittenInUtc(DateTimeKind kind)
    {
        var settings = new WizardSettings { LastModified = Date(kind) };
        var portal = new TenantResponseDto
        {
            Created = Date(kind),
            WizardSettings = TenantWizardSettingsDtoMapper.Map(settings),
            Domain = "",
            Industry = TenantIndustry.Other,
            Language = "",
            Name = "",
            OwnerId = Guid.Empty,
            PortalName = "",
            Status = "",
            TenantId = 1,
            TimeZoneId = "",
            TimeZoneName = "",
            CustomQuota = 0
        };

        var json = Serialize(portal);

        json["created"]!.GetValue<string>().Should().Be(Written);
        json["wizardSettings"]!["lastModified"]!.GetValue<string>().Should().Be(Written);
        settings.LastModified.Kind.Should().Be(kind, "the cached settings stay as they are");
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void LicenseQuota_Dates_AreWrittenInUtc(DateTimeKind kind)
    {
        var quota = new Dictionary<string, DateTime> { ["user"] = Date(kind) };
        var license = new License { StartDate = Date(kind), DueDate = Date(kind) };

        var json = Serialize(new LicenseQuotaResponseDto(quota, DocumentServerLicenseDtoMapper.Map(license), 1, 0, 1, true));

        json["userQuota"]!["user"]!.GetValue<string>().Should().Be(Written);
        json["license"]!["start_date"]!.GetValue<string>().Should().Be(Written);
        json["license"]!["end_date"]!.GetValue<string>().Should().Be(Written);
        quota["user"].Kind.Should().Be(kind, "the cached answer of the editing service stays as it is");
    }

    /// <summary>
    /// The premise of this class: the serializer writes the zone of a date by its kind.
    /// </summary>
    [Fact]
    public void Serializer_DateWithoutAKind_IsWrittenWithoutAZone()
    {
        JsonSerializer.Serialize(Date(DateTimeKind.Unspecified), _options).Should().Be("\"2026-03-04T05:06:07\"");
        JsonSerializer.Serialize(_utc, _options).Should().Be($"\"{Written}\"");
    }

    /// <summary>
    /// A new date in an answer has to be added to the tests above.
    /// </summary>
    [Fact]
    public void Answers_HoldNoOtherDates()
    {
        var dates = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<Type>();

        foreach (var answer in ApiSystemAnswerTypeTests.Answers)
        {
            CollectDates(answer.Data.Item2, dates, seen);
        }

        dates.Should().Equal(
            "DocumentServerLicenseDto.DueDate",
            "DocumentServerLicenseDto.StartDate",
            "LicenseQuotaResponseDto.UserQuota",
            "TenantResponseDto.Created",
            "TenantWizardSettingsDto.LastModified");
    }

    private static void CollectDates(Type type, SortedSet<string> dates, HashSet<Type> seen)
    {
        if (type.Namespace != "ASC.ApiSystem.Models" && type.Namespace != "ASC.ApiSystem.Classes" || !seen.Add(type))
        {
            return;
        }

        foreach (var property in type.GetProperties())
        {
            var held = property.PropertyType.IsGenericType ? property.PropertyType.GetGenericArguments() : [property.PropertyType];

            if (held.Any(part => part == typeof(DateTime) || part == typeof(DateTimeOffset)))
            {
                dates.Add($"{type.Name}.{property.Name}");
            }

            foreach (var part in held)
            {
                CollectDates(part, dates, seen);
            }
        }
    }

    private static DateTime Date(DateTimeKind kind)
    {
        return kind == DateTimeKind.Local ? _utc.ToLocalTime() : DateTime.SpecifyKind(_utc, kind);
    }

    private static JsonNode Serialize<T>(T answer)
    {
        return JsonNode.Parse(JsonSerializer.Serialize(answer, _options))!;
    }
}
