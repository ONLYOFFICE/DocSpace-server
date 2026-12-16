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
/// Whether white label is offered is a list in the configuration ("web:hide-settings"): what the manager answers for
/// it, and that one manager binds the list once however often it is asked.
/// </summary>
public class TenantLogoManagerWhiteLabelTests
{
    private sealed class CountingConfiguration(IConfiguration inner) : IConfiguration
    {
        public int HideSettingsReads { get; private set; }

        public string? this[string key]
        {
            get => inner[key];
            set => inner[key] = value;
        }

        public IEnumerable<IConfigurationSection> GetChildren() => inner.GetChildren();

        public IChangeToken GetReloadToken() => inner.GetReloadToken();

        public IConfigurationSection GetSection(string key)
        {
            if (key == "web:hide-settings")
            {
                HideSettingsReads++;
            }

            return inner.GetSection(key);
        }
    }

    private static (TenantLogoManager Manager, CountingConfiguration Configuration) Create(params string[] hidden)
    {
        var values = hidden.Select((name, index) => new KeyValuePair<string, string?>($"web:hide-settings:{index}", name));
        var configuration = new CountingConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

        // the property under test reads the configuration only
        var manager = new TenantLogoManager(null!, null!, null!, null!, null!, configuration, null!, null!, null!, null!);

        return (manager, configuration);
    }

    [Fact]
    public void WhiteLabelEnabled_NothingHidden_IsTrue()
    {
        Create().Manager.WhiteLabelEnabled.Should().BeTrue();
    }

    [Fact]
    public void WhiteLabelEnabled_OtherSettingsHidden_IsTrue()
    {
        Create("IpSecurity", "CookieSettings").Manager.WhiteLabelEnabled.Should().BeTrue();
    }

    [Theory]
    [InlineData("WhiteLabel")]
    [InlineData("whitelabel")]
    [InlineData("WHITELABEL")]
    public void WhiteLabelEnabled_WhiteLabelHiddenInAnyCase_IsFalse(string name)
    {
        var (manager, _) = Create("IpSecurity", name);

        manager.WhiteLabelEnabled.Should().BeFalse();
        manager.WhiteLabelEnabled.Should().BeFalse("the second answer is the kept one");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhiteLabelEnabled_AskedThreeTimes_BindsTheListOnce(bool hidden)
    {
        var (manager, configuration) = hidden ? Create("WhiteLabel") : Create();

        var answers = new[] { manager.WhiteLabelEnabled, manager.WhiteLabelEnabled, manager.WhiteLabelEnabled };

        answers.Should().AllBeEquivalentTo(!hidden);
        configuration.HideSettingsReads.Should().Be(1);
    }

    [Fact]
    public void WhiteLabelEnabled_AnotherManager_BindsTheListAgain()
    {
        var values = new[] { new KeyValuePair<string, string?>("web:hide-settings:0", "WhiteLabel") };
        var configuration = new CountingConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

        new TenantLogoManager(null!, null!, null!, null!, null!, configuration, null!, null!, null!, null!).WhiteLabelEnabled.Should().BeFalse();
        new TenantLogoManager(null!, null!, null!, null!, null!, configuration, null!, null!, null!, null!).WhiteLabelEnabled.Should().BeFalse();

        configuration.HideSettingsReads.Should().Be(2, "the answer is kept for one manager, which lives as long as its scope");
    }
}
