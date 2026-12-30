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

namespace ASC.Web.Api.Tests.Tests._02_Settings.Notifications;

/// <summary>
/// POST /api/2.0/settings/notification — every authenticated role may enable/disable any
/// notification type for itself; the endpoint has no role restriction beyond being signed in.
/// </summary>
[Trait("Category", "Settings")]
public class NotificationSettingsSetTests(
    AspireAppFixture fixture)
    : NotificationsTestBase(fixture)
{
    [Theory]
    [MemberData(nameof(NotificationRoleData.AllRolesAndTypes), MemberType = typeof(NotificationRoleData))]
    public async Task SetNotificationSettings_AnyRole_EnablesTheType(NotificationActor actor, NotificationType type)
    {
        // Arrange
        await AuthenticateAsAsync(actor);

        // Act
        var settings = await _notificationsApi.SetNotificationSettingsWithHttpInfoAsync(
            new NotificationSettingsRequestDto(type, true), TestContext.Current.CancellationToken);

        // Assert
        settings.StatusCode.Should().Be(HttpStatusCode.OK);
        settings.Data.Response.Type.Should().Be(type);
        settings.Data.Response.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// Bug 86370: a <c>type</c> outside 0-3 answers 200 and stores nothing; the GET with it answers 400.
    /// </summary>
    [Trait("Category", "Bug")]
    [Trait("Bug", "86370")]
    [Fact]
    public async Task SetNotificationSettings_UndefinedType_ThrowsBadRequest()
    {
        // Arrange
        await AuthenticateAsAsync(NotificationActor.Owner);

        // Act
        var exception = await Assert.ThrowsAsync<ApiException>(
            async () => await _notificationsApi.SetNotificationSettingsAsync(
                new NotificationSettingsRequestDto((NotificationType)7, true), TestContext.Current.CancellationToken));

        // Assert
        exception.ErrorCode.Should().Be(400);
    }
}
