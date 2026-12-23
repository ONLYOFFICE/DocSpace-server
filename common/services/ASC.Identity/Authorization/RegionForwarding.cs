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

namespace ASC.Identity.Authorization;

/// <summary>
/// Sends a token, introspection or revocation request whose code or token another region issued to that region,
/// unchanged, and returns its answer: only the issuing region holds the keys and the rows that answer it. A request
/// the home region does not answer, or answers with a 5xx, gets 502, so a code that never arrived is not spent.
/// </summary>
public sealed class RegionForwardingMiddleware(
    RequestDelegate next,
    IdentitySettings settings,
    IHttpForwarder forwarder,
    IHttpMessageHandlerFactory handlerFactory,
    ILogger<RegionForwardingMiddleware> logger)
{
    /// <summary>Marks a forwarded request, which is never forwarded again.</summary>
    public const string ForwardedHeader = "X-Identity-Forwarded-From";

    private const string HttpClientName = "customHttpClientNoCookie";
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);
    private static readonly HttpTransformer _transformer = new MarkingTransformer();

    public async Task InvokeAsync(HttpContext context)
    {
        var field = Field(context.Request);
        if (settings.Peers.Count == 0 || field == null || context.Request.Headers.ContainsKey(ForwardedHeader) || !context.Request.HasFormContentType)
        {
            await next(context);

            return;
        }

        context.Request.EnableBuffering();
        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        context.Request.Body.Position = 0;

        var region = Region(form, field);
        if (region == null || region == settings.Region || !settings.Peers.TryGetValue(region, out var peer))
        {
            await next(context);

            return;
        }

        context.Items[ForwardedHeader] = settings.Region;
        // YARP takes an invoker, not an HttpClient; the factory keeps owning the handler.
        using var client = new HttpMessageInvoker(handlerFactory.CreateHandler(HttpClientName), disposeHandler: false);
        var error = await forwarder.SendAsync(context, peer.ToString(), client, new ForwarderRequestConfig { ActivityTimeout = _timeout }, _transformer);

        if (error != ForwarderError.None)
        {
            logger.WarningForwardFailed(context.Request.Path, region, error.ToString(), context.GetForwarderErrorFeature()?.Exception);

            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status502BadGateway;
            }
        }
    }

    /// <summary>The form field that names the region, or null for a request that is not forwarded.</summary>
    private static string Field(HttpRequest request)
    {
        if (!HttpMethods.IsPost(request.Method))
        {
            return null;
        }

        var path = request.Path.Value?.TrimEnd('/');

        return path switch
        {
            "/oauth2/token" => Parameters.Code,
            "/oauth2/introspect" or "/oauth2/revoke" => Parameters.Token,
            _ => null
        };
    }

    /// <summary>The region the value of the field names, or null: the request is answered here.</summary>
    internal static string Region(IFormCollection form, string field)
    {
        var value = form[field].FirstOrDefault();
        if (field == Parameters.Code && string.IsNullOrEmpty(value))
        {
            value = form[Parameters.RefreshToken].FirstOrDefault();
        }

        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (TokenRegion.TrySplit(value, out var region, out _))
        {
            return region;
        }

        return field == Parameters.Token ? ClaimedRegion(value) : null;
    }

    // An access token names its region in a claim; its signature is checked where it is sent.
    private static string ClaimedRegion(string token)
    {
        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(token))
        {
            return null;
        }

        try
        {
            return handler.ReadJsonWebToken(token).TryGetPayloadValue<string>(AuthorizeFlow.RegionClaim, out var claim) && IdentitySettings.IsRegionName(claim)
                ? claim.ToLowerInvariant()
                : null;
        }
        catch (Exception e) when (e is ArgumentException or SecurityTokenException or FormatException or JsonException)
        {
            // The shape of a token and not one: it names no region, and this node answers that it is not valid.
            return null;
        }
    }

    private sealed class MarkingTransformer : HttpTransformer
    {
        public override async ValueTask TransformRequestAsync(HttpContext httpContext, HttpRequestMessage proxyRequest, string destinationPrefix, CancellationToken cancellationToken)
        {
            await base.TransformRequestAsync(httpContext, proxyRequest, destinationPrefix, cancellationToken);

            proxyRequest.Headers.TryAddWithoutValidation(ForwardedHeader, (string)httpContext.Items[ForwardedHeader]);
        }

        public override async ValueTask<bool> TransformResponseAsync(HttpContext httpContext, HttpResponseMessage proxyResponse, CancellationToken cancellationToken)
        {
            if (proxyResponse != null && (int)proxyResponse.StatusCode >= StatusCodes.Status500InternalServerError)
            {
                httpContext.Response.StatusCode = StatusCodes.Status502BadGateway;

                return false;
            }

            return await base.TransformResponseAsync(httpContext, proxyResponse, cancellationToken);
        }
    }
}

/// <summary>Puts <see cref="RegionForwardingMiddleware"/> in front of the host's own pipeline.</summary>
public sealed class RegionForwardingStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.UseMiddleware<RegionForwardingMiddleware>();
            next(app);
        };
    }
}
