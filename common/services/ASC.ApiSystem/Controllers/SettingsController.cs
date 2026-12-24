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

namespace ASC.ApiSystem.Controllers;

[Scope]
[ApiController]
[Route("[controller]")]
[DisableResponseWrapper]
public class SettingsController(
        ILogger<SettingsController> logger,
        CommonMethods commonMethods,
        CoreSettings coreSettings,
        CoreBaseSettings coreBaseSettings)
    : ControllerBase
{

    #region For TEST api

    /// <remarks>
    /// Test API.
    /// </remarks>
    /// <summary>Test API.</summary>
    /// <path>apisystem/settings/test</path>
    [ApiExplorerSettings(IgnoreApi = true)]
    [SwaggerResponse(200, "Settings api works")]
    [HttpGet("test")]
    [AllowAnonymous]
    public IActionResult Check()
    {
        return Ok(new
        {
            value = "Settings api works"
        });
    }

    #endregion

    #region API methods

    /// <remarks>
    /// Returns the stored value of one portal setting by its `key`. Name the portal by `portalName` or `tenantId`.
    /// A `tenantId` of -1 means the whole installation. Otherwise, `portalName` wins over `tenantId`.
    /// The call works on a server installation only. On other installations it returns 403.
    /// Requires a DocSpace admin of the portal at the request address, or a request signed with the machine key.
    /// Other callers get 401. The portal you name can be a different one.
    /// The call is read-only. If the setting is not stored, the answer has no `settings` field.
    /// The call returns 400 if `portalName` or `key` is too long, or no portal is named or found.
    /// It also returns 400 if `key` is empty.
    /// </remarks>
    /// <summary>
    /// Get settings
    /// </summary>
    /// <path>apisystem/settings/get</path>
    [Tags("API System / Settings")]
    [SwaggerResponse(200, "Settings", typeof(PortalSettingResponseDto))]
    [SwaggerResponse(400, "A query value is longer than 255 characters, neither `portalName` nor `tenantId` is given, no portal matches them, or `key` is empty")]
    [SwaggerResponse(401, "The caller is not a DocSpace admin of the portal at the request address, and the request is not signed with the machine key")]
    [SwaggerResponse(403, "The method is available on a server installation only")]
    [HttpGet("get")]
    [Authorize(AuthenticationSchemes = "auth:allowskip:default,auth:portal,auth:portalbasic")]
    public async Task<IActionResult> GetApiSystemSettingsAsync([FromQuery] SettingsModel model)
    {
        if (!coreBaseSettings.Standalone)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ErrorDto
            {
                Error = "error",
                Message = "Method for server edition only."
            });
        }

        var (succ, tenantId, error) = await GetTenantAsync(model);
        if (!succ)
        {
            return BadRequest(error);
        }

        if (string.IsNullOrEmpty(model.Key))
        {
            return BadRequest(new ErrorDto
            {
                Error = "params",
                Message = "Key is required"
            });
        }

        var settings = await coreSettings.GetSettingAsync(model.Key, tenantId);

        return Ok(new PortalSettingResponseDto(settings));
    }

    /// <remarks>
    /// Saves the value of one portal setting by its `key` and returns the saved value.
    /// Name the portal by `portalName` or `tenantId`. A `tenantId` of -1 means the whole installation.
    /// Otherwise, `portalName` wins over `tenantId`.
    /// The call works on a server installation only. On other installations it returns 403.
    /// Requires a DocSpace admin of the portal at the request address, or a request signed with the machine key.
    /// Other callers get 401. The portal you name can be a different one.
    /// The call replaces the stored value, and you can repeat it with the same body.
    /// The call returns 400 if the body cannot be read, or `portalName` or `key` is too long.
    /// It also returns 400 if no portal is named or found, or `key` or `value` is empty.
    /// It also returns 400 if `key` is `BaseDomain` and `value` is not a DNS host name.
    /// </remarks>
    /// <summary>
    /// Save settings
    /// </summary>
    /// <path>apisystem/settings/save</path>
    [Tags("API System / Settings")]
    [SwaggerResponse(200, "Settings", typeof(PortalSettingResponseDto))]
    [SwaggerResponse(400, "The request body cannot be read or a field is longer than 255 characters, neither `portalName` nor `tenantId` is given, no portal matches them, `key` or `value` is empty, or the `value` of `BaseDomain` is not a DNS host name")]
    [SwaggerResponse(401, "The caller is not a DocSpace admin of the portal at the request address, and the request is not signed with the machine key")]
    [SwaggerResponse(403, "The method is available on a server installation only")]
    [HttpPost("save")]
    [Authorize(AuthenticationSchemes = "auth:allowskip:default,auth:portal,auth:portalbasic")]
    public async Task<IActionResult> SaveApiSystemSettingsAsync([FromBody] SettingsModel model)
    {
        if (!coreBaseSettings.Standalone)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ErrorDto
            {
                Error = "error",
                Message = "Method for server edition only."
            });
        }

        var (succ, tenantId, error) = await GetTenantAsync(model);
        if (!succ)
        {
            return BadRequest(error);
        }

        if (string.IsNullOrEmpty(model.Key))
        {
            return BadRequest(new ErrorDto
            {
                Error = "params",
                Message = "Key is required"
            });
        }

        if (string.IsNullOrEmpty(model.Value))
        {
            return BadRequest(new ErrorDto
            {
                Error = "params",
                Message = "Value is empty"
            });
        }

        if (model.Key.Equals("BaseDomain", StringComparison.InvariantCultureIgnoreCase))
        {
            if (Uri.CheckHostName(model.Value) != UriHostNameType.Dns)
            {
                return BadRequest(new ErrorDto
                {
                    Error = "params",
                    Message = "BaseDomain is not valid"
                });
            }
        }

        logger.DebugSaveSetting(model.Key, model.Value, tenantId);

        await coreSettings.SaveSettingAsync(model.Key, model.Value, tenantId);

        var settings = await coreSettings.GetSettingAsync(model.Key, tenantId);

        return Ok(new PortalSettingResponseDto(settings));
    }

    /// <remarks>
    /// Checks whether a host name points to this server.
    /// The call resolves `hostName` through DNS and compares the addresses with the addresses of the server.
    /// It returns `value` as true if any address matches. If a lookup fails, `value` is false.
    /// The call works on a server installation only. On other installations it returns 403.
    /// Requires a DocSpace admin of the portal at the request address, or a request signed with the machine key.
    /// Other callers get 401. The call is read-only. The call returns 400 if the body cannot be read.
    /// It also returns 400 if `hostName` is empty, too long, or not a DNS host name.
    /// </remarks>
    /// <summary>
    /// Check the domain name
    /// </summary>
    /// <path>apisystem/settings/checkdomain</path>
    [Tags("API System / Settings")]
    [SwaggerResponse(200, "True if success", typeof(DomainCheckResponseDto))]
    [SwaggerResponse(400, "The request body cannot be read, or `hostName` is empty, longer than 255 characters or not a DNS host name")]
    [SwaggerResponse(401, "The caller is not a DocSpace admin of the portal at the request address, and the request is not signed with the machine key")]
    [SwaggerResponse(403, "The method is available on a server installation only")]
    [HttpPost("checkdomain")]
    [Authorize(AuthenticationSchemes = "auth:allowskip:default,auth:portal,auth:portalbasic")]
    public async Task<IActionResult> CheckApiSystemDomain([FromBody] DomainModel model)
    {
        if (!coreBaseSettings.Standalone)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ErrorDto
            {
                Error = "error",
                Message = "Method for server edition only."
            });
        }

        if (model == null || string.IsNullOrEmpty(model.HostName))
        {
            return BadRequest(new ErrorDto
            {
                Error = "hostNameEmpty",
                Message = "HostName is required"
            });
        }

        if (Uri.CheckHostName(model.HostName) != UriHostNameType.Dns)
        {
            return BadRequest(new ErrorDto
            {
                Error = "hostNameInvalid",
                Message = "HostName is not valid"
            });
        }

        try
        {
            var currentHostIps = await commonMethods.GetHostIpsAsync();

            var hostIps = (await Dns.GetHostAddressesAsync(model.HostName)).Select(ip => ip.ToString());

            return Ok(new DomainCheckResponseDto(currentHostIps.Any(ip => hostIps.Contains(ip))));
        }
        catch (Exception ex)
        {
            logger.ErrorCheckDomain(model.HostName, ex);

            return Ok(new DomainCheckResponseDto(false));
        }
    }

    #endregion

    #region private methods

    private async Task<(bool, int, ErrorDto)> GetTenantAsync(SettingsModel model)
    {
        ErrorDto error;
        var tenantId = -1;

        if (model == null)
        {
            error = new ErrorDto
            {
                Error = "portalNameEmpty",
                Message = "PortalName is required"
            };

            logger.ErrorModelIsNull();

            return (false, tenantId, error);
        }

        if (model.TenantId is -1)
        {
            tenantId = model.TenantId.Value;
            return (true, tenantId, null);
        }

        var (success, tenant) = await commonMethods.TryGetTenantAsync(model);
        if (!success)
        {
            error = new ErrorDto
            {
                Error = "portalNameEmpty",
                Message = "PortalName is required"
            };

            logger.ErrorModelWithoutTenant();

            return (false, tenantId, error);
        }

        if (tenant == null)
        {
            error = new ErrorDto
            {
                Error = "portalNameNotFound",
                Message = "Portal not found"
            };

            logger.ErrorTenantNotFound();

            return (false, tenantId, error);
        }

        tenantId = tenant.Id;
        return (true, tenantId, null);
    }

    #endregion
}
