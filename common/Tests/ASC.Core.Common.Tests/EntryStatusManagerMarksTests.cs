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
/// How <see cref="EntryStatusManager.SetStatusAsync{T}"/> gives the marks of one read to the files and the folders of
/// a page, in the cases a portal does not produce on demand: a custom filter left on a file that is no longer a
/// spreadsheet, and a file and a folder with the same id.
/// </summary>
public class EntryStatusManagerMarksTests
{
    private static readonly Guid _account = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task SetStatus_CustomFilterMark_IsShownOnASpreadsheetOnly()
    {
        var spreadsheet = File(1, "Report.xlsx");
        var document = File(2, "Report.docx");

        await Manager(
            new Tag("customfilter", TagType.CustomFilter, _account).AddEntry(spreadsheet),
            new Tag("customfilter", TagType.CustomFilter, _account).AddEntry(document)).SetStatusAsync([spreadsheet, document], [Folder(3)]);

        spreadsheet.CustomFilterEnabled.Should().BeTrue();
        spreadsheet.CustomFilterEnabledBy.Should().BeNull("the caller set the filter");
        document.CustomFilterEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetStatus_FileAndFolderWithTheSameId_MarksTheFavoriteOneOnly(bool fileIsFavorite)
    {
        var file = File(7, "Report.docx");
        var folder = Folder(7);
        var mark = new Tag("favorite", TagType.Favorite, _account);

        await Manager(fileIsFavorite ? mark.AddEntry(file) : mark.AddEntry(folder)).SetStatusAsync([file], [folder]);

        file.IsFavorite.Should().Be(fileIsFavorite);
        folder.IsFavorite.Should().Be(fileIsFavorite ? null : true);
        folder.NeedsFavoriteCheck(_account).Should().BeFalse("the folder was looked up, whatever the answer");
    }

    [Fact]
    public async Task SetStatus_NewMarkOfAFolderWithTheSameId_DoesNotMarkTheFile()
    {
        var file = File(7, "Report.docx");
        var folder = Folder(7);

        await Manager(new Tag("new", TagType.New, _account, 1).AddEntry(folder)).SetStatusAsync([file], [folder]);

        file.IsNew.Should().BeFalse();
        folder.IsFavorite.Should().BeNull();
    }

    private static EntryStatusManager Manager(params Tag[] marks)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["core:base-domain"] = "localhost",
            ["files:docservice:url:api"] = "http://docs.test/api.js",
            ["FileFormats:0:Name"] = "xlsx",
            ["FileFormats:0:Actions:0"] = "edit",
            ["FileFormats:0:Actions:1"] = "customfilter",
            ["FileFormats:1:Name"] = "docx",
            ["FileFormats:1:Actions:0"] = "edit"
        }).Build();

        var coreBaseSettings = new CoreBaseSettings(configuration);
        var coreSettings = new CoreSettings(DefaultResultProxy<ITenantService>.Create(), coreBaseSettings, configuration, null!);
        var links = new FilesLinkUtility(null!, null!, coreBaseSettings, coreSettings, configuration, null!, null!);

        // the reads made for one kind of entries only are not answered: a page of both takes one read
        var tagDao = StubProxy<ITagDao<int>>.Create(new() { [nameof(ITagDao<>.GetMarksAsync)] = _ => marks.ToAsyncEnumerable() });
        var daoFactory = StubProxy<IDaoFactory>.Create(new() { [nameof(IDaoFactory.GetTagDao)] = _ => tagDao });

        return new EntryStatusManager(daoFactory, TestAccount.SignIn(_account), null!, new FileUtility(new FileUtilityConfiguration(configuration), links, null!));
    }

    private static File<int> File(int id, string title)
    {
        return new File<int>(null) { Id = id, Title = title };
    }

    private static Folder<int> Folder(int id)
    {
        return new Folder<int>(null) { Id = id, FolderType = FolderType.DEFAULT };
    }
}
