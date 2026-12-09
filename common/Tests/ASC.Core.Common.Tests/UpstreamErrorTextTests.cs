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
/// The texts of the 502 answers for a failing service behind the portal or an address a user chose: a fixed text,
/// with the error code of the document service at most. The message of the cause, which can name an internal
/// address, stays out. Under a third-party folder, a failure of the portal itself keeps its own status instead of
/// becoming "the storage is unavailable".
/// </summary>
public class UpstreamErrorTextTests
{
    private const string InternalHost = "10.0.0.5:8080";

    private static readonly JsonSerializerOptions _responseOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void DocumentServiceUnreachable_IsFixedText()
    {
        var error = ASC.Web.Files.Services.DocumentService.DocumentServiceConnector.GetUpstreamError(
            new HttpRequestException($"Connection refused ({InternalHost})"));

        error.Should().Be(ASC.Files.Core.Resources.FilesCommonResource.ErrorMessage_DocServiceException);
    }

    [Fact]
    public void DocumentServiceError_CarriesItsCodeOnly()
    {
        var error = ASC.Web.Files.Services.DocumentService.DocumentServiceConnector.GetUpstreamError(
            new DocumentService.DocumentServiceException(DocumentService.DocumentServiceException.ErrorCode.Convert, $"Error convertation: http://{InternalHost}/file"));

        error.Should().Be($"{ASC.Files.Core.Resources.FilesCommonResource.ErrorMessage_DocServiceException} (error -3)");
    }

    [Fact]
    public async Task UserAddressFailed_IsBadGatewayLoggedAsInformationWithFixedText()
    {
        var logger = new RecordingLogger();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var exception = new UserAddressFailedException("Failed to download photo: the address did not answer",
            new HttpRequestException($"Connection refused ({InternalHost})"));

        var handled = await new CustomExceptionHandler(logger).TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be((int)HttpStatusCode.BadGateway);
        logger.Levels.Should().Equal(LogLevel.Information);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync(TestContext.Current.CancellationToken);
        body.Should().NotContain(InternalHost);
        var response = JsonSerializer.Deserialize<ErrorApiResponse>(body, _responseOptions);
        response!.Error.Message.Should().Be("Failed to download photo: the address did not answer");
    }

    [Theory]
    [MemberData(nameof(OwnFailures))]
    public void OwnFailure_UnderThirdPartyFolder_KeepsItsStatus(Exception failure)
    {
        ASC.Web.Files.Services.WCFService.FileStorageService.IsOwnRefusal(failure).Should().BeTrue();
    }

    [Fact]
    public void StorageFailure_UnderThirdPartyFolder_IsUnavailableStorage()
    {
        ASC.Web.Files.Services.WCFService.FileStorageService.IsOwnRefusal(new HttpRequestException($"Connection refused ({InternalHost})")).Should().BeFalse();
    }

    public static TheoryData<Exception> OwnFailures => new()
    {
        new DistributedLockException(LockStatus.NotAcquired, "lock_files", 30000),
        new FileNotFoundException("The file is not found"),
        new DirectoryNotFoundException("The folder is not found"),
        new NullReferenceException(),
        new CustomHttpException(HttpStatusCode.BadGateway, "The document service failed")
    };

    private sealed class RecordingLogger : ILogger<CustomExceptionHandler>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Levels.Add(logLevel);
        }
    }
}
