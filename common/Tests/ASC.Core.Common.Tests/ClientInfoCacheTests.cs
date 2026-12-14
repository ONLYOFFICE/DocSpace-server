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
/// <see cref="ClientInfoCache"/> on the memory cache as <c>AddMemoryCache</c> registers it: the browser and platform
/// of an audit message are the ones a direct parse of its User-Agent header gives, a header seen before is answered
/// from the cache of its portal, and a header longer than <see cref="ClientInfoCache.MaxCachedLength"/> is not kept.
/// </summary>
public sealed class ClientInfoCacheTests
{
    private const string Chrome = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    [Fact]
    public async Task AddInfoMessage_NewHeader_FillsTheTextsOfADirectParseAndKeepsThemForThePortal()
    {
        await using var provider = Build();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var message = new EventMessage { TenantId = 1, UaHeader = Chrome };

        new ClientInfoCache(provider.GetRequiredService<IFusionCacheProvider>()).AddInfoMessage(message);

        var clientInfo = MessageSettings.GetClientInfo(Chrome);
        message.Browser.Should().Be(MessageSettings.GetBrowser(clientInfo)).And.Be("Chrome 131");
        message.Platform.Should().Be(MessageSettings.GetPlatformAndDevice(clientInfo)).And.StartWith("Windows 10");

        var kept = cache.TryGet<ClientInfoTexts>(ClientInfoCache.GetCacheKey(1, Chrome), token: TestContext.Current.CancellationToken);
        kept.HasValue.Should().BeTrue();
        kept.Value.Should().Be(new ClientInfoTexts(message.Browser, message.Platform));
        cache.TryGet<ClientInfoTexts>(ClientInfoCache.GetCacheKey(2, Chrome), token: TestContext.Current.CancellationToken).HasValue.Should().BeFalse("the entry belongs to the portal of the message");
    }

    [Fact]
    public async Task AddInfoMessage_HeaderKeptForThePortal_FillsTheKeptTexts()
    {
        await using var provider = Build();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        cache.Set(ClientInfoCache.GetCacheKey(1, Chrome), new ClientInfoTexts("kept browser", "kept platform"), TimeSpan.FromMinutes(1), token: TestContext.Current.CancellationToken);
        var message = new EventMessage { TenantId = 1, UaHeader = Chrome };

        new ClientInfoCache(provider.GetRequiredService<IFusionCacheProvider>()).AddInfoMessage(message);

        message.Browser.Should().Be("kept browser");
        message.Platform.Should().Be("kept platform");
    }

    [Theory]
    [InlineData(ClientInfoCache.MaxCachedLength, true)]
    [InlineData(ClientInfoCache.MaxCachedLength + 1, false)]
    public async Task AddInfoMessage_HeaderOfLength_IsKeptUpToTheLongestKeptLength(int length, bool kept)
    {
        ClientInfoCache.MaxCachedLength.Should().Be(256);

        await using var provider = Build();
        var cache = provider.GetRequiredService<IFusionCacheProvider>().GetMemoryCache();
        var header = Chrome + " " + new string('x', length - Chrome.Length - 1);
        header.Length.Should().Be(length);
        var message = new EventMessage { TenantId = 1, UaHeader = header };

        new ClientInfoCache(provider.GetRequiredService<IFusionCacheProvider>()).AddInfoMessage(message);

        message.Browser.Should().Be("Chrome 131");
        cache.TryGet<ClientInfoTexts>(ClientInfoCache.GetCacheKey(1, header), token: TestContext.Current.CancellationToken).HasValue.Should().Be(kept);
    }

    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }
}
