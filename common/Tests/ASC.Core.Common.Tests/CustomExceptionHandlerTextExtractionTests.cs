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
/// A server that cannot extract text from any file answers 503 with the fixed text of
/// <see cref="TextExtractionUnavailableException"/>, not 403 as for the <see cref="InvalidOperationException"/> of a
/// native library of another build, and not as a critical failure on every request: the extractor logs the cause,
/// throttled.
/// </summary>
public class CustomExceptionHandlerTextExtractionTests
{
    private const string Cause = "ASC.AnyDoc expects ABI version 1 of the native library anydoc_host, which implements version 2.";

    private static readonly JsonSerializerOptions _responseOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task TextExtractionUnavailable_Returns503WithoutTheCauseAndIsNotCritical()
    {
        var logger = new LevelLogger();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var handled = await new CustomExceptionHandler(logger)
            .TryHandleAsync(context, new TextExtractionUnavailableException(new InvalidOperationException(Cause)), TestContext.Current.CancellationToken);

        handled.Should().BeTrue();
        context.Response.StatusCode.Should().Be((int)HttpStatusCode.ServiceUnavailable);
        logger.Levels.Should().Equal(LogLevel.Information);

        context.Response.Body.Position = 0;
        var response = await JsonSerializer.DeserializeAsync<ErrorApiResponse>(context.Response.Body, _responseOptions, TestContext.Current.CancellationToken);

        response!.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Error.Message.Should().Be(new TextExtractionUnavailableException(new InvalidOperationException()).Message);
        response.Error.Stack.Should().BeNull();
    }

    private sealed class LevelLogger : ILogger<CustomExceptionHandler>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Levels.Add(logLevel);
        }
    }
}
