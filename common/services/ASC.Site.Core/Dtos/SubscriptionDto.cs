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

namespace ASC.Site.Core.Dtos;

/// <summary>The body of <c>POST /subscription/unsubscribe</c>.</summary>
/// <param name="UnsubscribeId">The id from the link of a letter: an <c>emailKey</c> of <c>/key/generate</c> or an <c>unsubscribeId</c> of <c>/key/generateunsubscribeid</c>.</param>
/// <param name="Subscribe"><see langword="true"/> to subscribe the address to the marketing letters again, <see langword="false"/> to unsubscribe it.</param>
/// <param name="NewsOnly">With <c>Subscribe = false</c>: <see langword="true"/> unsubscribes from the marketing letters only; <see langword="false"/> also marks the address's DocSpace accounts in the EU and US regions as not activated, which stops the DocSpace letters that require an activated account; letters a portal sends to its cached user list may still arrive for up to 20 minutes.</param>
public record UnsubscribeRequestDto(string UnsubscribeId, bool? Subscribe, bool? NewsOnly);

/// <summary>The answer of <c>POST /subscription/unsubscribe</c>.</summary>
/// <param name="Email">The address the id holds, lowercased; the site shows it on the page.</param>
public record UnsubscribeResponseDto(string Email);

/// <summary>The body of <c>POST /subscription/subscribe</c>.</summary>
/// <param name="UnsubscribeId">The id from the confirmation letter: an <c>unsubscribeId</c> of <c>/key/generateunsubscribeid</c> whose data is the JSON <c>{email, firstname, type}</c>; the list is its <c>type</c>.</param>
public record SubscribeRequestDto(string UnsubscribeId);

/// <summary>The answer of <c>POST /subscription/subscribe</c>.</summary>
/// <param name="Email">The address the id holds, lowercased.</param>
/// <param name="Type">The list the subscription was written for.</param>
/// <param name="Result">Whether the subscription was added or was already there.</param>
public record SubscribeResponseDto(string Email, SubscribeType Type, SubscribeResult Result);

/// <summary>The body of <c>POST /subscription/status</c>.</summary>
/// <param name="Email">The address to look up, such as <c>user@example.com</c>.</param>
/// <param name="Type">The list, by its name (<c>SkillUpdates</c>) or its number (<c>4</c>).</param>
public record SubscriptionStatusRequestDto(string Email, [property: JsonConverter(typeof(SubscribeTypeRequestConverter))] SubscribeType? Type);

/// <summary>
/// Reads the list of a status request: a JSON number as it is, or a string that is the name of a member, in any case
/// and with spaces around it. Anything else reads as <see langword="null"/>, which the action refuses with 400: a
/// list of names such as <c>"AppServer, Opensource"</c>, which <see cref="JsonStringEnumConverter{TEnum}"/> would
/// combine into another member, a number in a string, a fraction, <c>true</c>, an object.
/// A number that names no list is read too; <see cref="SubscriptionRules.IsKnownType"/> refuses it.
/// </summary>
public sealed class SubscribeTypeRequestConverter : JsonConverter<SubscribeType?>
{
    private static readonly SubscribeType[] _members = Enum.GetValues<SubscribeType>();

    public override SubscribeType? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                return reader.TryGetInt32(out var number) ? (SubscribeType)number : null;
            case JsonTokenType.String:
                var name = reader.GetString()?.Trim();

                foreach (var member in _members)
                {
                    if (string.Equals(member.ToString(), name, StringComparison.OrdinalIgnoreCase))
                    {
                        return member;
                    }
                }

                return null;
            default:
                // A converter gets the whole value, so an object or an array is skipped here.
                reader.Skip();

                return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, SubscribeType? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value.Value.ToString());
        }
    }
}

/// <summary>The answer of <c>POST /subscription/status</c>.</summary>
/// <param name="Email">The address that was looked up, trimmed and lowercased.</param>
/// <param name="Type">The list that was looked up.</param>
/// <param name="Subscribed">Whether the address confirmed a subscription to this list.</param>
/// <param name="Unsubscribed">Whether the address is in <c>template_unsubscribe</c>: it asked for no marketing letters, whatever the list.</param>
public record SubscriptionStatusResponseDto(string Email, SubscribeType Type, bool Subscribed, bool Unsubscribed);

/// <summary>What <c>POST /subscription/subscribe</c> did.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SubscribeResult>))]
public enum SubscribeResult
{
    /// <summary>The subscription was written.</summary>
    [JsonStringEnumMemberName("added")]
    Added,

    /// <summary>The subscription was already there; the address was removed from the unsubscribed list.</summary>
    [JsonStringEnumMemberName("updated")]
    Updated
}

/// <summary>
/// The mailing list of a subscription, stored as the <c>type</c> column of <c>template_subscribe</c>.
/// The names and values are the ones the site uses.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<SubscribeType>))]
public enum SubscribeType
{
    Common = 0,
    AppServer = 1,
    Opensource = 2,
    SecurityAlerts = 3,
    SkillUpdates = 4,
    DesktopMobileUpdates = 5,
    CommunityUpdates = 6
}
