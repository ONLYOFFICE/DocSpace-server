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

namespace ASC.Files.Tests.Tests._01_Files.Docs;

/// <summary>
/// <c>POST /api/2.0/docs/builder</c> with scripts that really run in the document server: they only create
/// documents, so the document server never has to download a portal file. The document builder runs a line that
/// starts with builder.SaveFile as a command of its own, with quoted literals only; the portal moves those calls to
/// builderJS, so a loop and a name built in the script work.
/// </summary>
[Trait("Category", "DocumentServer")]
[Trait("Feature", "Docs")]
public class DocsBuilderRunTests(
    AspireAppFixture fixture)
    : DocsTestBase(fixture)
{
    [Fact]
    public async Task RunBuilderScript_SaveFileInALoopWithBuiltNames_SavesEveryFile()
    {
        // Arrange
        var room = await CreateEmptyRoom("Docs Builder Loop");
        var script = LoopScript(3, "\"cert_\" + (i + 1) + \".docx\"");

        // Act
        var operation = await Run(script, room.Id);

        // Assert
        operation.Error.Should().BeNullOrEmpty();
        (await TitlesIn(room.Id)).Should().BeEquivalentTo("cert_1.docx", "cert_2.docx", "cert_3.docx");
    }

    [Fact]
    public async Task RunBuilderScript_LoopThatSavesMoreThan20Files_FailsAndStoresNone()
    {
        // Arrange
        var room = await CreateEmptyRoom("Docs Builder Loop Limit");
        var script = LoopScript(21, "\"n_\" + i + \".docx\"");

        // Act
        var operation = await Run(script, room.Id);

        // Assert
        operation.Error.Should().Contain("The script saved 21 files, and at most 20 are allowed");
        (await TitlesIn(room.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task RunBuilderScript_DocumentCreatedInsideALoop_ExplainsWhatToChange()
    {
        // Arrange
        var room = await CreateEmptyRoom("Docs Builder Loop Create");
        const string script = "for (var i = 0; i < 2; i++) {\n  builder.CreateFile(\"docx\");\n  builder.SaveFile(\"docx\", \"c_\" + i + \".docx\");\n  builder.CloseFile();\n}";

        // Act
        var operation = await Run(script, room.Id);

        // Assert
        // the document service's own answer stays in front of the advice
        operation.Error.Should().Contain("(convertation, error -3)").And.Contain("A loop cannot create or close a document");
        (await TitlesIn(room.Id)).Should().BeEmpty();
    }

    // the literal names of before the change, now saved through builderJS too: one replaces a file, one is renamed
    [Fact]
    public async Task RunBuilderScript_LiteralNamesListedInOutputs_ReplaceAFileAndSaveUnderTheirTitle()
    {
        // Arrange
        var (room, file) = await CreateRoomWithDocx("Docs Builder Literal Outputs");
        await Fixture.WaitForDocumentServerAsync().WaitAsync(TestContext.Current.CancellationToken);
        const string script = "builder.CreateFile(\"docx\");\nbuilder.SaveFile(\"docx\", \"result.docx\");\nbuilder.SaveFile(\"docx\", \"copy.docx\");\nbuilder.CloseFile();";
        var outputs = new Dictionary<string, RunBuilderScriptOutputRequest>
        {
            ["result.docx"] = new(fileId: file.Id),
            ["copy.docx"] = new(folderId: room.Id, title: "Quarterly report.docx")
        };

        // Act
        var started = (await DocsApi.RunBuilderScriptAsync(new RunBuilderScriptRequestDto(script, outputs: outputs), TestContext.Current.CancellationToken)).Response;
        var operation = await WaitForRun(started.Id);

        // Assert
        operation.Error.Should().BeNullOrEmpty();
        (await _filesApi.GetFileInfoAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response.Version.Should().Be(file.Version + 1);
        (await TitlesIn(room.Id)).Should().BeEquivalentTo(file.Title, "Quarterly report.docx");
    }

    // what the document builder does with one name saved twice, on which the remarks of the endpoint rely
    [Fact]
    public async Task RunBuilderScript_LoopThatSavesOneNameThreeTimes_KeepsOneFile()
    {
        // Arrange
        var room = await CreateEmptyRoom("Docs Builder Loop Same Name");
        var script = LoopScript(3, "\"same.docx\"");

        // Act
        var operation = await Run(script, room.Id);

        // Assert
        operation.Error.Should().BeNullOrEmpty();
        (await TitlesIn(room.Id)).Should().BeEquivalentTo("same.docx");
    }

    // one document cleared before each save, which is how a loop makes files with different content
    private static string LoopScript(int count, string name)
    {
        return "builder.CreateFile(\"docx\");\n" +
               $"for (var i = 0; i < {count}; i++) {{\n" +
               "  Api.GetDocument().RemoveAllElements();\n" +
               "  var p = Api.CreateParagraph(); p.AddText(\"Certificate \" + i); Api.GetDocument().Push(p);\n" +
               $"  builder.SaveFile(\"docx\", {name});\n" +
               "}\n" +
               "builder.CloseFile();";
    }

    private async Task<FolderDto> CreateEmptyRoom(string title)
    {
        await _filesClient.Authenticate(Owner);
        await Fixture.WaitForDocumentServerAsync().WaitAsync(TestContext.Current.CancellationToken);

        return await CreateCustomRoom(title + " " + Guid.NewGuid().ToString()[..8]);
    }

    private async Task<FileOperationDto> Run(string script, int folderId)
    {
        var started = (await DocsApi.RunBuilderScriptAsync(new RunBuilderScriptRequestDto(script, folderId: folderId), TestContext.Current.CancellationToken)).Response;

        return await WaitForRun(started.Id);
    }

    private async Task<FileOperationDto> WaitForRun(string operationId)
    {
        // a build of a few documents takes seconds; the deadline is far above it and returns the last state seen
        var deadline = DateTime.UtcNow.AddMinutes(3);

        while (true)
        {
            var operation = (await _filesOperationsApi.GetOperationStatusesAsync(id: operationId, cancellationToken: TestContext.Current.CancellationToken)).Response
                .Single(status => status.Id == operationId);

            if (operation.Finished || DateTime.UtcNow >= deadline)
            {
                return operation;
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    private async Task<List<string>> TitlesIn(int folderId)
    {
        var content = (await _foldersApi.GetFolderByFolderIdAsync(folderId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return [.. content.Files.OfType<FileDto>().Select(file => file.Title)];
    }
}
