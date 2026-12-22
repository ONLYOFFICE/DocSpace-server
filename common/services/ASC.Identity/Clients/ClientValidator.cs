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

/// <summary>The checks of a client's settings, with the field names, codes and messages the web client reads.</summary>
public static class ClientValidator
{
    public const string EmptyFieldError = "EmptyFieldError";
    public const string ErrorName = "ErrorName";
    public const string ErrorPattern = "ErrorPattern";
    public const string ErrorWrongUrl = "ErrorWrongURL";
    public const string ErrorInvalidScope = "ErrorInvalidScope";

    public const int MaxAddresses = 12;

    /// <summary>
    /// The longest address, in characters: what the columns of the Java service held, <c>tinytext</c> for each single
    /// address and <c>varchar(255)</c> for a redirect address and an origin. A full list of such addresses fits the
    /// <c>text</c> column it is stored in.
    /// </summary>
    public const int MaxAddressLength = 255;
    public const int MaxLogoLength = 2_000_000;
    public const int MaxLogoBytes = 25_600;

    /// <summary>What the <c>text</c> column of the description holds.</summary>
    public const int MaxDescriptionBytes = 65_535;

    private const string UrlPath = @"(/[a-zA-Z0-9\-._~:/?#\[\]@!$&'()*+,;=]*)?";

    // Non-backtracking: the input is the caller's and has no length limit of its own.
    private static readonly Regex _logo = new(
        @"\Adata:image/(?:png|jpeg|jpg|svg\+xml);base64,[^\n]+\z",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    // A host name with a top-level domain, the scheme optional, or an IPv4 address with a scheme.
    private static readonly Regex _url = new(
        @"\A(?:(https?://)?([a-zA-Z0-9\-]+\.)+[a-zA-Z]{2,}(:[0-9]+)?" + UrlPath + @"|https?://([0-9]{1,3}\.){3}[0-9]{1,3}(:[0-9]+)?" + UrlPath + @")\z",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    // What is stored has to carry its scheme.
    private static readonly Regex _storedUrl = new(
        @"\Ahttps?://(www\.)?[\-a-zA-Z0-9@:%._+~#=]{1,256}\.[a-zA-Z0-9()]{1,6}\b([\-a-zA-Z0-9()@:%_+.~#?&/=]*)\z",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private static readonly SearchValues<char> _base64 =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/");

    private static readonly string[] _addressSchemes = ["http", "https", "claude"];

    public static List<FieldErrorDto> Validate(CreateClientRequestDto request)
    {
        var errors = new List<FieldErrorDto>();

        Name(errors, request.Name);
        Description(errors, request.Description);
        Logo(errors, request.Logo);
        Url(errors, "website_url", "website url", request.WebsiteUrl);
        Url(errors, "terms_url", "terms url", request.TermsUrl);
        Url(errors, "policy_url", "policy url", request.PolicyUrl);
        Addresses(errors, "redirect_uris", "redirect uris", request.RedirectUris, IsCallback);
        Addresses(errors, "allowed_origins", "allowed origins", request.AllowedOrigins, IsAddress);
        Url(errors, "logout_redirect_uri", "logout redirect uri", request.LogoutRedirectUri);
        Scopes(errors, request.Scopes);

        return errors;
    }

    public static List<FieldErrorDto> Validate(UpdateClientRequestDto request)
    {
        var errors = new List<FieldErrorDto>();

        Name(errors, request.Name);
        Description(errors, request.Description);
        Logo(errors, request.Logo);
        Addresses(errors, "allowed_origins", "allowed origins", request.AllowedOrigins, IsAddress);
        Addresses(errors, "redirect_uris", "redirect uris", request.RedirectUris, IsCallback);
        Scopes(errors, request.Scopes);

        return errors;
    }

    /// <summary>
    /// The addresses that pass <see cref="Validate(CreateClientRequestDto)"/> without a scheme but cannot be stored
    /// without one, under the same field names; empty when all of them can be stored.
    /// </summary>
    public static List<FieldErrorDto> ValidateStoredUrls(CreateClientRequestDto request)
    {
        var errors = new List<FieldErrorDto>();

        StoredUrl(errors, "website_url", "website url", request.WebsiteUrl);
        StoredUrl(errors, "terms_url", "terms url", request.TermsUrl);
        StoredUrl(errors, "policy_url", "policy url", request.PolicyUrl);
        StoredUrl(errors, "logout_redirect_uri", "logout redirect uri", request.LogoutRedirectUri, IsCallback);

        return errors;
    }

    internal static bool IsAddress(string value)
    {
        return TryReadAddress(value, out _);
    }

    /// <summary>
    /// An address a user is sent back to. OpenIddict saves none with a fragment or an <c>iss</c> parameter, and its
    /// refusal names no field; this one does.
    /// </summary>
    internal static bool IsCallback(string value)
    {
        return TryReadAddress(value, out var uri)
            && string.IsNullOrEmpty(uri.Fragment)
            && !QueryHelpers.ParseQuery(uri.Query).ContainsKey(Parameters.Iss);
    }

    private static bool TryReadAddress(string value, out Uri uri)
    {
        uri = null;

        return !string.IsNullOrEmpty(value)
            && !value.Any(char.IsWhiteSpace)
            && Uri.TryCreate(value, UriKind.Absolute, out uri)
            && _addressSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase);
    }

    private static void Name(List<FieldErrorDto> errors, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Add(errors, "name", EmptyFieldError, "client name must not be empty");
        }

        if (value is not null && value.Length is < 3 or > 256)
        {
            Add(errors, "name", ErrorName, "client name length is expected to be between 3 and 256 characters");
        }
    }

    private static void Description(List<FieldErrorDto> errors, string value)
    {
        if (value is not null && Encoding.UTF8.GetByteCount(value) > MaxDescriptionBytes)
        {
            Add(errors, "description", ErrorPattern, "client description length is expected to be at most 65535 bytes");
        }
    }

    private static void Logo(List<FieldErrorDto> errors, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Add(errors, "logo", EmptyFieldError, "client logo must not be empty");
        }

        if (value is null)
        {
            return;
        }

        // The length is checked first: nothing longer is matched or decoded.
        if (value.Length > MaxLogoLength)
        {
            Add(errors, "logo", ErrorPattern, "Logo size exceeds the maximum allowed size");

            return;
        }

        if (!_logo.IsMatch(value))
        {
            Add(errors, "logo", ErrorPattern, "client logo is expected to be passed as base64");
        }

        if (value.Length > 0 && !LogoFits(value))
        {
            Add(errors, "logo", ErrorPattern, "Logo size exceeds the maximum allowed size");
        }
    }

    // Counted, not decoded: the size follows from the number of base64 characters.
    private static bool LogoFits(string value)
    {
        var data = value.AsSpan(value.IndexOf(',') + 1).TrimEnd('=');
        if (data.Length % 4 == 1 || data.ContainsAnyExcept(_base64))
        {
            return false;
        }

        return data.Length / 4 * 3 + Math.Max(data.Length % 4 - 1, 0) <= MaxLogoBytes;
    }

    private static void Url(List<FieldErrorDto> errors, string field, string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Add(errors, field, EmptyFieldError, $"{label} must not be empty");
        }

        if (value is null)
        {
            return;
        }

        if (value.Length > MaxAddressLength)
        {
            Add(errors, field, ErrorWrongUrl, $"{label} length is expected to be at most 255 characters");
        }
        else if (!_url.IsMatch(value))
        {
            Add(errors, field, ErrorWrongUrl, $"{label} is expected to be passed as url");
        }
    }

    private static void StoredUrl(List<FieldErrorDto> errors, string field, string label, string value, Func<string, bool> isStorable = null)
    {
        // The pattern lets through a port no address has.
        if (value is not null && (!_storedUrl.IsMatch(value) || !Uri.TryCreate(value, UriKind.Absolute, out _) || isStorable?.Invoke(value) == false))
        {
            Add(errors, field, ErrorWrongUrl, $"{label} is expected to be passed as a valid url");
        }
    }

    private static void Addresses(List<FieldErrorDto> errors, string field, string label, HashSet<string> values, Func<string, bool> isValid)
    {
        if (values is null)
        {
            Add(errors, field, EmptyFieldError, $"{label} must not be null");
            Add(errors, field, ErrorWrongUrl, "url collection has invalid entries");

            return;
        }

        if (values.Count is < 1 or > MaxAddresses)
        {
            Add(errors, field, ErrorName, $"{label} must contain at least 1 and at most 12 addresses");
        }

        // Only as many as a valid request holds are looked at.
        var looked = values.Take(MaxAddresses + 1).ToList();

        if (looked.Any(v => v is { Length: > MaxAddressLength }))
        {
            Add(errors, field, ErrorWrongUrl, $"{label} are expected to be at most 255 characters each");
        }
        else if (!looked.All(isValid))
        {
            Add(errors, field, ErrorWrongUrl, "url collection has invalid entries");
        }
    }

    private static void Scopes(List<FieldErrorDto> errors, HashSet<string> values)
    {
        if (values is null || values.Count == 0)
        {
            Add(errors, "scopes", EmptyFieldError, "scopes field can not be empty");
        }
    }

    private static void Add(List<FieldErrorDto> errors, string field, string code, string message)
    {
        errors.Add(new FieldErrorDto { Field = field, Code = code, Message = message });
    }
}
