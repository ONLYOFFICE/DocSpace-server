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

namespace ASC.Identity.Tests.Clients;

/// <summary>The field checks of a client body: which field, which code, which message. No host, no database.</summary>
public class ClientValidatorTests
{
    private const string Logo = "data:image/png;base64,iVBORw0KGgo=";

    [Fact]
    public void ValidBodies_HaveNoErrors()
    {
        ClientValidator.Validate(Create()).Should().BeEmpty();
        ClientValidator.ValidateStoredUrls(Create()).Should().BeEmpty();
        ClientValidator.Validate(Update()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(256, false)]
    [InlineData(257, true)]
    public void Name_Is3To256Characters(int length, bool refused)
    {
        var request = Create();
        request.Name = new string('a', length);

        var errors = ClientValidator.Validate(request);

        if (refused)
        {
            errors.Should().ContainSingle().Which.Should().BeEquivalentTo(
                Error("name", "ErrorName", "client name length is expected to be between 3 and 256 characters"));
        }
        else
        {
            errors.Should().BeEmpty();
        }
    }

    [Fact]
    public void MissingName_IsAnEmptyField()
    {
        var request = Create();
        request.Name = null!;

        ClientValidator.Validate(request).Should().ContainSingle().Which.Should().BeEquivalentTo(
            Error("name", "EmptyFieldError", "client name must not be empty"));
    }

    /// <summary>The description is bounded by its <c>text</c> column, counted in UTF-8 bytes (product owner's decision of 2026-12-16).</summary>
    [Theory]
    [InlineData(65_535, 0, false)]
    [InlineData(65_536, 0, true)]
    [InlineData(65_533, 1, true)]
    [InlineData(65_532, 1, false)]
    public void Description_IsUpTo65535BytesInUtf8(int ascii, int threeByteCharacters, bool refused)
    {
        var description = new string('d', ascii) + new string('\u20ac', threeByteCharacters);
        var create = Create();
        create.Description = description;
        var update = Update();
        update.Description = description;

        foreach (var errors in new[] { ClientValidator.Validate(create), ClientValidator.Validate(update) })
        {
            if (refused)
            {
                errors.Should().ContainSingle().Which.Should().BeEquivalentTo(
                    Error("description", "ErrorPattern", "client description length is expected to be at most 65535 bytes"));
            }
            else
            {
                errors.Should().BeEmpty();
            }
        }
    }

    [Fact]
    public void MissingLogo_IsAnEmptyField()
    {
        var request = Create();
        request.Logo = null!;

        ClientValidator.Validate(request).Should().ContainSingle().Which.Should().BeEquivalentTo(
            Error("logo", "EmptyFieldError", "client logo must not be empty"));
    }

    [Theory]
    [InlineData("iVBORw0KGgo=")]
    [InlineData("data:image/gif;base64,iVBORw0KGgo=")]
    [InlineData("data:image/png;base64,")]
    public void LogoThatIsNotADataUrlOfAnAllowedType_IsRefused(string logo)
    {
        var request = Create();
        request.Logo = logo;

        ClientValidator.Validate(request).Should().Contain(e =>
            e.Field == "logo" && e.Code == "ErrorPattern" && e.Message == "client logo is expected to be passed as base64");
    }

    /// <summary>25600 bytes are 34134 base64 characters without padding; one byte more is one character more.</summary>
    [Theory]
    [InlineData(25600, false)]
    [InlineData(25601, true)]
    public void Logo_IsAtMost25600BytesDecoded(int bytes, bool refused)
    {
        var request = Create();
        request.Logo = "data:image/png;base64," + Convert.ToBase64String(new byte[bytes]);

        var errors = ClientValidator.Validate(request);

        if (refused)
        {
            errors.Should().ContainSingle().Which.Should().BeEquivalentTo(Error("logo", "ErrorPattern", "Logo size exceeds the maximum allowed size"));
        }
        else
        {
            errors.Should().BeEmpty();
        }
    }

    [Fact]
    public void LogoThatIsNotBase64_OrLongerThanTheLimit_IsRefused()
    {
        var notBase64 = Create();
        notBase64.Logo = "data:image/png;base64,not base64!";
        var tooLong = Create();
        tooLong.Logo = "data:image/png;base64," + new string('A', ClientValidator.MaxLogoLength);

        ClientValidator.Validate(notBase64).Should().Contain(e => e.Message == "Logo size exceeds the maximum allowed size");
        ClientValidator.Validate(tooLong).Should().ContainSingle().Which.Message.Should().Be("Logo size exceeds the maximum allowed size");
    }

    [Theory]
    [InlineData("website_url", "website url")]
    [InlineData("terms_url", "terms url")]
    [InlineData("policy_url", "policy url")]
    [InlineData("logout_redirect_uri", "logout redirect uri")]
    public void AddressField_HasToBeAUrl(string field, string label)
    {
        var notUrl = Create();
        Set(notUrl, field, "not a url");
        var missing = Create();
        Set(missing, field, null);

        ClientValidator.Validate(notUrl).Should().ContainSingle().Which.Should().BeEquivalentTo(
            Error(field, "ErrorWrongURL", $"{label} is expected to be passed as url"));
        ClientValidator.Validate(missing).Should().ContainSingle().Which.Should().BeEquivalentTo(
            Error(field, "EmptyFieldError", $"{label} must not be empty"));
    }

    [Theory]
    [InlineData("https://app.example.com", true)]
    [InlineData("http://app.example.com:8080/path?x=1", true)]
    [InlineData("https://127.0.0.1:8443/app", true)]
    [InlineData("app.example.com", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("https://localhost", false)]
    [InlineData("ftp://app.example.com", false)]
    [InlineData("https://app.example.com/a b", false)]
    [InlineData("https://app.example.com\n", false)]
    public void WebsiteUrl_IsAHostWithADomainOrAnAddressWithAScheme(string url, bool valid)
    {
        var request = Create();
        request.WebsiteUrl = url;

        ClientValidator.Validate(request).Count.Should().Be(valid ? 0 : 1);
    }

    [Fact]
    public void UrlWithoutAScheme_PassesTheFieldCheck_ButCannotBeStored()
    {
        var request = Create();
        request.WebsiteUrl = "app.example.com";

        ClientValidator.Validate(request).Should().BeEmpty();
        ClientValidator.ValidateStoredUrls(request).Should().Equal("websiteUrl: website url is expected to be passed as a valid url");
    }

    [Fact]
    public void LogoutAddress_WithAPortNoAddressHas_CannotBeStored()
    {
        var request = Create();
        request.LogoutRedirectUri = "https://app.example.com:99999/logout";

        ClientValidator.ValidateStoredUrls(request).Should().Equal("logoutRedirectUri: logout redirect uri is expected to be passed as a valid url");
    }

    [Theory]
    [InlineData("redirect_uris", "redirect uris")]
    [InlineData("allowed_origins", "allowed origins")]
    public void AddressList_Holds1To12ValidAddresses(string field, string label)
    {
        var twelve = Create();
        SetList(twelve, field, Addresses(12));
        var thirteen = Create();
        SetList(thirteen, field, Addresses(13));
        var empty = Create();
        SetList(empty, field, []);
        var missing = Create();
        SetList(missing, field, null);
        var invalid = Create();
        SetList(invalid, field, ["https://app.example.com/callback", "not a url"]);

        var size = Error(field, "ErrorName", $"{label} must contain at least 1 and at most 12 addresses");
        var entries = Error(field, "ErrorWrongURL", "url collection has invalid entries");

        ClientValidator.Validate(twelve).Should().BeEmpty();
        ClientValidator.Validate(thirteen).Should().BeEquivalentTo([size]);
        ClientValidator.Validate(empty).Should().BeEquivalentTo([size]);
        ClientValidator.Validate(missing).Should().BeEquivalentTo([Error(field, "EmptyFieldError", $"{label} must not be null"), entries]);
        ClientValidator.Validate(invalid).Should().BeEquivalentTo([entries]);
    }

    [Theory]
    [InlineData("https://app.example.com/callback", true)]
    [InlineData("http://localhost:3000/callback", true)]
    [InlineData("claude://callback", true)]
    [InlineData("myapp://callback", false)]
    [InlineData("/callback", false)]
    [InlineData("https://app.example.com/a b", false)]
    [InlineData("", false)]
    public void Address_IsAbsolute_WithAnAllowedScheme(string address, bool valid)
    {
        ClientValidator.IsAddress(address).Should().Be(valid);
    }

    [Fact]
    public void EmptyScopes_AreAnEmptyField()
    {
        var empty = Create();
        empty.Scopes = [];
        var missing = Update();
        missing.Scopes = null!;

        var expected = Error("scopes", "EmptyFieldError", "scopes field can not be empty");

        ClientValidator.Validate(empty).Should().BeEquivalentTo([expected]);
        ClientValidator.Validate(missing).Should().BeEquivalentTo([expected]);
    }

    [Fact]
    public void EveryInvalidField_IsReported()
    {
        var errors = ClientValidator.Validate(new CreateClientRequestDto());

        errors.Select(e => e.Field).Distinct().Should().BeEquivalentTo(
            ["name", "logo", "website_url", "terms_url", "policy_url", "redirect_uris", "allowed_origins", "logout_redirect_uri", "scopes"]);
    }

    internal static CreateClientRequestDto Create()
    {
        return new CreateClientRequestDto
        {
            Name = "Test client",
            Description = "A client of the tests",
            Logo = Logo,
            AllowPkce = true,
            WebsiteUrl = "https://app.example.com",
            TermsUrl = "https://app.example.com/terms",
            PolicyUrl = "https://app.example.com/privacy",
            RedirectUris = ["https://app.example.com/callback"],
            AllowedOrigins = ["https://app.example.com"],
            LogoutRedirectUri = "https://app.example.com/logout",
            Scopes = ["files:read"]
        };
    }

    internal static UpdateClientRequestDto Update()
    {
        return new UpdateClientRequestDto
        {
            Name = "Renamed client",
            Description = "Changed",
            Logo = Logo,
            AllowPkce = false,
            RedirectUris = ["https://app.example.com/callback2"],
            AllowedOrigins = ["https://app2.example.com"],
            Scopes = ["files:read"]
        };
    }

    private static FieldErrorDto Error(string field, string code, string message)
    {
        return new FieldErrorDto { Field = field, Code = code, Message = message };
    }

    private static HashSet<string> Addresses(int count)
    {
        return [.. Enumerable.Range(0, count).Select(i => $"https://app{i}.example.com/callback")];
    }

    private static void Set(CreateClientRequestDto request, string field, string? value)
    {
        switch (field)
        {
            case "website_url": request.WebsiteUrl = value!; break;
            case "terms_url": request.TermsUrl = value!; break;
            case "policy_url": request.PolicyUrl = value!; break;
            default: request.LogoutRedirectUri = value!; break;
        }
    }

    private static void SetList(CreateClientRequestDto request, string field, HashSet<string>? value)
    {
        if (field == "redirect_uris")
        {
            request.RedirectUris = value!;
        }
        else
        {
            request.AllowedOrigins = value!;
        }
    }
}
