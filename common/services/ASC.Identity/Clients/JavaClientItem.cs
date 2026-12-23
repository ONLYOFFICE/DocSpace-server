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

namespace ASC.Identity.Clients;

/// <summary>
/// A client as the Java service keeps it in DynamoDB (<c>ClientDynamoEntity</c> and the schema of
/// <c>CoreDynamoClientRepository</c>): the same attribute names and types, so either service reads what the other wrote.
/// </summary>
public static partial class JavaClientItem
{
    public const string ClientId = "client_id";
    public const string TenantId = "tenant_id";
    public const string ClientSecret = "client_secret";
    public const string Name = "name";
    public const string Description = "description";
    public const string Logo = "logo";
    public const string AuthenticationMethods = "authentication_methods";
    public const string WebsiteUrl = "website_url";
    public const string TermsUrl = "terms_url";
    public const string PolicyUrl = "policy_url";
    public const string RedirectUris = "redirect_uris";
    public const string AllowedOrigins = "allowed_origins";
    public const string LogoutRedirectUri = "logout_redirect_uri";
    public const string Accessible = "accessible";
    public const string Enabled = "enabled";
    public const string Scopes = "scopes";
    public const string CreatedOn = "created_on";
    public const string CreatedBy = "created_by";
    public const string ModifiedOn = "modified_on";
    public const string ModifiedBy = "modified_by";

    // The names of the Java enum AuthenticationMethod: client_secret_post and none.
    private const string DefaultAuthentication = "DEFAULT_AUTHENTICATION";
    private const string PkceAuthentication = "PKCE_AUTHENTICATION";

    public static Dictionary<string, AttributeValue> ToItem(OAuthApplication application)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            [ClientId] = new() { S = application.ClientId },
            [TenantId] = new() { N = application.TenantId.ToString(CultureInfo.InvariantCulture) },
            [AuthenticationMethods] = new() { SS = application.AllowPkce ? [DefaultAuthentication, PkceAuthentication] : [DefaultAuthentication] },
            [Accessible] = new() { BOOL = application.IsPublic },
            [Enabled] = new() { BOOL = application.Enabled },
            [CreatedOn] = new() { S = FormatDate(application.CreatedOn) },
            [CreatedBy] = new() { S = application.CreatedBy.ToString() },

            // The Java mapper writes the creation when the client was never changed.
            [ModifiedOn] = new() { S = FormatDate(application.ModifiedOn ?? application.CreatedOn) },
            [ModifiedBy] = new() { S = (application.ModifiedBy ?? application.CreatedBy).ToString() }
        };

        AddString(item, ClientSecret, application.ClientSecret);
        AddString(item, Name, application.DisplayName);
        AddString(item, Description, application.Description);
        AddString(item, Logo, application.Logo);
        AddString(item, WebsiteUrl, application.WebsiteUrl);
        AddString(item, TermsUrl, application.TermsUrl);
        AddString(item, PolicyUrl, application.PolicyUrl);
        AddSet(item, RedirectUris, ReadArray(application.RedirectUris));
        AddSet(item, AllowedOrigins, ReadArray(application.AllowedOrigins));
        AddSet(item, Scopes, ReadArray(application.Permissions)
            .Where(p => p.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal))
            .Select(p => p[Permissions.Prefixes.Scope.Length..]));

        // One string with the addresses joined by commas, as the Java mapper keeps them.
        var logoutUris = ReadArray(application.PostLogoutRedirectUris);
        if (logoutUris.Count > 0)
        {
            item[LogoutRedirectUri] = new AttributeValue { S = string.Join(',', logoutUris) };
        }

        return item;
    }

    /// <summary>The application of an item; its id is the client id, the only key the Java format has.</summary>
    public static OAuthApplication FromItem(IReadOnlyDictionary<string, AttributeValue> item)
    {
        var clientId = String(item, ClientId);
        var secret = String(item, ClientSecret);
        var descriptor = ClientService.NewDescriptor(clientId, null);
        var createdOn = ParseDate(String(item, CreatedOn));
        var createdBy = Guid.Parse(String(item, CreatedBy));
        var modifiedOn = String(item, ModifiedOn);
        var modifiedBy = String(item, ModifiedBy);

        return new OAuthApplication
        {
            Id = clientId,
            ClientId = clientId,
            ClientType = descriptor.ClientType,
            ClientSecret = secret,
            EncryptedSecret = secret,
            TenantId = checked(int.Parse(item[TenantId].N, CultureInfo.InvariantCulture)),
            DisplayName = String(item, Name),
            Description = String(item, Description),
            Logo = String(item, Logo),
            WebsiteUrl = String(item, WebsiteUrl),
            TermsUrl = String(item, TermsUrl),
            PolicyUrl = String(item, PolicyUrl),
            AllowPkce = Set(item, AuthenticationMethods).Contains(PkceAuthentication),
            RedirectUris = JsonSerializer.Serialize(Set(item, RedirectUris).Order(StringComparer.Ordinal)),
            AllowedOrigins = JsonSerializer.Serialize(Set(item, AllowedOrigins).Order(StringComparer.Ordinal)),
            PostLogoutRedirectUris = JsonSerializer.Serialize(
                (String(item, LogoutRedirectUri) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
            Permissions = JsonSerializer.Serialize(descriptor.Permissions
                .Concat(Set(item, Scopes).Order(StringComparer.Ordinal).Select(s => Permissions.Prefixes.Scope + s))),
            IsPublic = Bool(item, Accessible),
            Enabled = Bool(item, Enabled),
            CreatedOn = createdOn,
            CreatedBy = createdBy,
            ModifiedOn = modifiedOn == null ? null : ParseDate(modifiedOn),

            // The modified_on read decides whether the item changed before an update writes it (DynamoClients.PutAsync).
            ConcurrencyToken = modifiedOn,
            ModifiedBy = Guid.TryParse(modifiedBy, out var by) ? by : null
        };
    }

    /// <summary>
    /// A moment as the Java service's <c>ZonedDateTime.toString()</c> writes it in UTC: the seconds left out when they and the
    /// fraction are zero, the fraction in 3, 6 or 9 digits, then <c>Z[UTC]</c>. The lists sort on these strings.
    /// </summary>
    public static string FormatDate(DateTime moment)
    {
        var utc = moment.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(moment, DateTimeKind.Utc) : moment.ToUniversalTime();
        var nanos = utc.Ticks % TimeSpan.TicksPerSecond * 100;
        var text = new StringBuilder(utc.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture));

        if (utc.Second != 0 || nanos != 0)
        {
            text.Append(':').Append(utc.Second.ToString("00", CultureInfo.InvariantCulture));
        }

        if (nanos != 0)
        {
            text.Append('.').Append(nanos % 1_000_000 == 0
                ? (nanos / 1_000_000).ToString("000", CultureInfo.InvariantCulture)
                : nanos % 1000 == 0
                    ? (nanos / 1000).ToString("000000", CultureInfo.InvariantCulture)
                    : nanos.ToString("000000000", CultureInfo.InvariantCulture));
        }

        return text.Append("Z[UTC]").ToString();
    }

    /// <summary>A Java <c>ZonedDateTime</c> string in UTC; digits past the tick are cut, so the moment is never later than the string.</summary>
    public static DateTime ParseDate(string value)
    {
        var match = DateRegex().Match(value ?? "");
        if (!match.Success)
        {
            throw new FormatException($"'{value}' is not a Java date.");
        }

        var fraction = match.Groups["fraction"].Value;
        var text = match.Groups["minutes"].Value
            + (match.Groups["seconds"].Success ? match.Groups["seconds"].Value : ":00")
            + (fraction.Length > 0 ? "." + fraction[..Math.Min(fraction.Length, 7)] : "")
            + match.Groups["offset"].Value;

        return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture).UtcDateTime;
    }

    private static void AddString(Dictionary<string, AttributeValue> item, string name, string value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            item[name] = new AttributeValue { S = value };
        }
    }

    // DynamoDB keeps no empty set: the attribute is left out, and read back as an empty one.
    private static void AddSet(Dictionary<string, AttributeValue> item, string name, IEnumerable<string> values)
    {
        var set = values.Distinct(StringComparer.Ordinal).ToList();
        if (set.Count > 0)
        {
            item[name] = new AttributeValue { SS = set };
        }
    }

    private static List<string> ReadArray(string json)
    {
        return string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<string>>(json) ?? [];
    }

    private static string String(IReadOnlyDictionary<string, AttributeValue> item, string name)
    {
        return item.TryGetValue(name, out var value) && value.NULL != true ? value.S : null;
    }

    private static List<string> Set(IReadOnlyDictionary<string, AttributeValue> item, string name)
    {
        return item.TryGetValue(name, out var value) && value.SS != null ? value.SS : [];
    }

    private static bool Bool(IReadOnlyDictionary<string, AttributeValue> item, string name)
    {
        return item.TryGetValue(name, out var value) && value.BOOL == true;
    }

    [GeneratedRegex(@"^(?<minutes>\d{4}-\d{2}-\d{2}T\d{2}:\d{2})(?<seconds>:\d{2})?(?:\.(?<fraction>\d{1,9}))?(?<offset>Z|[+-]\d{2}:\d{2})(?:\[[^\]]+\])?$")]
    private static partial Regex DateRegex();
}
