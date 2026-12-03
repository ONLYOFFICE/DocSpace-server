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

namespace ASC.Files.Tests.Tests._08_Privacy.ExternalLinks;

/// <summary>
/// A visitor of a link of an item in a private room reads only. The document opens for viewing on the public address
/// the browser downloads the ciphertext from, also when the visitor asks for the edit mode. A visitor who has not signed
/// in reaches no operation that changes data (401: none of them is open without signing in). A signed-in visitor who is
/// not a member gets 403 for an upload, a new folder, a rename, a delete, a move and a link of their own, the editor's
/// save for them is refused, and without the cookie of the link session the file does not open at all.
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class PrivateLinkReadOnlyTests(AspireAppFixture fixture) : PrivateLinkTestBase(fixture)
{
    private sealed record Visit(int RoomId, int FolderId, int FileId, string Title, string Token, string[] Session, User? Visitor);

    /// <summary>A folder link with key material, a file in the folder, and a link session opened by its proof.</summary>
    private async Task<Visit> VisitFolderLink(User? visitor = null)
    {
        var proof = Proof.New();
        var room = await CreateRoomAsOwner();
        var folderId = await CreateFolderIn(room.Id);
        var file = await UploadEncryptedFileInfo(folderId, "inside.docx");
        using var response = await PutFolderLink(folderId, new LinkBody { LinkProofHash = proof.Hash });
        ((int)response.StatusCode).Should().Be(200);
        var token = (await SharedLinkOf(response)).GetProperty("requestToken").GetString()!;

        await _filesClient.Authenticate(visitor);
        var session = await OpenLinkSession(token, proof);

        return new Visit(room.Id, folderId, file.Id, file.Title, token, session, visitor);
    }

    private async Task<Visit> VisitAsNonMember() => await VisitFolderLink(await InviteContact(EmployeeType.RoomAdmin));

    /// <summary>
    /// Calls the API through the SDK as the visitor, on the link token and, unless told otherwise, with the cookie of the
    /// link session, and returns the status code: 200 for an answer, the code of the refusal otherwise.
    /// </summary>
    private async Task<(HttpStatusCode Status, T? Answer, string Text)> OnLink<T>(Visit visit, Func<Task<T>> call, bool withSession = true)
    {
        await _filesClient.Authenticate(visit.Visitor);

        try
        {
            return (HttpStatusCode.OK, await CallOnLink(visit.Token, withSession ? visit.Session : [], call), "");
        }
        catch (ApiException exception)
        {
            return ((HttpStatusCode)exception.ErrorCode, default, exception.ErrorContent!.ToString()!);
        }
    }

    private Task<(HttpStatusCode Status, ConfigurationDto? Answer, string Text)> OpenEdit(Visit visit, bool edit = false, bool withSession = true) =>
        OnLink(visit, async () => (await _filesApi.OpenEditFileAsync(visit.FileId, edit: edit ? true : null, cancellationToken: TestContext.Current.CancellationToken)).Response, withSession);

    private Task<(HttpStatusCode Status, ChunkedUploadSessionDto? Answer, string Text)> StartUpload(Visit visit) =>
        OnLink(visit, async () => (await _filesOperationsApi.CreateUploadSessionInFolderAsync(
            visit.FolderId, new SessionRequest($"{Guid.NewGuid()}.docx", 1024, encrypted: true), TestContext.Current.CancellationToken)).Response);

    private Task<(HttpStatusCode Status, FolderDto? Answer, string Text)> CreateFolder(Visit visit) =>
        OnLink(visit, async () => (await _foldersApi.CreateFolderAsync(visit.FolderId, new CreateFolder("Visitor folder"), TestContext.Current.CancellationToken)).Response);

    private Task<(HttpStatusCode Status, FileDto? Answer, string Text)> Rename(Visit visit) =>
        OnLink(visit, async () => (await _filesApi.UpdateFileAsync(visit.FileId, new UpdateFileRequest(title: "renamed.docx"), TestContext.Current.CancellationToken)).Response);

    private Task<(HttpStatusCode Status, List<FileOperationDto>? Answer, string Text)> Delete(Visit visit) =>
        OnLink(visit, async () => (await _filesOperationsApi.DeleteBatchItemsAsync(
            new DeleteBatchRequestDto(fileIds: [new DeleteBatchRequestDtoAllOfFileIds(visit.FileId)], immediately: true), TestContext.Current.CancellationToken)).Response);

    private Task<(HttpStatusCode Status, List<FileOperationDto>? Answer, string Text)> Move(Visit visit) =>
        OnLink(visit, async () => (await _filesOperationsApi.MoveBatchItemsAsync(new BatchRequestDto
        {
            FileIds = [new(visit.FileId)],
            FolderIds = [],
            DestFolderId = new(visit.RoomId),
            ConflictResolveType = FileConflictResolveType.Skip
        }, TestContext.Current.CancellationToken)).Response);

    private Task<(HttpStatusCode Status, FileShareDto? Answer, string Text)> SetOwnLink(Visit visit) =>
        OnLink(visit, async () => (await _filesApi.SetFileExternalLinkAsync(
            visit.FileId, new FileLinkRequest(Guid.NewGuid(), FileShare.Read), TestContext.Current.CancellationToken)).Response);

    private async Task<FileDto> FileAsOwner(int fileId)
    {
        await _filesClient.Authenticate(Owner);

        return (await _filesApi.GetFileInfoAsync(fileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
    }

    [Fact]
    public async Task Visitor_OpensTheDocumentForViewing_OnThePublicAddress()
    {
        var visit = await VisitFolderLink();

        var (status, config, _) = await OpenEdit(visit);
        await _filesClient.Authenticate(Owner);
        var ownerUrl = (await _filesApi.OpenEditFileAsync(visit.FileId, cancellationToken: TestContext.Current.CancellationToken)).Response.Document.Url;

        status.Should().Be(HttpStatusCode.OK);
        config!.EditorConfig.Mode.Should().Be("view");
        config.Document.Permissions.Edit.Should().BeFalse();
        new Uri(config.Document.Url).Authority
            .Should().Be(new Uri(ownerUrl).Authority, "the browser downloads the ciphertext from the address a member gets");
    }

    [Fact]
    public async Task Visitor_AskingForTheEditMode_StillGetsTheViewMode()
    {
        var visit = await VisitFolderLink();

        var (status, config, _) = await OpenEdit(visit, edit: true);

        status.Should().Be(HttpStatusCode.OK);
        config!.EditorConfig.Mode.Should().Be("view");
    }

    [Fact]
    public async Task Visitor_WhoHasNotSignedIn_ReachesNoOperationThatChangesData()
    {
        var visit = await VisitFolderLink();

        var upload = await StartUpload(visit);
        var folder = await CreateFolder(visit);
        var rename = await Rename(visit);
        var delete = await Delete(visit);
        var link = await SetOwnLink(visit);

        // Only the rename is open without signing in, and the file security refuses it; the others need an account.
        new[] { upload.Status, folder.Status, rename.Status, delete.Status, link.Status }
            .Should().Equal(HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized);
        (await FileAsOwner(visit.FileId)).Title.Should().Be(visit.Title);
    }

    [Fact]
    public async Task SignedInVisitorWhoIsNoMember_OpensForViewing_EvenAskingForTheEditMode()
    {
        var visit = await VisitAsNonMember();

        var (status, config, _) = await OpenEdit(visit, edit: true);

        status.Should().Be(HttpStatusCode.OK);
        config!.EditorConfig.Mode.Should().Be("view");
    }

    [Fact]
    public async Task SignedInVisitorWithoutTheSessionCookie_CannotOpenTheFile()
    {
        var visit = await VisitAsNonMember();

        var (status, _, _) = await OpenEdit(visit, withSession: false);

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SignedInVisitor_CannotStartAnUpload()
    {
        var visit = await VisitAsNonMember();

        var (status, _, _) = await StartUpload(visit);

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SignedInVisitor_CannotCreateAFolder()
    {
        var visit = await VisitAsNonMember();

        var (status, _, _) = await CreateFolder(visit);

        status.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SignedInVisitor_CannotRenameAFile()
    {
        var visit = await VisitAsNonMember();

        var (status, _, _) = await Rename(visit);

        status.Should().Be(HttpStatusCode.Forbidden);
        (await FileAsOwner(visit.FileId)).Title.Should().Be(visit.Title);
    }

    [Fact]
    public async Task SignedInVisitor_CannotSetALinkOfTheirOwn()
    {
        var visit = await VisitAsNonMember();

        var (status, _, text) = await SetOwnLink(visit);

        status.Should().Be(HttpStatusCode.Forbidden, text);
        await _filesClient.Authenticate(Owner);
        (await FileLinkCount(visit.FileId)).Should().Be(0);
    }

    [Fact]
    public async Task SignedInVisitor_CannotDeleteAFile()
    {
        var visit = await VisitAsNonMember();

        var (status, _, _) = await Delete(visit);

        await AssertRefusedOperation(status, visit);
    }

    [Fact]
    public async Task SignedInVisitor_CannotMoveAFile()
    {
        var visit = await VisitAsNonMember();

        var (status, _, _) = await Move(visit);

        await AssertRefusedOperation(status, visit);
    }

    /// <summary>
    /// A file operation is queued before its rights are checked, so the refusal may come as the error of the finished
    /// operation; either way the file stays where it was.
    /// </summary>
    private async Task AssertRefusedOperation(HttpStatusCode status, Visit visit)
    {
        if (status == HttpStatusCode.OK)
        {
            var finished = await PollUntil(
                async () => (await OnLink(visit, async () => (await _filesOperationsApi.GetOperationStatusesAsync(cancellationToken: TestContext.Current.CancellationToken)).Response)).Answer ?? [],
                ops => ops.TrueForAll(o => o.Finished),
                TimeSpan.FromSeconds(30));

            finished.Should().NotBeEmpty()
                .And.OnlyContain(o => !string.IsNullOrEmpty(o.Error), "the operation is refused");
        }
        else
        {
            status.Should().Be(HttpStatusCode.Forbidden);
        }

        var file = await FileAsOwner(visit.FileId);
        file.FolderId.Should().Be(visit.FolderId);
        file.RootFolderType.Should().NotBe(FolderType.TRASH);
    }

    [Fact]
    public async Task SignedInVisitor_SaveFromTheEditor_IsRefused()
    {
        var visit = await VisitAsNonMember();
        await _filesClient.Authenticate(Owner);
        var config = (await _filesApi.OpenEditFileAsync(visit.FileId, cancellationToken: TestContext.Current.CancellationToken)).Response;
        var version = (await FileAsOwner(visit.FileId)).Version;

        var payload = JsonSerializer.Serialize(new
        {
            key = config.Document.Key,
            status = 2,
            url = "http://127.0.0.1:1/never-downloaded",
            filetype = "docx",
            users = new[] { visit.Visitor!.Id.ToString() },
            encrypted = true
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(config.EditorConfig.CallbackUrl).PathAndQuery)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { token = SignAsDocumentServer(payload) }), Encoding.UTF8, "application/json")
        };
        using var response = await _filesClient.SendAsync(request, TestContext.Current.CancellationToken);
        var answer = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        answer.Should().Contain("\"error\":1").And.Contain("permissions to edit");
        (await FileAsOwner(visit.FileId)).Version.Should().Be(version);
    }
}
