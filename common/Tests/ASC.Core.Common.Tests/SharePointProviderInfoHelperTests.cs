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
/// <c>SharePointProviderInfoHelper</c>, the files and folders read from a SharePoint storage, on the "memory" cache
/// that <c>ServiceCollectionExtension.AddMemoryCache</c> registers: a kept entry is answered as the same object, a
/// change drops the entries it names, and a reset of a connection drops the entries of that connection only.
/// </summary>
[Trait("Category", "Caching")]
public class SharePointProviderInfoHelperTests
{
    private const int ProviderId = 7;
    private const int OtherProviderId = 8;

    [Fact]
    public async Task PublishFolderAsync_OfAKeptFolder_DropsItAndKeepsTheOthers()
    {
        // Arrange
        await using var provider = CreateServices();
        using var context = new Microsoft.SharePoint.Client.ClientContext("http://localhost");
        var helper = CreateHelper(provider);
        var folder = Folder(context, "/docs");
        var other = Folder(context, "/other");
        helper.AddFolder(ProviderId, FolderKey("7-|docs"), folder);
        helper.AddFolder(ProviderId, FolderKey("7-|other"), other);

        // Act
        var kept = helper.GetFolder(FolderKey("7-|docs"));
        await helper.PublishFolderAsync("7-|docs");

        // Assert
        kept.Should().BeSameAs(folder);
        helper.GetFolder(FolderKey("7-|docs")).Should().BeNull();
        helper.GetFolder(FolderKey("7-|other")).Should().BeSameAs(other);
    }

    [Fact]
    public async Task PublishFileAsync_OfAKeptFile_DropsTheFileAndItsFolder()
    {
        // Arrange
        await using var provider = CreateServices();
        using var context = new Microsoft.SharePoint.Client.ClientContext("http://localhost");
        var helper = CreateHelper(provider);
        var file = context.Web.GetFileByServerRelativeUrl("/docs/a.docx");
        var otherFile = context.Web.GetFileByServerRelativeUrl("/docs/b.docx");
        helper.AddFile(ProviderId, FileKey("7-|docs|a.docx"), file);
        helper.AddFile(ProviderId, FileKey("7-|docs|b.docx"), otherFile);
        helper.AddFolder(ProviderId, FolderKey("7-|docs"), Folder(context, "/docs"));

        // Act
        var kept = helper.GetFile(FileKey("7-|docs|a.docx"));
        await helper.PublishFileAsync("7-|docs|a.docx", "7-|docs");

        // Assert
        kept.Should().BeSameAs(file);
        helper.GetFile(FileKey("7-|docs|a.docx")).Should().BeNull();
        helper.GetFolder(FolderKey("7-|docs")).Should().BeNull();
        helper.GetFile(FileKey("7-|docs|b.docx")).Should().BeSameAs(otherFile);
    }

    [Fact]
    public async Task CreateFolderAsync_KeepsTheNewFolderAndDropsItsParent()
    {
        // Arrange
        await using var provider = CreateServices();
        using var context = new Microsoft.SharePoint.Client.ClientContext("http://localhost");
        var helper = CreateHelper(provider);
        var created = Folder(context, "/docs/new");
        helper.AddFolder(ProviderId, FolderKey("7-|docs"), Folder(context, "/docs"));

        // Act
        await helper.CreateFolderAsync(ProviderId, "7-|docs|new", "7-|docs", created);

        // Assert
        helper.GetFolder(FolderKey("7-|docs|new")).Should().BeSameAs(created);
        helper.GetFolder(FolderKey("7-|docs")).Should().BeNull();
    }

    [Fact]
    public async Task InvalidateAsync_OfAConnection_DropsItsEntriesAndKeepsAnotherConnections()
    {
        // Arrange
        await using var provider = CreateServices();
        using var context = new Microsoft.SharePoint.Client.ClientContext("http://localhost");
        var helper = CreateHelper(provider);
        var foreign = Folder(context, "/docs");
        helper.AddFolder(ProviderId, FolderKey("7"), Folder(context, "/"));
        helper.AddFolder(ProviderId, FolderKey("7-|docs"), Folder(context, "/docs"));
        helper.AddFile(ProviderId, FileKey("7-|docs|a.docx"), context.Web.GetFileByServerRelativeUrl("/docs/a.docx"));
        helper.AddFolder(OtherProviderId, FolderKey("8-|docs"), foreign);

        // Act
        await helper.InvalidateAsync(ProviderId);

        // Assert
        helper.GetFolder(FolderKey("7")).Should().BeNull();
        helper.GetFolder(FolderKey("7-|docs")).Should().BeNull();
        helper.GetFile(FileKey("7-|docs|a.docx")).Should().BeNull();
        helper.GetFolder(FolderKey("8-|docs")).Should().BeSameAs(foreign);
    }

    [Fact]
    public async Task GetFolder_AndGetFile_OfAnEntryThatIsNotKept_AreNull()
    {
        await using var provider = CreateServices();
        var helper = CreateHelper(provider);

        helper.GetFolder(FolderKey("7-|docs")).Should().BeNull();
        helper.GetFile(FileKey("7-|docs|a.docx")).Should().BeNull();
    }

    private static string FolderKey(string id)
    {
        return SharePointProviderInfoHelper.GetFolderCacheKey(id);
    }

    private static string FileKey(string id)
    {
        return SharePointProviderInfoHelper.GetFileCacheKey(id);
    }

    // An object of the SharePoint client that names a folder: nothing is asked of a server until a query is executed.
    private static Microsoft.SharePoint.Client.Folder Folder(Microsoft.SharePoint.Client.ClientContext context, string url)
    {
        return context.Web.GetFolderByServerRelativeUrl(url);
    }

    private static ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoryCache((IConnectionMultiplexer)null!);

        return services.BuildServiceProvider();
    }

    private static SharePointProviderInfoHelper CreateHelper(ServiceProvider provider)
    {
        return new SharePointProviderInfoHelper(provider.GetRequiredService<IFusionCacheProvider>());
    }
}
