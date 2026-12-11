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

import type { ActionType, Profile } from "@onlyoffice/ai-chat/core";
import { AssignmentsEngine, CapabilitiesUI } from "@onlyoffice/ai-chat/core";
import { HttpStorageAdapter, storage } from "../storage/index.js";
import { HttpProfilesStorage } from "../storage/profilesStorage.js";
import { assertAiAccess } from "./aiAccess.js";
import { asyncHandler, unpackPositional } from "./_helpers.js";
import { asActionType, asString, isObject } from "../narrow.js";
import { assertEntityAccessible } from "../storage/docspaceFilesApi.js";
import { profileForResponse, withByokProvider } from "./profilesController.js";
import type { ProfileAnswer, ProfileReadAnswer } from "./profilesController.js";

const engine = new AssignmentsEngine({ storage });

// The engine resolves a slot by reading its profile, and throws a plain
// Error, told apart from any other only by its wording, when that read finds
// nothing: a profile deleted without the assignment cascade, or one the
// caller cannot see. For the caller that is the same as an empty slot, not a
// server failure. The resolve operations therefore run on an engine whose
// profile read throws this error itself for a profile that is absent, so it is
// recognised by its class (ts-ai-failure-paths.md §1); a read that fails stays
// the failure it is.
export class AssignedProfileGoneError extends Error {
  readonly status = 404;

  constructor(profileId: string) {
    super(`the assigned profile ${profileId} does not exist`);
    this.name = "AssignedProfileGoneError";
  }
}

class GoneAwareProfiles extends HttpProfilesStorage {
  override async readById(id: string): Promise<Profile | undefined> {
    const profile = await super.readById(id);
    if (profile === undefined) {
      throw new AssignedProfileGoneError(id);
    }
    return profile;
  }
}

class ResolveStorage extends HttpStorageAdapter {
  override profiles = new GoneAwareProfiles();
}

const resolveEngine = new AssignmentsEngine({ storage: new ResolveStorage() });

// Both resolve operations answer the gone profile as an empty slot (404 and
// an empty result respectively) instead of a 500, and so does the gate of a
// new thread (`assertThreadCreatable`).
export async function resolveOrNull(
  actionType: ActionType,
  entityId: string | undefined,
): Promise<Awaited<ReturnType<AssignmentsEngine["tryResolveForAction"]>>> {
  try {
    return await resolveEngine.tryResolveForAction(actionType, entityId);
  } catch (err) {
    if (err instanceof AssignedProfileGoneError) {
      return null;
    }
    throw err;
  }
}

// The resolution as an HTTP response may carry it. The engine resolves with
// the read in-process provider calls use: the provider key and, for an
// `onlyoffice` profile, the internal gateway address and the caller's
// forwarded auth headers (Bug 82821). The profile is read again as
// `profiles/get-by-id` answers it, without the override, and answered by its
// named fields, without `key` and `headers`: the callers of these routes read
// the profile's name and model, and a round names its profile by id.
async function resolvedForResponse(
  resolved: Awaited<ReturnType<typeof resolveOrNull>>,
): Promise<{ profileId: string; profile: ProfileAnswer } | null> {
  if (resolved === null) {
    return null;
  }
  const stored = await storage.profiles.readByIdRaw(resolved.profileId);
  if (!stored) {
    return null;
  }
  return { profileId: resolved.profileId, profile: profileForResponse(stored) };
}

interface AssignBody {
  actionType?: string;
  profileId?: string;
}

interface UnassignBody {
  actionType?: string;
}

interface BulkAssignBody {
  [key: string]: string | undefined;
}

export const assignmentsController = {
  resolveForAction: asyncHandler(async (req, res) => {
    await assertAiAccess();
    const actionType = asActionType(req.query["actionType"]);
    if (!actionType) {
      res.status(400).json({ error: "actionType required" });
      return;
    }
    const entityId = asString(req.query["entityId"]);
    // A nonexistent room used to answer the portal-wide profile with 200;
    // get-all-assignments already 404s it (Bug 82832), and so do both
    // resolve operations now (Bug 84279). An accessible room is accepted;
    // the bindings themselves are portal-wide.
    await assertEntityAccessible(entityId);
    // The engine's throwing variant reports "nothing configured" with a
    // plain Error, which read as a 500 (Bugs 84278, 84450); the lenient
    // variant answers null for the same states (and `resolveOrNull` for an
    // assigned profile that is gone), and that is a 404 here — the status
    // threads/create gives the same condition.
    const result = await resolvedForResponse(await resolveOrNull(actionType, entityId));
    if (result === null) {
      res.status(404).json({ error: `no AI profile is available for ActionType.${actionType}` });
      return;
    }
    res.json(result);
  }),

  tryResolveForAction: asyncHandler(async (req, res) => {
    await assertAiAccess();
    const actionType = asActionType(req.query["actionType"]);
    if (!actionType) {
      res.status(400).json({ error: "actionType required" });
      return;
    }
    const entityId = asString(req.query["entityId"]);
    await assertEntityAccessible(entityId);
    const result = await resolvedForResponse(await resolveOrNull(actionType, entityId));
    res.json(result);
  }),

  assign: asyncHandler(async (req, res) => {
    await assertAiAccess();
    const args = unpackPositional(req.body, ["actionType", "profileId"] as const);
    const actionType = asActionType(args.actionType);
    const profileId = typeof args.profileId === "string" ? args.profileId : undefined;
    if (!actionType || !profileId) {
      res.status(400).json({ error: "actionType and profileId required" });
      return;
    }
    const result = await engine.assign(actionType, profileId);
    res.json(result);
  }),

  unassign: asyncHandler(async (req, res) => {
    await assertAiAccess();
    const args = unpackPositional(req.body, ["actionType"] as const);
    // A request without a body reaches here as `{}`, which is no action type: the query
    // parameter the document promises is read then.
    const sent: unknown = args.actionType;
    const noBody = sent === undefined || (isObject(sent) && Object.keys(sent).length === 0);
    const raw = noBody ? asString(req.query["actionType"]) : sent;
    const actionType = asActionType(raw);
    if (!actionType) {
      res.status(400).json({ error: "actionType required" });
      return;
    }
    await engine.unassign(actionType);
    res.json({ success: true });
  }),

  bulkAssign: asyncHandler<BulkAssignBody>(async (req, res) => {
    await assertAiAccess();
    // Validate the whole body up front: an unknown ActionType key or a
    // non-string value used to be silently dropped, so a caller that mistyped
    // an action or sent a bad profileId got a partial (or empty) assignment
    // under a 200 with no signal anything was wrong (Bug 82831). Reject with a
    // descriptive 400 instead of building a map from only the valid entries.
    const body = req.body;
    if (!isObject(body)) {
      res.status(400).json({
        error: "body must be an object mapping actionType to profileId",
      });
      return;
    }
    const map: Partial<Record<ActionType, string>> = {};
    for (const [k, v] of Object.entries(body)) {
      const actionType = asActionType(k);
      if (!actionType) {
        res.status(400).json({ error: `invalid actionType "${k}"` });
        return;
      }
      if (typeof v !== "string") {
        res.status(400).json({
          error: `profileId for actionType "${k}" must be a string`,
        });
        return;
      }
      map[actionType] = v;
    }
    const result = await engine.bulkAssign(map);
    res.json(result);
  }),

  getAssignment: asyncHandler(async (req, res) => {
    await assertAiAccess();
    const actionType = asActionType(req.query["actionType"]);
    if (!actionType) {
      res.status(400).json({ error: "actionType required" });
      return;
    }
    const profileId = await engine.getAssignment(actionType);
    res.json(profileId);
  }),

  getAllAssignments: asyncHandler(async (req, res) => {
    await assertAiAccess();
    const entityId = asString(req.query["entityId"]);
    // Read-side gating (Bug 82832): a supplied entityId must reference a folder
    // the caller can access — a nonexistent/no-access id 404s. A valid folder
    // is fine: the bindings are portal-wide (review #2), so the model
    // assignment loads the same in ordinary rooms and My Documents. An
    // absent/empty entityId is the ordinary case.
    await assertEntityAccessible(entityId);
    const result = await engine.getAllAssignments(entityId);
    // `expand=profile` answers the assigned profiles themselves instead of
    // their ids, with the catalogue's counts, so a chat can start on one
    // read: the client learns its current model (name, provider,
    // capabilities) and whether the portal has any profile at all without
    // `profiles/list`, which it reads only when the model picker opens. An
    // assignment whose profile is gone is left out, as the id-only answer
    // would point at nothing.
    if (asString(req.query["expand"]) === "profile") {
      const profiles = await storage.profiles.readAllForClient();
      const byId = new Map(profiles.map((profile) => [profile.id, profile]));
      // Each profile by its named fields, as profiles/get-by-id answers it: the
      // list is read for a client, which still hands an administrator the key
      // and headers the settings cards edit, and none of that is this
      // answer's to carry (ts-ai-failure-paths.md §5).
      const assignments: Record<string, ProfileReadAnswer> = {};
      for (const [actionType, profileId] of Object.entries(result)) {
        const profile = profileId ? byId.get(profileId) : undefined;
        if (profile) {
          assignments[actionType] = withByokProvider(profileForResponse(profile), profile);
        }
      }
      // A profile without known capabilities may chat, as the widget's
      // model picker assumes (`CapabilitiesUI.Chat`).
      const canChat = (p: { capabilities?: number | null }) =>
        !p.capabilities || (p.capabilities & CapabilitiesUI.Chat) !== 0;
      res.json({
        assignments,
        profilesTotal: profiles.length,
        chatProfilesTotal: profiles.filter(canChat).length,
      });
      return;
    }
    res.json(result);
  }),

  cascadeProfileDelete: asyncHandler(async (req, res) => {
    await assertAiAccess();
    // The id as the widget's ApiProvider sends a single argument (the bare
    // string as the body), as a named field, or in the query.
    const args = unpackPositional(req.body, ["profileId"] as const);
    const profileId =
      typeof args.profileId === "string" && args.profileId.length > 0
        ? args.profileId
        : asString(req.query["profileId"]);
    if (!profileId) {
      res.status(400).json({ error: "profileId required" });
      return;
    }
    await engine.cascadeProfileDelete(profileId);
    res.json({ success: true });
  }),
};
