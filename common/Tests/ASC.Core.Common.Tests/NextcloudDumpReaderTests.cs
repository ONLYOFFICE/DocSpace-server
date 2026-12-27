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
/// Covers how the rows of a table are read out of the database dump of a Nextcloud backup.
/// </summary>
[Trait("Category", "Migration")]
[Trait("Feature", "Nextcloud")]
public sealed class NextcloudDumpReaderTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        File.Delete(_path);
    }

    private List<string> Read(string dump, string table = "oc_filecache")
    {
        File.WriteAllText(_path, dump);

        return NextcloudDumpReader.ReadRows(_path, table, values => string.Join('|', values));
    }

    /// <summary>
    /// The files and the shares of a statement the dump breaks off are not taken: the folder of a file may be after the
    /// break, and a file without its folder stops the import of the user.
    /// </summary>
    [Fact]
    public void ReadFiles_StatementsTheDumpBreaksOff_AreLeftOut()
    {
        File.WriteAllText(_path,
            "INSERT INTO `oc_filecache` VALUES (1,7,'files'),(2,8,'files');\n" +
            "INSERT INTO `oc_share` VALUES (5,0,'anna',3,4,5,6,7,8,9,1,11,31);\n" +
            "INSERT INTO `oc_share` VALUES\n(6,0,'boris',3,4,5,6,7,8,9,1,11,31),\n");
        var complete = NextcloudWorkspaceMigrator.ReadFiles(_path, ["7"]);

        complete.Keys.Should().Equal("7");
        complete["7"].Should().ContainSingle().Which.Share.Select(s => s.ShareWith).Should().Equal("anna");

        File.WriteAllText(_path, "INSERT INTO `oc_filecache` VALUES (1,7,'files');\nINSERT INTO `oc_filecache` VALUES\n(2,7,'files/a/b.txt'),\n");

        NextcloudWorkspaceMigrator.ReadFiles(_path, ["7"])["7"].Select(f => f.Path).Should().Equal("files");
    }

    [Theory]
    [InlineData("INSERT INTO `oc_filecache` VALUES (1,7,'files'),(2,7,'files/a.txt');\n")]
    [InlineData("INSERT INTO `oc_filecache` VALUES\n(1,7,'files'),\n(2,7,'files/a.txt');\n")]
    [InlineData("INSERT INTO `oc_filecache` VALUES\r\n(1,7,'files'),\r\n(2,7,'files/a.txt'); \r\n")]
    public void ReadRows_OneInsert_InEveryLayout(string dump)
    {
        Read("INSERT INTO `oc_share` VALUES (9);\n" + dump + "INSERT INTO `oc_users` VALUES (8);\n")
            .Should().Equal("1|7|files", "2|7|files/a.txt");
    }

    [Fact]
    public void ReadRows_TableSplitOverSeveralInserts_ReadsAllOfThem()
    {
        // mysqldump starts a new INSERT each time a statement reaches its buffer size
        Read("INSERT INTO `oc_filecache` VALUES (1,7,'files'),(2,7,'files/a.txt');\n" +
             "INSERT INTO `oc_filecache` VALUES (3,7,'files/b.txt');\n" +
             "INSERT INTO `oc_filecache` VALUES\n(4,7,'files/c.txt');\n")
            .Should().Equal("1|7|files", "2|7|files/a.txt", "3|7|files/b.txt", "4|7|files/c.txt");
    }

    [Fact]
    public void ReadRows_CopyBlock_EndsAtItsLastLineAndUnescapesValues()
    {
        Read("COPY public.oc_filecache_extended (id) FROM stdin;\n5\n\\.\n" +
             "COPY public.oc_filecache (fileid, storage, path) FROM stdin;\n1\t7\tfiles/a\\\\b\n2\t7\t\\N\n\\.\n" +
             "3\t7\tnot a row\n")
            .Should().Equal(@"1|7|files/a\b", "2|7|NULL");
    }

    [Fact]
    public void ReadRows_InsertThatEndsTheFile_IsRead()
    {
        Read("INSERT INTO `oc_filecache` VALUES (1,7,'files'),(2,7,'files/a.txt');").Should().Equal("1|7|files", "2|7|files/a.txt");
    }

    [Fact]
    public void ReadRows_NoDataForTheTable_IsNull()
    {
        Read("INSERT INTO `oc_filecache_extended` VALUES (1);\n").Should().BeNull();
    }

    [Fact]
    public void ReadRows_StatementTheDumpBreaksOff_IsLeftOut()
    {
        Read("INSERT INTO `oc_filecache` VALUES (1,7,'files');\nINSERT INTO `oc_filecache` VALUES\n(2,7,'files/a.txt'),\n")
            .Should().Equal("1|7|files");
    }

    [Fact]
    public void ReadRows_RowsTheCallerSkips_AreNotKept()
    {
        File.WriteAllText(_path, "INSERT INTO `oc_filecache` VALUES (1,7,'files'),(2,1,'appdata'),(3,7,'files/a.txt');\n");

        NextcloudDumpReader.ReadRows(_path, "oc_filecache", values => values[1] == "7" ? values[0] : null)
            .Should().Equal("1", "3");
    }
}
