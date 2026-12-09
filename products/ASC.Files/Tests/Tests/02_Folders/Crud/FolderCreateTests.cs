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

namespace ASC.Files.Tests.Tests._02_Folders.Crud;

[Trait("Category", "CRUD")]
[Trait("Feature", "Folders")]
public class FolderCreateTests(
    AspireAppFixture fixture)
    : BaseTest(fixture)
{
    public static TheoryData<string> FolderNames =>
    [
        "Folder with spaces",
        "Special_Chars-Folder",
        "Nested.Folder"
    ];

    public static TheoryData<FolderType> SystemFolderTypesData =>
    [
        FolderType.Archive,
        FolderType.TRASH,
        FolderType.VirtualRooms,
        FolderType.LegacyAiAgents,
        FolderType.Forms
    ];
    
    [Fact]
    public async Task CreateFolder_InRoom_Owner_ReturnsOk()
    {
        var room = await CreateCustomRoom("Autotest Room For Folder Creation");

        var createdFolder = await CreateFolder("Autotest Folder", room.Id);

        createdFolder.Should().NotBeNull();
        createdFolder.Title.Should().Be("Autotest Folder");
        createdFolder.ParentId.Should().Be(room.Id);
        createdFolder.Id.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task CreateFolder_InMyDocuments_Owner_ReturnsOk()
    {
        var folderName = "Test folder";
        var createdFolder = await CreateFolder(folderName, FolderType.USER, Owner);
        
        createdFolder.Should().NotBeNull();
        createdFolder.Title.Should().Be(folderName);
    }
    
    [Fact]
    public async Task CreateFolder_InMyDocuments_RoomAdmin_ReturnsOk()
    {
        var folderName = "Test folder";
        var roomAdmin = await InviteContact(EmployeeType.RoomAdmin);
        
        var createdFolder = await CreateFolder(folderName, FolderType.USER, roomAdmin);
        
        createdFolder.Should().NotBeNull();
        createdFolder.Title.Should().Be(folderName);
    }
    
    [Fact]
    public async Task CreateFolder_InMyDocuments_User_ReturnsOk()
    {
        var folderName = "Test folder";
        var user = await InviteContact(EmployeeType.User);
        
        var createdFolder = await CreateFolder(folderName, FolderType.USER, user);

        createdFolder.Should().NotBeNull();
        createdFolder.Title.Should().Be(folderName);
    }
    
    [Theory]
    [MemberData(nameof(FolderNames))]
    public async Task CreateVariousFolder_InMyDocuments_Owner_ReturnsOk(string folderName)
    {
        var createdFolder = await CreateFolder(folderName, FolderType.USER, Owner);
        
        createdFolder.Should().NotBeNull();
        createdFolder.Title.Should().Be(folderName);
    }
    
    [Fact]
    public async Task CreateFolder_ParentFolderDoesNotExist_ReturnsFail()
    {
        await _filesClient.Authenticate(Owner);
        
        // Arrange
        var folderRequest = new CreateFolder("Test Folder");
        
        // Act & Assert
        await Assert.ThrowsAsync<ApiException>(
            async () => await _foldersApi.CreateFolderAsync(
                Random.Shared.Next(10000, 20000), 
                folderRequest, 
                cancellationToken: TestContext.Current.CancellationToken));
    }
    
    [Theory]
    [MemberData(nameof(SystemFolderTypesData))]
    public async Task CreateFolder_InSystemFolder_Owner_ReturnsOk(FolderType folderType)
    {
        var exception = await Assert.ThrowsAsync<ApiException>(async () => await CreateFolder("Test System Folder", folderType, Owner));

        exception.ErrorCode.Should().Be(403);
    }

    [Fact]
    public async Task CreateFolder_InAiRoomKnowledge_Owner_Returns403()
    {
        await _filesClient.Authenticate(Owner);

        var aiRoom = await CreateAiRoom("Autotest AI Room For Knowledge Subfolder");
        var knowledgeId = await GetKnowledgeFolderIdAsync(aiRoom.Id);

        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await CreateFolder("Autotest Knowledge Subfolder", knowledgeId));

        exception.ErrorCode.Should().Be(403);

        var content = (await _foldersApi.GetFolderByFolderIdAsync(knowledgeId, cancellationToken: TestContext.Current.CancellationToken)).Response;

        content.Folders.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateFolder_BlankTitle_Returns400AndCreatesNothing(string title)
    {
        await _filesClient.Authenticate(Owner);
        var parent = await CreateFolder("Autotest Blank Title Parent", FolderType.USER, Owner);

        var exception = await Assert.ThrowsAsync<ApiException>(async () =>
            await _foldersApi.CreateFolderAsync(parent.Id, new CreateFolderRequest(title), TestContext.Current.CancellationToken));

        exception.ErrorCode.Should().Be(400);

        var content = (await _foldersApi.GetFolderByFolderIdAsync(parent.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        content.Folders.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateFolder_NameLongerThan165Chars_Returns400()
    {
        await _filesClient.Authenticate(Owner);
        
        // Arrange
        var longFolderName = new string('a', 166); // 166 characters
        var folderRequest = new CreateFolder(longFolderName);
        
        // Act & Assert
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _foldersApi.CreateFolderAsync(
                await GetUserFolderIdAsync( Owner), 
                folderRequest, 
                cancellationToken: TestContext.Current.CancellationToken));
        
        exception.ErrorCode.Should().Be(400);
    }
    
    [Fact]
    public async Task CreateFolder_WithSameNameInSameParent_ReturnsFolderExistsError()
    {
        await _filesClient.Authenticate(Owner);
        
        // Arrange
        var folderName = "Duplicate Folder";
        var parentFolderId = await GetUserFolderIdAsync( Owner);
        
        // Create first folder
        var firstFolder = await CreateFolder(folderName, parentFolderId);
        firstFolder.Should().NotBeNull();
        
        // Act & Assert
        var secondFolder =  await CreateFolder(folderName, parentFolderId);
        
        // Assert
        secondFolder.Should().NotBeNull();
        secondFolder.Title.Should().Be(folderName);
        secondFolder.ParentId.Should().Be(parentFolderId);
    }
    
    [Fact]
    public async Task CreateNestedFolders_ReturnsOk()
    {
        await _filesClient.Authenticate(Owner);
        
        // Arrange
        var parentFolderName = "Parent Folder";
        var childFolderName = "Child Folder";
        
        // Create parent folder
        var parentFolder = await CreateFolder(parentFolderName, FolderType.USER, Owner);
        parentFolder.Should().NotBeNull();
        
        // Create child folder inside parent folder
        var childFolder = await CreateFolder(childFolderName, parentFolder.Id);
        
        // Assert
        childFolder.Should().NotBeNull();
        childFolder.Title.Should().Be(childFolderName);
        childFolder.ParentId.Should().Be(parentFolder.Id);
    }
}
