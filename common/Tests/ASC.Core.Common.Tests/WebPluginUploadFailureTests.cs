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
/// What a failed upload of a web plugin answers (<c>WebPluginManager.UploadFailure</c>), run through the real
/// <see cref="CustomExceptionHandler"/>: a failure in the archive steps, before the upload starts to store the package,
/// answers 400 "Wrong plugin archive" and leaves the stored plugins as they were; a failure once it started to store the
/// package answers 500, since the storage may then hold the old, the new, a partial or no plugin, and a 400 would tell
/// the caller that nothing was installed.
/// </summary>
public class WebPluginUploadFailureTests
{
    public static TheoryData<Exception> Failures =>
    [
        new IOException("The disk is full"),
        new InvalidOperationException("The state of the web plugin was not saved"),
        new FileNotFoundException("plugin.js"),
        new ArgumentException("The path is not valid"),
        new UnauthorizedAccessException("The storage refused the write")
    ];

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task UploadFailure_BeforeTheStorageChanged_IsAWrongArchive(Exception failure)
    {
        // Act
        var result = WebPluginManager.UploadFailure(failure, false);

        // Assert
        (await StatusTheApiAnswersAsync(result)).Should().Be(StatusCodes.Status400BadRequest);
        result.Message.Should().Be($"{ASC.Web.Core.PublicResources.Resource.ErrorWebPluginArchive}. {failure.Message}");
        result.InnerException.Should().BeSameAs(failure);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task UploadFailure_AfterTheStorageChanged_IsAServerErrorThatMayHaveInstalled(Exception failure)
    {
        // Act
        var result = WebPluginManager.UploadFailure(failure, true);

        // Assert
        (await StatusTheApiAnswersAsync(result)).Should().Be(StatusCodes.Status500InternalServerError);
        result.Message.Should().Be(
            "The upload of the web plugin failed after it started to store the package, so the plugin may or may not be installed");
        result.InnerException.Should().BeSameAs(failure);
    }

    private static async Task<int> StatusTheApiAnswersAsync(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var handled = await new CustomExceptionHandler(NullLogger<CustomExceptionHandler>.Instance)
            .TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        handled.Should().BeTrue();

        return context.Response.StatusCode;
    }
}
