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

using ASC.Web.Api.Controllers.Settings;

namespace ASC.Web.Api.Api.Settings;

[ApiEndpoint(Template = "push")]
public class PushController(
    WebItemManager webItemManager,
    IFusionCache fusionCache,
    FirebaseHelper firebaseHelper)
    : BaseSettingsController(fusionCache, webItemManager)
{
    /// <summary>The length of the column that stores a Firebase device token.</summary>
    internal const int MaxDeviceTokenLength = 255;

    /// <remarks>
    /// Registers a mobile device of the calling user for push notifications of the Documents app. First get the
    /// device's Firebase token on the device. The call stores the token with the initial `isSubscribed` state. Any
    /// signed-in user can call it, including a guest. Each registration belongs to the caller and the current portal.
    /// The call changes data, and you can repeat it with the same body. If the token is already registered, the call
    /// returns the stored registration unchanged. It then ignores `isSubscribed`. To turn an existing registration on
    /// or off, use `PUT api/2.0/settings/push/docsubscribe`. In the response, `application` is always `doc`. Only a
    /// subscribed device gets room activity messages, such as an invitation to a room or a new document. The
    /// installation also needs Firebase credentials to send them. If `firebaseDeviceToken` is longer than 255
    /// characters, the call returns 400.
    /// </remarks>
    /// <summary>Register a push device</summary>
    /// <path>api/2.0/settings/push/docregisterdevice</path>
    [Tags("Security / Firebase")]
    [SwaggerResponse(200, "The stored device registration of the calling user, with the Firebase token, the `doc` application and the subscription state as they are kept", typeof(FirebaseDeviceDto))]
    [SwaggerResponse(400, "The request body cannot be read, or `firebaseDeviceToken` is longer than 255 characters")]
    [HttpPost("docregisterdevice")]
    public async Task<FirebaseDeviceDto> DocRegisterPusnNotificationDevice(FirebaseRequestsDto inDto)
    {
        // The column holds 255 characters: a longer token reached the INSERT and the database refused it with a 500
        // (PostgreSQL, MySQL in strict mode). It is the caller's input, so it is refused with 400 first. Only here: the
        // subscription change matches the token and answers empty for one that was never registered, a long one too.
        if (inDto.FirebaseDeviceToken is { Length: > MaxDeviceTokenLength })
        {
            throw new ArgumentException($"The Firebase device token is longer than {MaxDeviceTokenLength} characters", nameof(inDto.FirebaseDeviceToken));
        }

        var device = await firebaseHelper.RegisterUserDeviceAsync(inDto.FirebaseDeviceToken, inDto.IsSubscribed, PushConstants.PushDocAppName);

        return device?.Map();
    }

    /// <remarks>
    /// Changes the push subscription of one registered device of the calling user in the Documents app. Send the
    /// device's Firebase token with `isSubscribed` true to turn notifications on, or false to turn them off. First
    /// register the device with `POST api/2.0/settings/push/docregisterdevice`. Any signed-in user can call it,
    /// including a guest. The call matches only registrations of the caller on the current portal. It changes only
    /// the subscription state, never the token. The call changes data, and you can repeat it with the same body. It
    /// returns the updated registration. An empty response means that no registration of the caller has this token.
    /// Then nothing changes, so register the device and call again. A device that is turned off keeps its token but
    /// gets no messages. Other devices of the same account do not change. The kinds of notification an account gets
    /// are a separate setting, returned by `GET api/2.0/settings/notification/{type}`. If the request body cannot be
    /// read, the call returns 400.
    /// </remarks>
    /// <summary>Set push subscription</summary>
    /// <path>api/2.0/settings/push/docsubscribe</path>
    [Tags("Security / Firebase")]
    [SwaggerResponse(200, "The device registration as it stands after the change, or an empty response when no registration of the calling user carries the token that was sent", typeof(FirebaseDeviceDto))]
    [SwaggerResponse(400, "The request body cannot be read")]
    [HttpPut("docsubscribe")]
    public async Task<FirebaseDeviceDto> SubscribeDocumentsPushNotification(FirebaseRequestsDto inDto)
    {
        var device = await firebaseHelper.UpdateUserAsync(inDto.FirebaseDeviceToken, inDto.IsSubscribed, PushConstants.PushDocAppName);

        return device?.Map();
    }
}