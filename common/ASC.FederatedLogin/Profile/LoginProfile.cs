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

namespace ASC.FederatedLogin.Profile;

[DebuggerDisplay("{DisplayName} ({Id})")]
public class LoginProfile
{
    public string LinkId { get; init; }

    public LoginProfile() { }

    public LoginProfile([NotNull] string serialized, string linkId = null)
    {
        ArgumentNullException.ThrowIfNull(serialized);

        _fields = Parse(serialized);
        LinkId = linkId;
    }

    public LoginProfile(Exception e)
    {
        AuthorizationError = e.Message;
    }

    public string Id
    {
        get => GetField(WellKnownFields.Id);
        internal init
        {
            // The id is a key: HashId is taken from it. A separator of the serialized form is not replaced in an id
            // that is set, as in the other fields, because two ids would then be one. A stored text is not read
            // through here (Parse).
            if (value != null && value.AsSpan().IndexOfAny(PairSeparator, KeyValueSeparator) >= 0)
            {
                throw new ArgumentException("The id of a profile holds a character it cannot be kept with.", nameof(value));
            }

            SetField(WellKnownFields.Id, value);
        }
    }

    public string Link
    {
        get => GetField(WellKnownFields.Link);
        internal set => SetField(WellKnownFields.Link, value);
    }

    public string Name
    {
        get => GetField(WellKnownFields.Name);
        internal init => SetField(WellKnownFields.Name, value);
    }

    public string DisplayName
    {
        get => GetField(WellKnownFields.DisplayName);
        internal set => SetField(WellKnownFields.DisplayName, value);
    }

    public string EMail
    {
        get => GetField(WellKnownFields.Email);
        internal set => SetField(WellKnownFields.Email, value);
    }

    public string Avatar
    {
        get => GetField(WellKnownFields.Avatar);
        internal init => SetField(WellKnownFields.Avatar, value);
    }

    public string Gender
    {
        get => GetField(WellKnownFields.Gender);
        internal set => SetField(WellKnownFields.Gender, value);
    }

    public string FirstName
    {
        get => GetField(WellKnownFields.FirstName);
        internal set => SetField(WellKnownFields.FirstName, value);
    }

    public string LastName
    {
        get => GetField(WellKnownFields.LastName);
        internal set => SetField(WellKnownFields.LastName, value);
    }

    public string MiddleName
    {
        get => GetField(WellKnownFields.MiddleName);
        internal set => SetField(WellKnownFields.MiddleName, value);
    }

    public string Salutation
    {
        get => GetField(WellKnownFields.Salutation);
        internal set => SetField(WellKnownFields.Salutation, value);
    }

    public string BirthDay
    {
        get => GetField(WellKnownFields.BirthDay);
        internal set => SetField(WellKnownFields.BirthDay, value);
    }

    public string Locale
    {
        get => GetField(WellKnownFields.Locale);
        internal init => SetField(WellKnownFields.Locale, value);
    }

    public string TimeZone
    {
        get => GetField(WellKnownFields.Timezone);
        internal set => SetField(WellKnownFields.Timezone, value);
    }

    public string AuthorizationResult
    {
        get => GetField(WellKnownFields.Auth);
        internal set => SetField(WellKnownFields.Auth, value);
    }

    public string AuthorizationError
    {
        get => GetField(WellKnownFields.AuthError);
        private init => SetField(WellKnownFields.AuthError, value);
    }

    public string Provider
    {
        get => GetField(WellKnownFields.Provider);
        internal init => SetField(WellKnownFields.Provider, value);
    }

    public string RealmUrl
    {
        get => GetField(WellKnownFields.RealmUrl);
        internal set => SetField(WellKnownFields.RealmUrl, value);
    }

    private string UniqueId => $"{Provider}/{Id}";
    public string HashId => HashHelper.MD5(UniqueId);

    private const char KeyValueSeparator = '→';
    private const char PairSeparator = '·';

    private readonly Dictionary<string, string> _fields = new();

    /// <summary>No field is set: the text it was read from held none, or nothing was set.</summary>
    internal bool IsEmpty => _fields.Count == 0;

    /// <summary>
    /// Reads the serialized form. A text written before values lost their separators can hold them inside a value:
    /// a piece without a key, and a piece whose key was already read, are kept as text of the field before them (one
    /// with no field before it is dropped), so such a text is read instead of failing every reader of the stored
    /// links. A piece with a key of its own reads as that field, as it did. The id is read like any other value: one
    /// stored with a separator reads with a space in its place, and HashId is then taken from that text, not from
    /// the id the link was stored under.
    /// </summary>
    private static Dictionary<string, string> Parse(string serialized)
    {
        var fields = new Dictionary<string, string>();
        string last = null;

        foreach (var pair in serialized.Split(PairSeparator))
        {
            var at = pair.IndexOf(KeyValueSeparator);
            var key = at < 0 ? null : pair[..at];

            if (key == null || fields.ContainsKey(key))
            {
                if (last != null)
                {
                    fields[last] += " " + pair.Replace(KeyValueSeparator, ' ');
                }

                continue;
            }

            fields[key] = pair[(at + 1)..].Replace(KeyValueSeparator, ' ');
            last = key;
        }

        return fields;
    }

    private string GetField(string name)
    {
        return _fields.TryGetValue(name, out var field) ? field : string.Empty;
    }

    private void SetField(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (!string.IsNullOrEmpty(value))
        {
            // A value holds neither separator of the serialized form (ToString), so that form reads back as the
            // fields that were set and no others: a value comes from outside, as a name the provider gives or the
            // text of an error.
            _fields[name] = value.Replace(PairSeparator, ' ').Replace(KeyValueSeparator, ' ');
        }
        else
        {
            _fields.Remove(name);
        }
    }

    public override string ToString()
    {
        return string.Join(new string(PairSeparator, 1), _fields.Select(x => string.Join(new string(KeyValueSeparator, 1), x.Key, x.Value)).ToArray());
    }
}

/// <summary>
/// The value a sign-in through an external account carries between its requests: the portal it was written on, a
/// separator and the serialized profile, encrypted for <see cref="InstanceCryptoPurpose.LoginProfile"/>. Where no
/// portal is current, as in the handler Site.Core hosts, the part of the portal is empty.
/// </summary>
[Scope]
public class LoginProfileTransport(InstanceCrypto instanceCrypto, TenantManager tenantManager)
{
    // Follows the id of the portal, which is digits with an optional minus or nothing, so the first one in the text
    // is this separator whatever the profile holds.
    private const char TenantSeparator = '|';

    public Task<string> ToString(LoginProfile profile)
    {
        return ToStringAsync(profile, tenantManager.GetCurrentTenant(false)?.Id);
    }

    /// <summary>The profile of a value written on the current portal; a value of another portal, or of none, is refused.</summary>
    public Task<LoginProfile> FromTransport(string transportString)
    {
        return FromTransportAsync(transportString, tenantManager.GetCurrentTenantId());
    }

    /// <summary>The profile of a value, whichever portal it was written on or none: for the services that serve every portal.</summary>
    public async Task<LoginProfile> FromPureTransport(string transportString)
    {
        var (_, profile) = Split(await DecryptAsync(transportString));
        return Read(profile);
    }

    internal async Task<string> ToStringAsync(LoginProfile profile, int? tenantId)
    {
        var input = await instanceCrypto.EncryptAsync(Encoding.UTF8.GetBytes(Compose(profile.ToString(), tenantId)), InstanceCryptoPurpose.LoginProfile);
        return WebEncoders.Base64UrlEncode(input);
    }

    internal async Task<LoginProfile> FromTransportAsync(string transportString, int tenantId)
    {
        var (writtenOn, profile) = Split(await DecryptAsync(transportString));
        if (writtenOn != tenantId)
        {
            throw new ArgumentException("The profile was not written by the sign-in of this portal.", nameof(transportString));
        }

        return Read(profile);
    }

    // A text without a field is not a profile: the sign-in writes the fields of an account or the text of an error.
    private static LoginProfile Read(string text)
    {
        var profile = new LoginProfile(text);
        if (profile.IsEmpty)
        {
            throw new ArgumentException("The text is not a profile written by the sign-in.", nameof(text));
        }

        return profile;
    }

    internal static string Compose(string profile, int? tenantId)
    {
        return (tenantId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty) + TenantSeparator + profile;
    }

    internal static (int? TenantId, string Profile) Split(string text)
    {
        var at = text.IndexOf(TenantSeparator);
        if (at == 0)
        {
            return (null, text[1..]);
        }

        if (at < 0 || !int.TryParse(text.AsSpan(0, at), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var tenantId))
        {
            throw new ArgumentException("The text is not a profile written by the sign-in.", nameof(text));
        }

        return (tenantId, text[(at + 1)..]);
    }

    private async Task<string> DecryptAsync(string transportString)
    {
        return await instanceCrypto.DecryptAsync(WebEncoders.Base64UrlDecode(transportString), purpose: InstanceCryptoPurpose.LoginProfile);
    }
}
