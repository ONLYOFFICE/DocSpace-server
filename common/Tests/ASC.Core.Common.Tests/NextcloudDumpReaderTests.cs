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

    /// <summary>
    /// The files and the shares of all users are read in one pass, so a row that cannot be read must not cost the
    /// other users their files. A share whose file has a comma in its name used to be cut at the comma, and its
    /// rights were then read from a piece of the name.
    /// </summary>
    [Fact]
    public void ReadFiles_ShareOfAFileWithACommaInItsName_KeepsTheFilesOfEveryUser()
    {
        File.WriteAllText(_path,
            "INSERT INTO `oc_filecache` VALUES (1,7,'files'),(2,7,'files/Report, final.pdf'),(3,8,'files'),(4,8,'files/b.txt');\n" +
            "INSERT INTO `oc_share` VALUES (5,0,'boris',NULL,'anna','anna',NULL,'file','2','/Report, final.pdf',2,'/Report, final.pdf',19);\n");

        var files = NextcloudWorkspaceMigrator.ReadFiles(_path, ["7", "8"]);

        files.Keys.Should().BeEquivalentTo("7", "8");
        files["8"].Select(f => f.Path).Should().Equal("files", "files/b.txt");
        files["7"].Select(f => f.Path).Should().Equal("files", "files/Report, final.pdf");
        var share = files["7"][1].Share.Should().ContainSingle().Which;
        share.ShareWith.Should().Be("boris");
        share.Premissions.Should().Be(19);
    }

    /// <summary>
    /// A row whose numbers cannot be read (a share without a file) is left out and counted for the log of the
    /// import; the rows around it are kept.
    /// </summary>
    [Fact]
    public void ReadFiles_RowsWhoseNumbersCannotBeRead_AreSkippedAndCounted()
    {
        File.WriteAllText(_path,
            "INSERT INTO `oc_filecache` VALUES (1,7,'files'),('x',7,'files/broken'),(2,7,'files/a.txt');\n" +
            "INSERT INTO `oc_share` VALUES (5,0,'boris',3,4,5,6,7,8,9,NULL,11,31),(6,0,'vera',3,4,5,6,7,8,9,2,11,31),(7,0,'short');\n");
        var skipped = new Dictionary<string, int>();

        var files = NextcloudWorkspaceMigrator.ReadFiles(_path, ["7"], skipped.Add);

        files["7"].Select(f => f.Path).Should().Equal("files", "files/a.txt");
        files["7"][1].Share.Select(s => s.ShareWith).Should().Equal("vera");
        skipped.Should().Equal(new Dictionary<string, int> { ["oc_filecache"] = 1, ["oc_share"] = 2 });
    }

    /// <summary>A row of the files table with fewer values than a file needs is counted like one that cannot be read.</summary>
    [Fact]
    public void ReadFiles_RowsWithTooFewValues_AreSkippedAndCounted()
    {
        File.WriteAllText(_path, "INSERT INTO `oc_filecache` VALUES (1,7,'files'),(8,7),(9),(2,7,'files/a.txt');\n");
        var skipped = new Dictionary<string, int>();

        var files = NextcloudWorkspaceMigrator.ReadFiles(_path, ["7"], skipped.Add);

        files["7"].Select(f => f.Path).Should().Equal("files", "files/a.txt");
        skipped.Should().Equal(new Dictionary<string, int> { ["oc_filecache"] = 2 });
    }

    /// <summary>
    /// A statement the dump breaks off is left out whole, the rows of it that cannot be read too: the count for the
    /// log of the import is of the rows of the statements that were read.
    /// </summary>
    [Fact]
    public void ReadFiles_UnreadableRowsOfAStatementTheDumpBreaksOff_AreNotCounted()
    {
        File.WriteAllText(_path,
            "INSERT INTO `oc_filecache` VALUES (1,7,'files'),(2,7,'files/a.txt');\n" +
            "INSERT INTO `oc_filecache` VALUES\n(8,7),\n('x',7,'files/broken'),\nUNLOCK TABLES;\n" +
            "INSERT INTO `oc_share` VALUES\n(7,0,'short'),\nUNLOCK TABLES;\n");
        var skipped = new Dictionary<string, int>();

        var files = NextcloudWorkspaceMigrator.ReadFiles(_path, ["7"], skipped.Add);

        files["7"].Select(f => f.Path).Should().Equal("files", "files/a.txt");
        skipped.Should().BeEmpty();
    }

    [Fact]
    public void ReadGroups_GroupsWithTheirUsers_AreRead()
    {
        File.WriteAllText(_path,
            "INSERT INTO `oc_groups` VALUES ('admin','Admins'),('staff','Staff');\n" +
            "INSERT INTO `oc_group_user` VALUES ('admin','anna'),('staff','anna'),('staff','boris');\n");

        var groups = NextcloudWorkspaceMigrator.ReadGroups(_path);

        groups.Keys.Should().Equal("admin", "staff");
        groups["admin"].Should().Equal("anna");
        groups["staff"].Should().Equal("anna", "boris");
    }

    /// <summary>
    /// The statement with the users of the groups is broken off, or the dump has none: the groups come without
    /// users, and the parse goes on.
    /// </summary>
    [Theory]
    [InlineData("INSERT INTO `oc_group_user` VALUES\n('admin','anna'),\nUNLOCK TABLES;\n")]
    [InlineData("")]
    public void ReadGroups_NoReadableUsersOfTheGroups_GroupsComeWithoutUsers(string usersOfGroups)
    {
        File.WriteAllText(_path, "INSERT INTO `oc_groups` VALUES ('admin','Admins');\n" + usersOfGroups);

        var groups = NextcloudWorkspaceMigrator.ReadGroups(_path);

        groups.Should().ContainKey("admin").WhoseValue.Should().BeEmpty();
    }

    /// <summary>
    /// The dump broke off the statement that lists a group: a user of that group is left out, and the users of the
    /// groups that were read are kept.
    /// </summary>
    [Fact]
    public void ReadGroups_UserOfAGroupTheDumpDoesNotList_IsLeftOut()
    {
        File.WriteAllText(_path,
            "INSERT INTO `oc_groups` VALUES ('admin','Admins');\n" +
            "INSERT INTO `oc_groups` VALUES\n('staff','Staff'),\nUNLOCK TABLES;\n" +
            "INSERT INTO `oc_group_user` VALUES ('staff','boris'),('admin','anna');\n");

        var groups = NextcloudWorkspaceMigrator.ReadGroups(_path);

        groups.Keys.Should().Equal("admin");
        groups["admin"].Should().Equal("anna");
    }

    [Fact]
    public void ReadGroups_NoDataForTheGroups_IsNull()
    {
        File.WriteAllText(_path, "INSERT INTO `oc_group_user` VALUES ('admin','anna');\n");

        NextcloudWorkspaceMigrator.ReadGroups(_path).Should().BeNull();
    }

    /// <summary>
    /// MySQL keeps the backslash before "%" and "_" outside a pattern: the value holds both characters
    /// (<c>MySqlQuotedTextEscapesTests.MySql_BackslashBeforePercentAndUnderscore_StaysInTheValue</c> asks a server).
    /// </summary>
    [Fact]
    public void ReadRows_BackslashBeforePercentOrUnderscore_StaysInTheValue()
    {
        Read("INSERT INTO `oc_filecache` VALUES (1,7,'files/50\\% off\\_x\\q');\n")
            .Should().Equal(@"1|7|files/50\% off\_xq");
    }

    [Fact]
    public void ReadRows_ValueInQuotes_IsOneValueWithoutItsEscapes()
    {
        // a comma, brackets that look like the end of a row, a quote written both ways, a backslash and a ";"
        Read("INSERT INTO `oc_filecache` VALUES (1,7,'files/a, b (1).txt'),(2,7,'files/it\\'s),(x''y.txt'),(3,7,'files/c\\\\d;'),(4,7,NULL);\n")
            .Should().Equal("1|7|files/a, b (1).txt", "2|7|files/it's),(x'y.txt", "3|7|files/c\\d;", "4|7|NULL");
    }

    /// <summary>
    /// The text of a statement inside a value is data: a profile field of a user of the source installation must
    /// not add rows to another table.
    /// </summary>
    [Fact]
    public void ReadRows_StatementTextInsideAValue_IsNotAStatement()
    {
        Read("INSERT INTO `oc_accounts_data` VALUES (1,'anna','twitter','INSERT INTO `oc_accounts` VALUES (\\'evil\\',\\'{}\\');'),(2,'anna','email','a@example.com');\n" +
             "INSERT INTO `oc_accounts` VALUES ('anna','{}');\n", "oc_accounts")
            .Should().Equal("anna|{}");
    }

    [Fact]
    public void ReadRows_StatementBrokenOffBeforeAnotherStatement_IsLeftOutAndTheNextOneIsRead()
    {
        Read("INSERT INTO `oc_filecache` VALUES\n(1,7,'files'),\n(2,7,'files/a.txt'),\n" +
             "INSERT INTO `oc_filecache` VALUES (3,7,'files/b.txt');\n")
            .Should().Equal("3|7|files/b.txt");
    }

    /// <summary>
    /// A statement the dump breaks off is left out whatever follows it: a line that is neither a row nor the end of
    /// the statement begins something else, and its ";" does not end the broken one.
    /// </summary>
    [Theory]
    [InlineData("UNLOCK TABLES;\n")]
    [InlineData("/*!40000 ALTER TABLE `oc_filecache` ENABLE KEYS */;\n")]
    [InlineData("-- Dump completed on 2026-12-01;\n")]
    [InlineData("\nCREATE TABLE `oc_share` (`id` bigint);\n")]
    public void ReadRows_StatementBrokenOffBeforeAnotherCommand_IsLeftOut(string next)
    {
        Read("INSERT INTO `oc_filecache` VALUES\n(1,7,'files'),\n(2,7,'files/a.txt'),\n" + next +
             "INSERT INTO `oc_filecache` VALUES (3,7,'files/b.txt');\n")
            .Should().Equal("3|7|files/b.txt");
    }

    /// <summary>
    /// The rows of a COPY block are data whatever table they belong to: a row of another table that begins with the
    /// text of a statement or of a COPY line adds nothing to this table.
    /// </summary>
    [Fact]
    public void ReadRows_StatementTextInARowOfAnotherCopyBlock_IsNotAStatement()
    {
        Read("COPY public.oc_appconfig (appid, configkey, configvalue) FROM stdin;\n" +
             "INSERT INTO `oc_filecache` VALUES (8,7,'files/evil');\tkey\tvalue\n" +
             "COPY public.oc_filecache (fileid, storage, path) FROM stdin;\n" +
             "9\t7\tfiles/evil too\n" +
             "\\.\n" +
             "COPY public.oc_filecache (fileid, storage, path) FROM stdin;\n1\t7\tfiles\n\\.\n")
            .Should().Equal("1|7|files");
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
