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
/// The body the AI gateway gets from <c>AiGatewayProxyController</c>, whose <c>images/edits</c> path carries a multipart
/// form: MVC reads a form itself, before the action runs, unless the action keeps it from doing so.
/// </summary>
/// <remarks>
/// The controller runs in a real MVC host on Kestrel, with its own routes and filters. The stand of the AI suite has no
/// gateway to receive the call, so an action filter takes the place of the action: it runs after model binding and
/// answers with what the controller would send. The key and the call to the gateway are not covered here.
/// </remarks>
[Trait("Category", "AI")]
public class AiGatewayProxyBodyTests
{
    private const string Form = "--b\r\nContent-Disposition: form-data; name=\"model\"\r\n\r\ngpt-image-1\r\n--b--\r\n";
    private const string FormType = "multipart/form-data; boundary=b";
    private const string Gateway = "/api/2.0/ai/gateway/images/edits";
    private const string ByokGateway = "/api/2.0/ai/gateway/byok/8d6a4c1e-2f0b-4d8e-9c37-5a1f0e2b7c44/images/edits";

    [Theory]
    [InlineData(Gateway, FormType, Form)]
    [InlineData(ByokGateway, FormType, Form)]
    [InlineData(Gateway, "application/x-www-form-urlencoded", "a=1&b=2")]
    [InlineData(Gateway, "application/json; charset=utf-8", "{}")]
    public async Task Proxy_SendsTheBodyAsItCame(string path, string contentType, string body)
    {
        (await PostAsync(path, contentType, body)).Should().Be((200, contentType, body));
    }

    [Theory]
    [InlineData("models", true)]
    [InlineData("chat/completions", true)]
    [InlineData("images/generations", true)]
    [InlineData("images/edits", true)]
    [InlineData("search", true)]
    [InlineData("contents", true)]
    [InlineData("images/variations", false)]
    [InlineData("images/edits/x", false)]
    [InlineData("images%2Fedits", false)]
    [InlineData("../images/edits", false)]
    [InlineData("", false)]
    public void Proxy_RelaysOnlyThePathsOfTheList(string path, bool relayed)
    {
        AiGatewayProxyController.IsPathAllowed(path).Should().Be(relayed);
    }

    [Fact]
    public async Task Proxy_NoContentType_SendsJson()
    {
        (await PostAsync(Gateway, null, "{}")).Should().Be((200, "application/json", "{}"));
    }

    [Fact]
    public async Task Proxy_NoBody_SendsNone()
    {
        (await PostAsync(Gateway, null, "")).Should().Be((200, null, ""));
    }

    [Fact]
    public async Task Proxy_ContentTypeThatDoesNotParse_IsRefused()
    {
        (await PostAsync(Gateway, "not a type", "{}")).Status.Should().Be(400);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("text/event-stream; charset=utf-8")]
    public void Proxy_RelaysTheContentTypeOfTheAnswer_OrNone(string? contentType)
    {
        using var answer = new HttpResponseMessage(HttpStatusCode.Accepted) { Content = new ByteArrayContent([1, 2, 3]) };
        if (contentType != null)
        {
            answer.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }

        var response = new DefaultHttpContext().Response;

        AiGatewayProxyController.CopyStatusAndHeaders(answer, response);

        (response.StatusCode, response.ContentType, response.ContentLength).Should().Be((202, contentType, 3L));
    }

    /// <summary>The behaviour of MVC the attribute exists for: without it, the action finds the form already read.</summary>
    [Fact]
    public async Task Mvc_ActionWithARouteParameter_ReadsTheFormBeforeTheAction()
    {
        (await PostAsync("/unprotected/images/edits", FormType, Form)).Should().Be((200, FormType, ""));
        (await PostAsync("/unprotected/images/edits", "application/json", "{}")).Should().Be((200, "application/json", "{}"));
    }

    private static async Task<(int Status, string? ContentType, string Body)> PostAsync(string path, string? contentType, string body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions());
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        // As BaseStartup has it.
        builder.Services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(2, 0);
            options.ApiVersionReader = new UrlSegmentApiVersionReader();
            options.AssumeDefaultVersionWhenUnspecified = true;
        }).AddMvc();
        builder.Services
            .AddControllers(options => options.Filters.Add(new SentContentFilter()))
            .ConfigureApplicationPartManager(manager =>
            {
                manager.ApplicationParts.Clear();
                manager.FeatureProviders.Clear();
                manager.FeatureProviders.Add(new TestedControllers());
            });
        builder.Services.AddSingleton<IControllerActivator, BareControllerActivator>();

        await using var app = builder.Build();
        app.MapControllers();
        await app.StartAsync(cancellationToken);

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(body));
        if (contentType != null)
        {
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }

        using var response = await client.PostAsync(path, content, cancellationToken);
        var sentType = response.Headers.TryGetValues(SentContentFilter.TypeHeader, out var values) ? values.Single() : null;

        return ((int)response.StatusCode, sentType, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>Answers with the content the controller makes of the request, in place of the action.</summary>
    private sealed class SentContentFilter : IAsyncActionFilter
    {
        public const string TypeHeader = "X-Sent-Content-Type";

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (!AiGatewayProxyController.HasValidContentType(context.HttpContext.Request))
            {
                context.Result = new StatusCodeResult(StatusCodes.Status400BadRequest);

                return;
            }

            using (var content = AiGatewayProxyController.CreateContent(context.HttpContext.Request))
            {
                if (content?.Headers.ContentType is { } type)
                {
                    context.HttpContext.Response.Headers[TypeHeader] = type.ToString();
                }

                context.Result = new ContentResult { Content = content == null ? "" : await content.ReadAsStringAsync() };
            }
        }
    }

    /// <summary>The controllers without their services: no action of theirs runs.</summary>
    private sealed class BareControllerActivator : IControllerActivator
    {
        public object Create(ControllerContext context) =>
            RuntimeHelpers.GetUninitializedObject(context.ActionDescriptor.ControllerTypeInfo.AsType());

        public void Release(ControllerContext context, object controller)
        {
        }
    }

    private sealed class TestedControllers : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            feature.Controllers.Add(typeof(AiGatewayProxyController).GetTypeInfo());
            feature.Controllers.Add(typeof(UnprotectedRelayController).GetTypeInfo());
        }
    }
}

[ApiController]
[Route("unprotected")]
internal sealed class UnprotectedRelayController : ControllerBase
{
    [HttpPost("{*path}")]
    public IActionResult Relay([FromRoute] string path) => Ok(path);
}
