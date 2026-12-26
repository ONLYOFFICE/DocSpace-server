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

using ASC.Files.Core.ApiModels;
using ASC.Files.Core.ApiModels.RequestDto;

using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ASC.Core.Common.Tests;

/// <summary>
/// Covers where the content of an inserted file comes from. A body of any size must not be copied to memory: a form
/// file is read from the form, and a raw body from the request's buffer, which goes to a temporary file.
/// </summary>
[Trait("Category", "Files")]
[Trait("Feature", "Insert")]
public class InsertFileModelBinderTests
{
    private static async Task<InsertFileRequestDto> BindAsync(HttpContext context)
    {
        var bindingContext = new DefaultModelBindingContext
        {
            ActionContext = new Microsoft.AspNetCore.Mvc.ActionContext { HttpContext = context },
            ModelState = new ModelStateDictionary(),
            ValueProvider = new CompositeValueProvider(),
            OriginalValueProvider = new CompositeValueProvider()
        };

        await new InsertFileModelBinder().BindModelAsync(bindingContext);

        return bindingContext.Result.Model.Should().BeOfType<InsertFileRequestDto>().Subject;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(300_000)]
    public async Task Bind_RawBody_IsReadFromItsStartWithoutAMemoryCopy(int size)
    {
        // Arrange: a body that cannot seek, as a request's is
        var content = new byte[size];
        new Random(1).NextBytes(content);
        var context = new DefaultHttpContext();
        context.Request.ContentType = "application/octet-stream";
        context.Request.Body = System.IO.Pipelines.PipeReader.Create(new MemoryStream(content)).AsStream();

        // Act
        var dto = await BindAsync(context);

        // Assert
        dto.Stream.Should().NotBeOfType<MemoryStream>();
        dto.Stream.Length.Should().Be(size);
        using var read = new MemoryStream();
        await dto.Stream.CopyToAsync(read, TestContext.Current.CancellationToken);
        read.ToArray().Should().Equal(content);
    }

    [Fact]
    public async Task Bind_FormFile_IsTheContent()
    {
        // Arrange
        var content = "hello"u8.ToArray();
        var context = new DefaultHttpContext();
        context.Request.ContentType = "multipart/form-data; boundary=x";
        context.Request.Form = new FormCollection([], new FormFileCollection { new FormFile(new MemoryStream(content), 0, content.Length, "file", "a.txt") });

        // Act
        var dto = await BindAsync(context);

        // Assert
        dto.File.Should().NotBeNull();
        using var read = new MemoryStream();
        await dto.Stream.CopyToAsync(read, TestContext.Current.CancellationToken);
        read.ToArray().Should().Equal(content);
    }
}
