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

namespace ASC.Files.Tests.Tests._01_Files.Editing;

/// <summary>
/// The callback of the document server (<c>filehandler.ashx?action=track</c>) names the editor's address in its URL, and
/// what the callback does is recorded with that address. The test plays the callback as <c>PrivateRoomEditorTests</c>
/// does: the URL and the document key come from the editor configuration, the token is signed with the secret of the
/// stack. A callback the handler refuses, for its key or for its token, records nothing. The handler refuses with a
/// 403 exception, which the exception handler of the file handler answers as 500 today, so the tests of a refusal
/// assert that the callback is not accepted and leave the status alone.
/// </summary>
[Trait("Category", "Editing")]
[Trait("Feature", "Files")]
public class EditingCallbackClientAddressTests(AspireAppFixture fixture) : EditingTestBase(fixture)
{
    // TEST-NET-3 (RFC 5737): never an address the test client connects from.
    private const string EditorAddress = "203.0.113.21";
    private const string RefusedAddress = "203.0.113.22";

    private const string AddressParameter = "request-x-real-ip";
    private const string KeyParameter = "stream_auth";

    // The callback of an editing session (status 1) that a user has just joined (action type 1).
    private const int EditingStatus = 1;
    private const int ConnectAction = 1;

    public enum Refusal
    {
        Key,
        Token
    }

    [Fact]
    public async Task EditingCallback_WithItsKeyAndToken_RecordsTheOpeningWithTheAddressOfItsUrl()
    {
        // Arrange
        var (file, callbackUrl, docKey) = await OpenForEditing();

        // Act
        using var response = await SendEditingCallback(callbackUrl, docKey, EditorAddress);
        var answer = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var openings = await PollOpeningsAsync(file.Id, o => o.Count > 0);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        answer.Should().Contain("\"error\":0");
        openings.Should().ContainSingle("the callback of a user who joined the session is recorded once")
            .Which.Ip.Should().Be(EditorAddress, "the record carries the address the callback's URL names, not the connection's");
    }

    [Theory]
    [InlineData(Refusal.Key)]
    [InlineData(Refusal.Token)]
    public async Task EditingCallback_RefusedForItsKeyOrToken_RecordsNothing(Refusal refusal)
    {
        // Arrange
        var (file, callbackUrl, docKey) = await OpenForEditing();

        // Act - the refused callback first, then an accepted one, so that there is a record to wait for
        using var refused = await SendEditingCallback(callbackUrl, docKey, RefusedAddress, refusal);
        var refusedAnswer = await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var accepted = await SendEditingCallback(callbackUrl, docKey, EditorAddress);
        var openings = await PollOpeningsAsync(file.Id, o => o.Count > 0);

        // Assert
        refused.IsSuccessStatusCode.Should().BeFalse("a callback with a wrong key or token is refused");
        refusedAnswer.Should().NotContain("\"error\":0");
        accepted.StatusCode.Should().Be(HttpStatusCode.OK);
        openings.Select(o => o.Ip).Should().Equal([EditorAddress], "only the accepted callback is on record");
    }

    private async Task<(FileDto File, string CallbackUrl, string DocKey)> OpenForEditing()
    {
        await _filesClient.Authenticate(Owner);
        // the audit trail is read through the Web.Api client, which carries its own credentials
        await _webApiClient.Authenticate(Owner);

        var file = await CreateFileInMy($"Autotest callback {Guid.NewGuid():N}.docx", Owner);
        var config = (await _filesApi.OpenEditFileAsync(file.Id, cancellationToken: TestContext.Current.CancellationToken)).Response;

        return (file, config.EditorConfig.CallbackUrl, config.Document.Key);
    }

    /// <summary>
    /// Plays the callback a document server sends while a file is being edited, with <paramref name="address"/> as
    /// the editor's address in its URL. <paramref name="refusal"/> spoils the key of the URL or signs the token with
    /// another secret.
    /// </summary>
    private async Task<HttpResponseMessage> SendEditingCallback(string callbackUrl, string docKey, string address, Refusal? refusal = null)
    {
        var callback = new Uri(callbackUrl);
        var query = HttpUtility.ParseQueryString(callback.Query);

        query[AddressParameter].Should().NotBeNullOrEmpty("the callback URL names the address of the request that opened the editor");
        query[AddressParameter] = address;

        if (refusal == Refusal.Key)
        {
            var key = query[KeyParameter]!;
            query[KeyParameter] = key[..^1] + (key[^1] == '0' ? '1' : '0');
        }

        var payload = JsonSerializer.Serialize(new
        {
            key = docKey,
            status = EditingStatus,
            users = new[] { Owner.Id.ToString() },
            actions = new[] { new { type = ConnectAction, userid = Owner.Id.ToString() } }
        });
        var token = refusal == Refusal.Token ? SignAsDocumentServer(payload, "not the secret of the stack") : SignAsDocumentServer(payload);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{callback.AbsolutePath}?{query}");
        request.Content = new StringContent(JsonSerializer.Serialize(new { token }), Encoding.UTF8, "application/json");

        return await _filesClient.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>The "file opened for editing" records of the file, polled on a deadline; the last state is returned.</summary>
    private async Task<List<AuditEventDto>> PollOpeningsAsync(int fileId, Func<List<AuditEventDto>, bool> until)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var events = (await _auditTrailDataApi.GetLastAuditEventsAsync(TestContext.Current.CancellationToken)).Response ?? [];
            var openings = events
                .Where(e => e.ActionId == MessageAction.FileOpenedForChange && e.Target != null && e.Target.Contains(fileId.ToString(CultureInfo.InvariantCulture)))
                .ToList();

            if (until(openings) || DateTime.UtcNow >= deadline)
            {
                return openings;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
