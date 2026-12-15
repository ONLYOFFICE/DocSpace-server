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
/// The <c>csp:*</c> sections the Content-Security-Policy header is built from (<c>CspConfigSettings.GetOptions</c>):
/// a listed section is bound once per loaded configuration and again after a reload, the caller gets a copy, and an
/// absent section is null. The configuration is the real one of Microsoft.Extensions.Configuration, so the tests
/// also show what its reload token does.
/// </summary>
public class CspConfigSectionsTests
{
    public static TheoryData<string> Sections => ["csp:default", "csp:firebase", "csp:zendesk", "csp:oform", "csp:websearch", "csp:analytics", "csp:captcha"];

    [Theory]
    [MemberData(nameof(Sections))]
    public void GetOptions_SameConfigurationAskedThreeTimes_BindsTheSectionOnce(string key)
    {
        // Arrange
        var (settings, configuration) = Create(new Dictionary<string, string?> { [$"{key}:def:0"] = "'self'", [$"{key}:img:0"] = "data:", [$"{key}:img:1"] = "blob:" });

        // Act
        var answers = Enumerable.Range(0, 3).Select(_ => settings.GetOptions(key)).ToList();

        // Assert
        answers.Should().AllSatisfy(options =>
        {
            options.Def.Should().Equal("'self'");
            options.Img.Should().Equal("data:", "blob:");
            options.Script.Should().BeEmpty();
        });
        configuration.Reads(key).Should().Be(1);
    }

    [Fact]
    public void GetOptions_AnswerChangedByTheCaller_TheNextAnswerIsAsConfigured()
    {
        // Arrange
        var (settings, _) = Create(new Dictionary<string, string?> { ["csp:default:def:0"] = "'self'" });

        // Act
        var first = settings.GetOptions("csp:default");
        first.Def.Add("*.example.com");
        first.Img.Add("https://cdn.example.com");
        var second = settings.GetOptions("csp:default");

        // Assert
        second.Should().NotBeSameAs(first);
        second.Def.Should().Equal("'self'");
        second.Img.Should().BeEmpty();
    }

    [Fact]
    public void GetOptions_ConfigurationReloaded_BindsTheSectionAgain()
    {
        // Arrange
        var (settings, configuration) = Create(new Dictionary<string, string?> { ["csp:default:def:0"] = "'self'" });
        settings.GetOptions("csp:default").Def.Should().Equal("'self'");

        // Act
        configuration.Root["csp:default:def:0"] = "'none'";
        configuration.Root.Reload();
        var afterReload = settings.GetOptions("csp:default");
        var again = settings.GetOptions("csp:default");

        // Assert
        afterReload.Def.Should().Equal("'none'");
        again.Def.Should().Equal("'none'");
        configuration.Reads("csp:default").Should().Be(2);
    }

    [Fact]
    public void GetOptions_ConfigurationReloadedWhileTheSectionIsRead_TheNextCallBindsItAgain()
    {
        // Arrange: the reload lands after the section was handed to the binder, so the first answer may hold the old value
        var (settings, configuration) = Create(new Dictionary<string, string?> { ["csp:default:def:0"] = "'self'" });
        var reloads = 0;
        configuration.AfterSectionRead = _ =>
        {
            if (reloads++ == 0)
            {
                configuration.Root["csp:default:def:0"] = "'none'";
                configuration.Root.Reload();
            }
        };

        // Act
        _ = settings.GetOptions("csp:default");
        var second = settings.GetOptions("csp:default");
        _ = settings.GetOptions("csp:default");

        // Assert
        second.Def.Should().Equal("'none'");
        configuration.Reads("csp:default").Should().Be(2);
    }

    [Fact]
    public void GetOptions_SectionAbsent_IsNullAndIsBoundOnce()
    {
        // Arrange
        var (settings, configuration) = Create(new Dictionary<string, string?> { ["csp:default:def:0"] = "'self'" });

        // Act
        var first = settings.GetOptions("csp:zendesk");
        var second = settings.GetOptions("csp:zendesk");

        // Assert
        first.Should().BeNull();
        second.Should().BeNull();
        configuration.Reads("csp:zendesk").Should().Be(1);
    }

    [Fact]
    public void GetOptions_SectionNotListed_IsBoundOnEveryCall()
    {
        // Arrange
        var (settings, configuration) = Create(new Dictionary<string, string?> { ["csp:other:def:0"] = "'self'" });

        // Act
        var first = settings.GetOptions("csp:other");
        var second = settings.GetOptions("csp:other");

        // Assert
        first.Def.Should().Equal("'self'");
        second.Def.Should().Equal("'self'");
        configuration.Reads("csp:other").Should().Be(2);
    }

    [Fact]
    public void GetOptions_ListedSection_IsKeptInTheMemoryCacheUnderItsKey()
    {
        // Arrange
        var cacheProvider = MemoryCacheProvider();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["csp:default:def:0"] = "'self'" }).Build();
        var settings = new CspConfigSettings(configuration, new RecordingLogger<CspConfigSettings>(), cacheProvider);
        var cache = cacheProvider.GetMemoryCache();
        var key = CspConfigSettings.GetSectionCacheKey("csp:default");

        // Act
        var before = cache.TryGet<object>(key, token: TestContext.Current.CancellationToken).HasValue;
        settings.GetOptions("csp:default");
        var after = cache.TryGet<object>(key, token: TestContext.Current.CancellationToken).HasValue;

        // Assert
        before.Should().BeFalse();
        after.Should().BeTrue();
    }

    private static (CspConfigSettings Settings, CountingConfiguration Configuration) Create(Dictionary<string, string?> values)
    {
        var configuration = new CountingConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

        return (new CspConfigSettings(configuration, new RecordingLogger<CspConfigSettings>(), MemoryCacheProvider()), configuration);
    }

    // The memory cache as AddMemoryCache registers it without Redis; one per call, so no test reads another's entry.
    private static IFusionCacheProvider MemoryCacheProvider()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider().GetRequiredService<IFusionCacheProvider>();
    }

    private sealed class CountingConfiguration(IConfigurationRoot root) : IConfiguration
    {
        private readonly Dictionary<string, int> _reads = [];

        public IConfigurationRoot Root => root;
        public Action<string>? AfterSectionRead { get; set; }

        public string? this[string key]
        {
            get => root[key];
            set => root[key] = value;
        }

        public int Reads(string key)
        {
            return _reads.GetValueOrDefault(key);
        }

        public IEnumerable<IConfigurationSection> GetChildren()
        {
            return root.GetChildren();
        }

        public IChangeToken GetReloadToken()
        {
            return root.GetReloadToken();
        }

        public IConfigurationSection GetSection(string key)
        {
            _reads[key] = _reads.GetValueOrDefault(key) + 1;
            var section = root.GetSection(key);
            AfterSectionRead?.Invoke(key);

            return section;
        }
    }
}
