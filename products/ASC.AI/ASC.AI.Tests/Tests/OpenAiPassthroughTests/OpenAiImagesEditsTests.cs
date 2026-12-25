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

namespace ASC.AI.Tests.Tests.OpenAiPassthroughTests;

/// <summary>
/// <c>POST /api/2.0/ai/openai/{profileId}/v1/images/edits</c>: an image edit reaches the provider of the profile as the
/// multipart form it is, whether it is sent as one or wrapped in the JSON envelope of the editor's bridge.
/// </summary>
/// <remarks>
/// Raw on purpose: the published SDK does not hold the operation yet. The provider here is a third-party one, called by
/// the chat service itself. This stand has no AI gateway, so the way of the ONLYOFFICE provider through
/// <c>AiGatewayProxyController</c> is covered up to the call to the gateway by <c>AiGatewayProxyBodyTests</c> of
/// ASC.Core.Common.Tests.
/// </remarks>
[Trait("Category", "Passthrough")]
[Trait("Feature", "AI/OpenAiPassthrough")]
public class OpenAiImagesEditsTests(AspireAppFixture fixture) : ChatTests.ChatPart3TestBase(fixture)
{
    private const string FormType = "multipart/form-data; boundary=edit-boundary";

    // The picture is not valid UTF-8: a body read as text on the way would not arrive as it was sent.
    private static readonly byte[] _form =
    [
        .. "--edit-boundary\r\nContent-Disposition: form-data; name=\"prompt\"\r\n\r\na red circle\r\n"u8,
        .. "--edit-boundary\r\nContent-Disposition: form-data; name=\"image\"; filename=\"a.png\"\r\nContent-Type: image/png\r\n\r\n"u8,
        0x89, 0x50, 0x4E, 0x47, 0x00, 0xFF, 0x80,
        .. "\r\n--edit-boundary--\r\n"u8
    ];

    private static List<WireMock.IRequestMessage> EditsOf(StubModelProvider provider) =>
        provider.Server.LogEntries
            .Select(entry => entry.RequestMessage)
            .Where(message => message?.Path == "/v1/images/edits")
            .Select(message => message!)
            .ToList();

    private async Task<(StubModelProvider Provider, AiProfile Profile)> NewImageProfileAsync()
    {
        var provider = NewProvider();

        return (provider, await CreateCapableProfileAsync(provider, ImageOnlyCapabilities));
    }

    private async Task<(int Status, string Body)> EditAsync(string profileId, bool bridge)
    {
        using HttpContent content = bridge
            ? new StringContent(
                JsonSerializer.Serialize(new { multipartBase64 = Convert.ToBase64String(_form), contentType = FormType, stream = false }),
                Encoding.UTF8,
                "application/json")
            : new ByteArrayContent(_form);
        if (!bridge)
        {
            content.Headers.TryAddWithoutValidation("Content-Type", FormType);
        }

        using var response = await _aiChatClient.PostAsync(
            $"/api/2.0/ai/openai/{profileId}/v1/images/edits", content, TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImagesEdits_ByAUser_ReachesTheProviderAsTheFormItWasSentAs(bool bridge)
    {
        // Arrange
        var (provider, profile) = await NewImageProfileAsync();
        var user = await InviteContact(EmployeeType.User, TestContext.Current.CancellationToken);
        await _aiChatClient.Authenticate(user);

        // Act
        var (status, body) = await EditAsync(profile.Id, bridge);

        // Assert
        status.Should().Be(200, body);
        using var answer = JsonDocument.Parse(body);
        answer.RootElement.GetProperty("data")[0].GetProperty("b64_json").GetString().Should().NotBeNullOrEmpty();
        var forwarded = EditsOf(provider).Should().ContainSingle(provider.Describe()).Which;
        forwarded.BodyAsBytes.Should().Equal(_form);
        forwarded.Headers!["Content-Type"].Single().Should().Be(FormType);
    }

    [Fact]
    public async Task ImagesEdits_NeitherMultipartNorAnEnvelope_Answers400AndTheProviderIsNotAsked()
    {
        var (provider, profile) = await NewImageProfileAsync();

        using var response = await new RawApiClient(_aiChatClient).PostRawAsync(
            $"/api/2.0/ai/openai/{profile.Id}/v1/images/edits", """{"prompt":"a red circle"}""", TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(400, body);
        body.Should().Contain("invalid_request_error");
        EditsOf(provider).Should().BeEmpty(provider.Describe());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImagesEdits_ByAGuest_Answers403AndTheProviderIsNotAsked(bool bridge)
    {
        var (provider, profile) = await NewImageProfileAsync();
        var guest = await InviteGuest(TestContext.Current.CancellationToken);
        await _aiChatClient.Authenticate(guest);

        var (status, body) = await EditAsync(profile.Id, bridge);

        status.Should().Be(403, body);
        EditsOf(provider).Should().BeEmpty(provider.Describe());
    }

    /// <summary>
    /// The stand has no gateway, so a request that gets as far as the key is refused for that; 400 shows that the
    /// <c>Content-Type</c> is judged first.
    /// </summary>
    [Theory]
    [InlineData("/api/2.0/ai/gateway/images/edits")]
    [InlineData("/api/2.0/ai/gateway/byok/8d6a4c1e-2f0b-4d8e-9c37-5a1f0e2b7c44/images/edits")]
    public async Task GatewayProxy_ContentTypeThatDoesNotParse_Answers400BeforeTheKeyIsAskedFor(string path)
    {
        await _aiClient.Authenticate(Owner);
        using var content = new ByteArrayContent(_form);
        content.Headers.TryAddWithoutValidation("Content-Type", "not a type");

        using var response = await _aiClient.PostAsync(path, content, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        ((int)response.StatusCode).Should().Be(400, body);
    }
}
