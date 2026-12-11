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

using System.Data.Common;
using System.Text.Json;

using ASC.Identity.ApiModels.ResponseDto;
using ASC.Identity.Clients;

using FluentAssertions;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ASC.Identity.Tests.Clients;

/// <summary>What the application API answers when an action throws. No host, no database.</summary>
public class ProblemFilterTests
{
    [Fact]
    public void Refusal_IsAProblemWithItsStatusDetailAndFieldErrors()
    {
        var errors = new List<FieldErrorDto> { new() { Field = "name", Code = "ErrorName", Message = "too short" } };

        var (result, problem) = Handle(IdentityProblemException.Invalid(errors));

        result.StatusCode.Should().Be(400);
        result.ContentType.Should().Be("application/problem+json");
        problem.Type.Should().Be("https://api.onlyoffice.com/docspace/api-backend/get-started/basic-concepts");
        problem.Title.Should().Be("Bad Request");
        problem.Status.Should().Be(400);
        problem.Detail.Should().Be("Validation failed");
        problem.Instance.Should().Be("/api/2.0/oauth2/clients");
        problem.Errors.Should().BeSameAs(errors);
    }

    [Fact]
    public void ProblemWithoutFieldErrors_HasNoErrorsProperty()
    {
        var (_, problem) = Handle(IdentityProblemException.NotFound("no such client"));

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(problem, IdentityJson.Options));

        json.RootElement.GetProperty("detail").GetString().Should().Be("no such client");
        json.RootElement.GetProperty("status").GetInt32().Should().Be(404);
        json.RootElement.TryGetProperty("errors", out _).Should().BeFalse();
    }

    [Fact]
    public void UnexpectedException_Is500_AndNamesNoCause()
    {
        var (result, problem) = Handle(new InvalidOperationException("the secret reason"));

        result.StatusCode.Should().Be(500);
        problem.Title.Should().Be("Internal Server Error");
        problem.Detail.Should().Be("Something went wrong");
    }

    [Fact]
    public void DatabaseException_Is500_WithTheDatabaseText()
    {
        Handle(new TestDbException()).Problem.Detail.Should().Be("A database error occurred");
        Handle(new DbUpdateException("update failed")).Problem.Detail.Should().Be("A database error occurred");
        Handle(new DbUpdateException("update failed")).Result.StatusCode.Should().Be(500);
    }

    [Fact]
    public void CancellationByTheCaller_IsLeftAlone()
    {
        var context = Context(new OperationCanceledException());
        using var aborted = new CancellationTokenSource();
        aborted.Cancel();
        context.HttpContext.RequestAborted = aborted.Token;

        new IdentityProblemFilterAttribute().OnException(context);

        context.ExceptionHandled.Should().BeFalse();
        context.Result.Should().BeNull();
    }

    private static (JsonResult Result, ProblemDto Problem) Handle(Exception exception)
    {
        var context = Context(exception);

        new IdentityProblemFilterAttribute().OnException(context);

        context.ExceptionHandled.Should().BeTrue();
        var result = context.Result.Should().BeOfType<JsonResult>().Subject;

        return (result, result.Value.Should().BeOfType<ProblemDto>().Subject);
    }

    private static ExceptionContext Context(Exception exception)
    {
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        http.Request.Method = "POST";
        http.Request.Path = "/api/2.0/oauth2/clients";

        return new ExceptionContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []) { Exception = exception };
    }

    private sealed class TestDbException : DbException;
}
