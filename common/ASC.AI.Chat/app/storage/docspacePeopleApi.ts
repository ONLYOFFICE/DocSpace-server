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

// The calling user, from the portal's People API under the caller's own
// session: who they are, whom they may install a plugin for and whether
// they may create rooms.

import { getForwardedHeaders } from "../requestContext.js";
import { refusedAnswer } from "./docspaceFilesApi.js";
import { proxyBaseUrl, withTimeout } from "./httpClient.js";
import { getBoolean, getObject, getString, isObject } from "../narrow.js";
import type { JsonObject } from "../narrow.js";
import { errorBodyText } from "./errorBody.js";
import { jsonAnswer, mapped } from "./upstreamShape.js";
import { blobBytes } from "./blobBytes.js";

export interface DocspaceSelf {
  /** The caller's id (a GUID); undefined when the answer has none. */
  id: string | undefined;
  /** A DocSpace admin other than the owner. */
  isAdmin: boolean;
  isOwner: boolean;
  isRoomAdmin: boolean;
  /** A Guest; an answer that does not say `false` reads as one. */
  isVisitor: boolean;
}

/** `GET people/@self`: the DTO of the caller, out of its envelope. */
async function selfAnswer(callerSignal?: AbortSignal): Promise<JsonObject> {
  const url = `${proxyBaseUrl}/api/2.0/people/@self`;
  const { signal, cancel } = withTimeout(callerSignal);
  try {
    const res = await fetch(url, { headers: getForwardedHeaders(), signal });
    if (!res.ok) {
      throw await refusedAnswer(res, url);
    }
    const raw = await jsonAnswer(res, "GET people/@self");
    return mapped(isObject(raw) ? getObject(raw, "response") : undefined, "GET people/@self");
  } finally {
    cancel();
  }
}

/** `GET people/@self`, the role flags the service's checks need. */
export async function getSelf(): Promise<DocspaceSelf> {
  const self = await selfAnswer();
  return {
    id: getString(self, "id") || undefined,
    isAdmin: getBoolean(self, "isAdmin") === true,
    isOwner: getBoolean(self, "isOwner") === true,
    isRoomAdmin: getBoolean(self, "isRoomAdmin") === true,
    isVisitor: getBoolean(self, "isVisitor") !== false,
  };
}

/** `GET people/@self`, the caller's id (a GUID); `signal` ends the read with its caller. */
export async function getSelfId(signal?: AbortSignal): Promise<string> {
  const self = await selfAnswer(signal);
  return mapped(getString(self, "id") || undefined, "GET people/@self");
}

/** Whom the caller may install a plugin for: the portal, themselves alone, or nobody. */
export type PluginInstallScope = "portal" | "personal" | "none";

/** The caller's scope, with the caller's id for the personal one. */
export interface PluginInstaller {
  scope: PluginInstallScope;
  memberId?: string;
}

/** Whether `dto` sends `name` as anything but a boolean. */
function sentAsOther(dto: JsonObject, name: string): boolean {
  return dto[name] !== undefined && getBoolean(dto, name) === undefined;
}

/** Who may install a plugin by the switches of the installation and the portal. */
export interface PluginSwitches {
  /** The installation switches plugins and their upload on: the owner and the DocSpace admins. */
  portal: boolean;
  /**
   * Personal plugins are on too and the portal does not limit the developer tools to the admins:
   * any other member but a Guest, for themselves.
   */
  personal: boolean;
}

/**
 * `SettingsDto` of `GET settings`: the plugin switches. A switch the portal does not send allows
 * nothing; one sent as anything but a boolean leaves the answer unread.
 */
export function parsePluginSwitches(settings: JsonObject | undefined): PluginSwitches | undefined {
  const plugins = settings ? getObject(settings, "plugins") : undefined;
  if (
    !settings ||
    !plugins ||
    ["enabled", "upload", "personal"].some((name) => sentAsOther(plugins, name)) ||
    sentAsOther(settings, "limitedAccessDevToolsForUsers")
  ) {
    return undefined;
  }
  const portal = getBoolean(plugins, "enabled") === true && getBoolean(plugins, "upload") === true;
  return {
    portal,
    personal:
      portal &&
      getBoolean(plugins, "personal") === true &&
      getBoolean(settings, "limitedAccessDevToolsForUsers") === false,
  };
}

/** `GET settings` (SettingsController.GetPortalSettings) under the caller's session. */
async function pluginSwitches(): Promise<PluginSwitches> {
  const url = `${proxyBaseUrl}/api/2.0/settings`;
  const { signal, cancel } = withTimeout(undefined);
  try {
    const res = await fetch(url, { headers: getForwardedHeaders(), signal });
    if (!res.ok) {
      throw await refusedAnswer(res, url);
    }
    const raw = await jsonAnswer(res, "GET settings");
    return mapped(
      parsePluginSwitches(isObject(raw) ? getObject(raw, "response") : undefined),
      "GET settings",
    );
  } finally {
    cancel();
  }
}

/**
 * Whom the caller may install a plugin for, by `parsePluginSwitches`: the owner and the DocSpace
 * admins for the portal, any other member but a Guest for themselves alone. A Guest's call reads
 * no settings.
 */
export async function pluginInstallScope(): Promise<PluginInstaller> {
  const self = await getSelf();
  const admin = self.isOwner || self.isAdmin;
  if (!admin && self.isVisitor) {
    return { scope: "none" };
  }
  const switches = await pluginSwitches();
  if (admin) {
    return { scope: switches.portal ? "portal" : "none" };
  }
  if (!switches.personal) {
    return { scope: "none" };
  }
  return { scope: "personal", memberId: mapped(self.id, "GET people/@self") };
}

/**
 * Whether the caller may create agents and the other AI rooms: the portal
 * owner, DocSpace admins and room admins may, Users and Guests may not.
 */
export async function mayCreateAiRooms(): Promise<boolean> {
  const self = await getSelf();
  return self.isOwner || self.isAdmin || self.isRoomAdmin;
}

/** What the portal answered an upload of a plugin package with. */
export type WebPluginInstall =
  | ({ installed: true } & InstalledWebPlugin)
  /** A refusal of the portal: its status and the reason it gave. */
  | { installed: false; status: number; message: string };

/** A plugin as its installation reports it. */
export interface InstalledWebPlugin {
  name: string;
  version: string;
  enabled: boolean;
  /** Installed for the caller alone rather than for the portal. */
  personal: boolean;
}

/** `WebPluginDto` as an installation reports it. */
export function parseWebPlugin(dto: JsonObject | undefined): InstalledWebPlugin | undefined {
  const name = dto ? getString(dto, "name") : undefined;
  const version = dto ? getString(dto, "version") : undefined;
  const enabled = dto ? getBoolean(dto, "enabled") : undefined;
  const personal = dto ? getBoolean(dto, "personal") : undefined;
  return name === undefined ||
    version === undefined ||
    enabled === undefined ||
    personal === undefined
    ? undefined
    : { name, version, enabled, personal };
}

/**
 * `POST settings/webplugins` (WebPluginsController.AddWebPluginFromFile): installs a plugin
 * package under the caller's own session - for the portal, which needs the right to change the
 * portal's settings, or with `personal` for the caller alone. A 4xx is the portal's judgement of
 * the caller or of the package and comes back as a value with the reason the portal gave; any
 * other failure throws, and after it the package may or may not be installed.
 */
export async function addWebPlugin(
  title: string,
  bytes: Uint8Array,
  personal = false,
): Promise<WebPluginInstall> {
  const url = `${proxyBaseUrl}/api/2.0/settings/webplugins${personal ? "?personal=true" : ""}`;
  const form = new FormData();
  form.append("file", new Blob([blobBytes(bytes)], { type: "application/zip" }), title);
  const { signal, cancel } = withTimeout(undefined);
  try {
    // No Content-Type here: `fetch` derives the multipart boundary from the body.
    const res = await fetch(url, {
      method: "POST",
      headers: getForwardedHeaders(),
      body: form,
      signal,
    });
    if (res.status >= 400 && res.status < 500) {
      return {
        installed: false,
        status: res.status,
        message: refusalMessage(await errorBodyText(res)),
      };
    }
    if (!res.ok) {
      throw await refusedAnswer(res, url);
    }
    const raw = await jsonAnswer(res, "POST settings/webplugins");
    const plugin = mapped(
      parseWebPlugin(isObject(raw) ? getObject(raw, "response") : undefined),
      "POST settings/webplugins",
    );
    return { installed: true, ...plugin };
  } finally {
    cancel();
  }
}

/** `error.message` of a refusal in the portal's envelope; empty when the body is something else. */
function refusalMessage(body: string): string {
  try {
    const parsed: unknown = JSON.parse(body);
    const error = isObject(parsed) ? getObject(parsed, "error") : undefined;
    return (error ? getString(error, "message") : undefined) ?? "";
  } catch {
    return "";
  }
}
