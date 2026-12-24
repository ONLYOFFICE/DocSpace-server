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
/// <c>MobileDetector</c> matches the User-Agent of the request against <c>mobile:regex</c> on every call: the answer was
/// kept before under the hash code of the header, so two headers with one hash code shared an answer.
/// </summary>
public class MobileDetectorTests
{
    private const string MobileRegex = "android|iphone";

    [Theory]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)", true)]
    [InlineData("Mozilla/5.0 (Linux; ANDROID 14)", true)]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsMobile_UserAgentOfTheRequest_IsMatchedAgainstTheConfiguredRegex(string? userAgent, bool expected)
    {
        CreateDetector(MobileRegex, userAgent).IsMobile().Should().Be(expected);
    }

    [Fact]
    public void IsMobile_NoRegexConfigured_IsFalse()
    {
        CreateDetector(null, "Mozilla/5.0 (iPhone)").IsMobile().Should().BeFalse();
    }

    [Fact]
    public void IsMobile_NoRequest_IsFalse()
    {
        var detector = new MobileDetector(new HttpContextAccessor(), CreateConfiguration(MobileRegex));

        detector.IsMobile().Should().BeFalse();
    }

    [Fact]
    public void IsMobile_AnotherUserAgentOnTheSameDetector_IsMatchedAgain()
    {
        // Arrange
        var accessor = new HttpContextAccessor { HttpContext = CreateContext("Mozilla/5.0 (iPhone)") };
        var detector = new MobileDetector(accessor, CreateConfiguration(MobileRegex));

        // Act
        var mobile = detector.IsMobile();
        accessor.HttpContext = CreateContext("Mozilla/5.0 (Windows NT 10.0)");
        var desktop = detector.IsMobile();

        // Assert
        mobile.Should().BeTrue();
        desktop.Should().BeFalse();
    }

    private static MobileDetector CreateDetector(string? regex, string? userAgent)
    {
        return new MobileDetector(new HttpContextAccessor { HttpContext = CreateContext(userAgent) }, CreateConfiguration(regex));
    }

    private static DefaultHttpContext CreateContext(string? userAgent)
    {
        var context = new DefaultHttpContext();
        if (userAgent != null)
        {
            context.Request.Headers.UserAgent = userAgent;
        }

        return context;
    }

    private static IConfiguration CreateConfiguration(string? regex)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["mobile:regex"] = regex })
            .Build();
    }
}
