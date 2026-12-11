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

/**
 * `EmployeeFullDto` of a User as `GET api/2.0/people/@self` answers it
 * (common/ASC.Api.Core/Model/EmployeeFullDto.cs with its base EmployeeDto.cs,
 * UserController.GetSelfProfile), in the envelope: the properties the two classes declare.
 */
export function selfDto(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    response: {
      firstName: "Jane",
      lastName: "Doe",
      userName: "jane",
      email: "jane@portal.example",
      contacts: [],
      status: 1,
      activationStatus: 1,
      terminated: null,
      department: "",
      groups: [],
      location: null,
      notes: null,
      isAdmin: false,
      isRoomAdmin: false,
      isLDAP: false,
      listAdminModules: [],
      isOwner: false,
      isVisitor: false,
      isCollaborator: true,
      cultureName: "en-US",
      mobilePhone: null,
      mobilePhoneActivationStatus: 0,
      isSSO: false,
      theme: "Base",
      quotaLimit: -1,
      usedSpace: 0,
      shared: null,
      isCustomQuota: false,
      aiServicesLimit: null,
      loginEventId: 15,
      authCookieLifetime: null,
      createdBy: null,
      registrationDate: "2026-11-01T10:00:00.0000000+00:00",
      hasPersonalFolder: true,
      tfaAppEnabled: false,
      id: "a0d6bc40-2b3c-4c1a-9a7d-1f1b2c3d4e5f",
      displayName: "Jane Doe",
      avatar: "/static/images/default_user_photo_size_82-82.png",
      avatarOriginal: "/static/images/default_user_photo_size_200-200.png",
      avatarMax: "/static/images/default_user_photo_size_200-200.png",
      avatarMedium: "/static/images/default_user_photo_size_48-48.png",
      avatarSmall: "/static/images/default_user_photo_size_32-32.png",
      profileUrl: "http://portal.example/accounts/view/jane",
      hasAvatar: false,
      isAnonim: false,
      ...overrides,
    },
    count: 1,
    status: 0,
    statusCode: 200,
  };
}

/**
 * `SettingsDto` as `GET api/2.0/settings` answers a signed-in member who is no admin
 * (web/ASC.Web.Api/ApiModels/ResponseDto/SettingsDto.cs with PluginsDto.cs,
 * SettingsController.GetPortalSettings), in the envelope: the properties the class declares, what
 * only an anonymous caller or an admin is sent left null, the nested DTOs Node does not read left
 * empty, enums as numbers.
 */
export function portalSettingsDto(
  overrides: Record<string, unknown> = {},
): Record<string, unknown> {
  return {
    response: {
      timezone: "UTC",
      trustedDomains: [],
      trustedDomainsType: 0,
      culture: "en-US",
      utcOffset: "00:00:00",
      utcHoursOffset: 0,
      greetingSettings: "Web Office",
      ownerId: "b5f3a1c2-0d4e-4f6a-8b9c-1d2e3f4a5b6c",
      nameSchemaId: "Common",
      enabledJoin: null,
      enableAdmMess: false,
      thirdpartyEnable: null,
      docSpace: true,
      standalone: false,
      isAmi: false,
      baseDomain: "portal.example",
      wizardToken: null,
      passwordHash: null,
      firebase: {},
      version: "4.1.0",
      recaptchaType: 0,
      recaptchaPublicKey: null,
      debugInfo: false,
      socketUrl: "/socket.io",
      tenantStatus: 0,
      tenantAlias: "portal",
      displayAbout: true,
      domainValidator: {},
      zendeskKey: null,
      tagManagerId: null,
      cookieSettingsEnabled: false,
      limitedAccessSpace: false,
      limitedAccessDevToolsForUsers: false,
      displayBanners: true,
      aiEnabled: true,
      walletLowBalance: null,
      userNameRegex: "^[\\p{L}\\p{M}' \\-]+$",
      invitationLimit: 50,
      plugins: { enabled: true, upload: true, delete: true, personal: true },
      deepLink: {},
      formGallery: {},
      maxImageUploadSize: 1048576,
      logoText: "ONLYOFFICE",
      externalResources: {},
      defaultFolderType: 0,
      externalDbEnabled: false,
      ...overrides,
    },
    count: 1,
    status: 0,
    statusCode: 200,
  };
}
