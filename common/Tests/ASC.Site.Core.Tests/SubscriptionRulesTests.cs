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

namespace ASC.Site.Core.Tests;

/// <summary>
/// <see cref="SubscriptionRules"/> and the JSON of the subscription DTOs, read and written with the web defaults of
/// ASP.NET Core as the controller does.
/// </summary>
public class SubscriptionRulesTests
{
    [Theory]
    [InlineData(false, false, UnsubscribeAction.UnsubscribeAll)]
    [InlineData(false, true, UnsubscribeAction.UnsubscribeNews)]
    [InlineData(true, true, UnsubscribeAction.Resubscribe)]
    [InlineData(true, false, UnsubscribeAction.Resubscribe)]
    public void UnsubscribeFlags_MapToTheActionOfTheSite(bool subscribe, bool newsOnly, UnsubscribeAction expected)
    {
        SubscriptionRules.GetUnsubscribeAction(subscribe, newsOnly).Should().Be(expected);
    }

    [Theory]
    [InlineData(SubscribeType.AppServer, SubscribeType.AppServer)]
    [InlineData(SubscribeType.Opensource, SubscribeType.Opensource)]
    [InlineData(SubscribeType.SecurityAlerts, SubscribeType.SecurityAlerts)]
    [InlineData(SubscribeType.SkillUpdates, SubscribeType.SkillUpdates)]
    [InlineData(SubscribeType.DesktopMobileUpdates, SubscribeType.DesktopMobileUpdates)]
    [InlineData(SubscribeType.CommunityUpdates, SubscribeType.CommunityUpdates)]
    [InlineData(null, SubscribeType.Common)]
    public void SubscribeType_IsTheListOfTheRequestOrCommon(SubscribeType? fromId, SubscribeType expected)
    {
        var request = new SubscriptionId("a@example.com", "A", fromId, IsSubscriptionRequest: true);

        SubscriptionRules.GetSubscribeType(request).Should().Be(expected);
    }

    [Fact]
    public void SubscribeType_OfAPlainAddress_IsRefused()
    {
        // The id of a login letter or of an unsubscription asked for no subscription.
        SubscriptionRules.GetSubscribeType(new SubscriptionId("a@example.com", null, null)).Should().BeNull();
    }

    [Fact]
    public void SubscribeType_OfAnUnknownList_IsRefused()
    {
        var request = new SubscriptionId("a@example.com", null, null, IsSubscriptionRequest: true, HasUnknownType: true);

        SubscriptionRules.GetSubscribeType(request).Should().BeNull();
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("Ann", "Ann")]
    [InlineData("Ann \U0001F338", "Ann ?")]
    public void FirstName_FitsTheUtf8mb3Column(string? firstName, string expected)
    {
        SubscriptionRules.NormalizeFirstName(firstName!).Should().Be(expected);
    }

    [Fact]
    public void FirstName_IsCutToTheColumnWithoutSplittingACharacter()
    {
        var name = new string('a', 63) + "\U0001F338" + "tail";

        var result = SubscriptionRules.NormalizeFirstName(name);

        result.Should().Be(new string('a', 63) + "?");
        result.Length.Should().Be(DbTemplateSubscribe.FirstNameMaxLength);
        SubscriptionRules.NormalizeFirstName(new string('b', 70)).Should().Be(new string('b', 64));
    }

    [Fact]
    public void SubscribeRequest_IgnoresATypeInTheBody()
    {
        // The list comes from the id only; a type the body still carries does not fail the binding.
        var request = JsonSerializer.Deserialize<SubscribeRequestDto>("""{"unsubscribeId":"id","type":"AppServer"}""", JsonSerializerOptions.Web);

        request.Should().Be(new SubscribeRequestDto("id"));
    }

    [Fact]
    public void UnsubscribeRequest_WithoutFlags_LeavesThemNull()
    {
        // The controller answers 400 then, rather than reading a missing flag as false (a full unsubscription).
        var request = JsonSerializer.Deserialize<UnsubscribeRequestDto>("""{"UnsubscribeId":"id"}""", JsonSerializerOptions.Web);

        request.Should().Be(new UnsubscribeRequestDto("id", null, null));
    }

    [Fact]
    public void Responses_AreWrittenAsTheSiteExpects()
    {
        JsonSerializer.Serialize(new UnsubscribeResponseDto("user@example.com"), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com"}""");

        JsonSerializer.Serialize(new SubscribeResponseDto("user@example.com", SubscribeType.Common, SubscribeResult.Added), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"Common","result":"added"}""");

        JsonSerializer.Serialize(new SubscribeResponseDto("user@example.com", SubscribeType.AppServer, SubscribeResult.Updated), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"AppServer","result":"updated"}""");

        JsonSerializer.Serialize(new SubscribeResponseDto("user@example.com", SubscribeType.SecurityAlerts, SubscribeResult.Added), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"SecurityAlerts","result":"added"}""");

        JsonSerializer.Serialize(new SubscribeResponseDto("user@example.com", SubscribeType.SkillUpdates, SubscribeResult.Added), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"SkillUpdates","result":"added"}""");

        JsonSerializer.Serialize(new SubscribeResponseDto("user@example.com", SubscribeType.DesktopMobileUpdates, SubscribeResult.Added), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"DesktopMobileUpdates","result":"added"}""");

        JsonSerializer.Serialize(new SubscribeResponseDto("user@example.com", SubscribeType.CommunityUpdates, SubscribeResult.Added), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"CommunityUpdates","result":"added"}""");
    }

    [Theory]
    [InlineData("user@example.com", "user@example.com")]
    [InlineData("  User@Example.COM  ", "user@example.com")]
    public void StatusEmail_IsTrimmedAndLowercased(string email, string expected)
    {
        SubscriptionRules.NormalizeEmail(email).Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not an address")]
    [InlineData("u\U0001F338@example.com")]
    public void StatusEmail_ThatIsNoAddress_IsRefused(string? email)
    {
        SubscriptionRules.NormalizeEmail(email!).Should().BeNull();
    }

    [Fact]
    public void StatusEmail_LongerThanTheColumn_IsRefused()
    {
        var longest = new string('a', 88) + "@example.com";
        longest.Length.Should().Be(DbTemplateUnsubscribe.EmailMaxLength);

        SubscriptionRules.NormalizeEmail(longest).Should().Be(longest);
        SubscriptionRules.NormalizeEmail("a" + longest).Should().BeNull();
    }

    [Theory]
    [InlineData(SubscribeType.Common)]
    [InlineData(SubscribeType.AppServer)]
    [InlineData(SubscribeType.Opensource)]
    [InlineData(SubscribeType.SecurityAlerts)]
    [InlineData(SubscribeType.SkillUpdates)]
    [InlineData(SubscribeType.DesktopMobileUpdates)]
    [InlineData(SubscribeType.CommunityUpdates)]
    public void StatusType_OfAList_IsKnown(SubscribeType type)
    {
        SubscriptionRules.IsKnownType(type).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(7)]
    [InlineData(99)]
    public void StatusType_MissingOrOfNoList_IsUnknown(int? type)
    {
        SubscriptionRules.IsKnownType((SubscribeType?)type).Should().BeFalse();
    }

    [Theory]
    [InlineData("""{"email":"user@example.com","type":4}""", SubscribeType.SkillUpdates)]
    [InlineData("""{"email":"user@example.com","type":"SkillUpdates"}""", SubscribeType.SkillUpdates)]
    [InlineData("""{"email":"user@example.com","type":"skillUpdates"}""", SubscribeType.SkillUpdates)]
    [InlineData("""{"email":"user@example.com","type":" SKILLUPDATES "}""", SubscribeType.SkillUpdates)]
    [InlineData("""{"email":"user@example.com","type":5}""", SubscribeType.DesktopMobileUpdates)]
    [InlineData("""{"email":"user@example.com","type":"DesktopMobileUpdates"}""", SubscribeType.DesktopMobileUpdates)]
    [InlineData("""{"email":"user@example.com","type":6}""", SubscribeType.CommunityUpdates)]
    [InlineData("""{"email":"user@example.com","type":"CommunityUpdates"}""", SubscribeType.CommunityUpdates)]
    public void StatusRequest_TakesTheListByNumberOrName(string json, SubscribeType expected)
    {
        var request = JsonSerializer.Deserialize<SubscriptionStatusRequestDto>(json, JsonSerializerOptions.Web);

        request.Should().Be(new SubscriptionStatusRequestDto("user@example.com", expected));
    }

    [Theory]
    [InlineData("""{"email":"user@example.com"}""")]
    [InlineData("""{"email":"user@example.com","type":null}""")]
    [InlineData("""{"email":"user@example.com","type":"Unknown"}""")]
    [InlineData("""{"email":"user@example.com","type":"AppServer, Opensource"}""")]
    [InlineData("""{"email":"user@example.com","type":"Common, SkillUpdates"}""")]
    [InlineData("""{"email":"user@example.com","type":"AppServer, SkillUpdates"}""")]
    [InlineData("""{"email":"user@example.com","type":"Opensource, SkillUpdates"}""")]
    [InlineData("""{"email":"user@example.com","type":"4"}""")]
    [InlineData("""{"email":"user@example.com","type":4.5}""")]
    [InlineData("""{"email":"user@example.com","type":10000000000}""")]
    [InlineData("""{"email":"user@example.com","type":true}""")]
    [InlineData("""{"type":[4],"email":"user@example.com"}""")]
    [InlineData("""{"type":{"name":"SkillUpdates"},"email":"user@example.com"}""")]
    public void StatusRequest_WithoutAListItCanRead_LeavesTheTypeNull(string json)
    {
        // The action refuses a null list with 400. The address after an array or an object is read too: the converter
        // skips the whole value.
        var request = JsonSerializer.Deserialize<SubscriptionStatusRequestDto>(json, JsonSerializerOptions.Web);

        request.Should().Be(new SubscriptionStatusRequestDto("user@example.com", null));
    }

    [Fact]
    public void StatusRequest_WithANumberOfNoList_BindsThatNumber()
    {
        // The converter reads any whole number that fits an int, so the action checks the value itself (IsKnownType).
        var request = JsonSerializer.Deserialize<SubscriptionStatusRequestDto>("""{"email":"user@example.com","type":99}""", JsonSerializerOptions.Web);

        request!.Type.Should().Be((SubscribeType)99);
        SubscriptionRules.IsKnownType(request.Type).Should().BeFalse();
    }

    [Fact]
    public void EnumConverterOfTheList_CombinesAListOfNames()
    {
        // Characterization of JsonStringEnumConverter, the converter of SubscribeType itself: it reads "a, b" as the
        // members combined, so 1 | 2 answers for SecurityAlerts. The status request reads its list with
        // SubscribeTypeRequestConverter instead.
        JsonSerializer.Deserialize<SubscribeType>("\"AppServer, Opensource\"", JsonSerializerOptions.Web)
            .Should().Be(SubscribeType.SecurityAlerts);
    }

    [Fact]
    public void StatusResponse_IsWrittenAsTheSiteExpects()
    {
        JsonSerializer.Serialize(new SubscriptionStatusResponseDto("user@example.com", SubscribeType.SkillUpdates, true, false), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"SkillUpdates","subscribed":true,"unsubscribed":false}""");

        JsonSerializer.Serialize(new SubscriptionStatusResponseDto("user@example.com", SubscribeType.DesktopMobileUpdates, true, false), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"DesktopMobileUpdates","subscribed":true,"unsubscribed":false}""");

        JsonSerializer.Serialize(new SubscriptionStatusResponseDto("user@example.com", SubscribeType.CommunityUpdates, true, false), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"CommunityUpdates","subscribed":true,"unsubscribed":false}""");

        JsonSerializer.Serialize(new SubscriptionStatusResponseDto("user@example.com", SubscribeType.Common, false, true), JsonSerializerOptions.Web)
            .Should().Be("""{"email":"user@example.com","type":"Common","subscribed":false,"unsubscribed":true}""");
    }
}
