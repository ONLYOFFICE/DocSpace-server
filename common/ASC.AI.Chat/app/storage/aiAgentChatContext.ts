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

// The chat context of an AI agent: what a round whose `entityId` is an
// agent runs on, instead of what the composer sent. An agent is a room
// (`FolderType.AiAgent`) whose sources are linked skill sets and
// knowledge bases; both are read from the Files API with the caller's
// credentials — the room (`GET api/2.0/files/rooms/{id}`: the caller's
// `access` and `inRoom`) and its sources (`GET api/2.0/files/rooms/{id}/sources`).
// The agent's model is its own (`GET api/2.0/files/rooms/{id}/model`),
// else the portal's Chat assignment; the
// skill sets are connected as context (skills) rooms, the knowledge
// bases as `actionArgs.knowledgeRooms`. Every room the
// server lists is active and readable by the caller.

import { contextFolderIdsOf } from "./contextFolders.js";
import { storage } from "./index.js";
import { filesApiGet, getMyDocumentsFolderId, resolveAiAgentEntityId } from "./docspaceFilesApi.js";
import { refreshContextRoomSkills } from "./contextRoomSkills.js";
import { CONTEXT_CLOUD, parseSkillsCatalog } from "./roomSkills.js";
import { ActionType, CapabilitiesUI } from "@onlyoffice/ai-chat/core";
import type { Profile } from "@onlyoffice/ai-chat/core";
import { getArray, getBoolean, getNumber, getObjectArray, getString, isObject } from "../narrow.js";
import type { JsonObject } from "../narrow.js";
import logger from "../log.js";
import { markAiAgentRound } from "../requestContext.js";
import { objectOrNone, UpstreamShapeError } from "./upstreamShape.js";

/** The ids of the rooms linked to an agent, by kind, in the order the server lists them. */
interface AiAgentSources {
  skillSetIds: number[];
  knowledgeRoomIds: number[];
}

// `AiAgentSourcesDto` always carries both lists, empty for an agent that links no room. An
// answer without one of them is unknown, not "no rooms": read as none, the round would run
// without the agent's instructions and knowledge (ts-ai-failure-paths.md §1). A room of the
// list that names no numeric id is dropped by itself.
function roomIdsOf(raw: unknown, key: string): number[] {
  const rooms = isObject(raw) ? getArray(raw, key) : undefined;
  if (rooms === undefined) {
    throw new UpstreamShapeError("GET files/rooms/{id}/sources");
  }
  return rooms
    .map((room) => (isObject(room) ? getNumber(room, "id") : undefined))
    .filter((id): id is number => id !== undefined);
}

/** The rooms linked to the agent (`GET api/2.0/files/rooms/{id}/sources`), sorted by title. */
async function readAgentSources(agentId: string): Promise<AiAgentSources> {
  const raw = await filesApiGet(`rooms/${encodeURIComponent(agentId)}/sources`);
  return {
    skillSetIds: roomIdsOf(raw, "instructionsRooms"),
    knowledgeRoomIds: roomIdsOf(raw, "knowledgeRooms"),
  };
}

export interface AiAgentChatContext {
  agentId: number;
  title: string;
  /** The caller's `access` on the room: 1 agent owner, 9 Agent manager, 11 Member (the room's Content creator), 0 none (an admin outside the agent). */
  myRole: number;
  /** Members only: owner, Agent manager, Member (the room's `inRoom`). */
  canChat: boolean;
  /** The agent's own model (its scoped Chat assignment); `null` = the portal default. */
  profileId: string | null;
  /** The model the round runs on; `null` when none is configured. */
  effectiveProfileId: string | null;
  profileAvailable: boolean;
  /**
   * `effectiveProfileId` names a profile that no profile read answers any
   * more: removed, or restricted out of the portal's catalogue. Not set for a
   * profile that exists and cannot chat. The Files service reports an agent
   * model that is gone as no model at all, so this is seen on the portal's
   * Chat/Default binding the round falls back to, never on the agent's own.
   */
  profileUnknown: boolean;
  skillSetIds: number[];
  knowledgeRoomIds: number[];
  unavailableRoomIds: number[];
}

/** What a round handler answers instead of streaming when the agent refuses it. */
export interface AiAgentRoundRefusal {
  status: number;
  body: { error: string; code?: string };
}

/**
 * Whether a profile can serve a chat round. A profile that names no
 * capabilities - no mask, or an empty one, as a model of an unknown kind
 * has - can: the Files service accepts such a profile as an agent's model
 * (`AiChatService.SetModelAsync`), and the chat engine runs it.
 */
function canChat(profile: Pick<Profile, "capabilities"> | null | undefined): boolean {
  if (!profile) {
    return false;
  }
  const { capabilities } = profile;
  return (
    typeof capabilities !== "number" ||
    capabilities === 0 ||
    (capabilities & CapabilitiesUI.Chat) !== 0
  );
}

// The agent's own model (`GET files/rooms/{id}/model`, readable by every
// member), or `null` when none is selected or its profile was removed: the
// `AiAgentModelDto` then carries no `profileId`, or a null one. Any other
// answer (a list, a text, a `profileId` that is not text) is unknown, not
// "no model of its own": the round would run on the portal's model instead.
async function readAgentProfileId(agentId: string): Promise<string | null> {
  const call = "GET files/rooms/{id}/model";
  const model = objectOrNone(await filesApiGet(`rooms/${encodeURIComponent(agentId)}/model`), call);
  const profileId = model?.["profileId"];
  if (profileId !== undefined && profileId !== null && typeof profileId !== "string") {
    throw new UpstreamShapeError(call);
  }
  return profileId || null;
}

// The model the portal chats on: the profile bound to the Chat action, or to
// the Default slot when that action has none (the slot the portal fills by
// itself). `null` when neither is bound. A failed read is not "no model": it
// throws, so an outage of the AI service is not reported as an agent whose
// model is unavailable.
export async function portalChatProfileId(): Promise<string | null> {
  return (
    (await storage.assignments.readByType(ActionType.Chat)) ??
    (await storage.assignments.readByType(ActionType.Default))
  );
}

// The model an agent round runs on: the agent's own, else the portal's,
// and whether it names a profile that exists and can chat. The Files service
// answers no model both for an agent that never chose one and for one
// whose profile was removed, so either runs on the portal's model.
async function effectiveProfile(
  agentId: string,
): Promise<{ own: string | null; id: string | null; available: boolean; unknown: boolean }> {
  const own = await readAgentProfileId(agentId);
  const id = own ?? (await portalChatProfileId());
  if (!id) {
    return { own, id: null, available: false, unknown: false };
  }
  // Absent (`undefined`) is the profile that was removed. A read that fails
  // is passed on: an outage of the AI service is not an agent whose model
  // is unavailable.
  const profile = await storage.profiles.readById(id);
  return { own, id, available: canChat(profile), unknown: profile === undefined };
}

/**
 * The agent's chat context when `entityId` is an AI agent, `undefined`
 * otherwise. An agent the caller cannot see answers 403 or 404 upstream,
 * which propagates as such.
 */
export async function readAiAgentChatContext(
  entityId: string | undefined,
): Promise<AiAgentChatContext | undefined> {
  const agentId = await resolveAiAgentEntityId(entityId);
  if (!agentId) {
    return undefined;
  }
  const [agent, sources, profile] = await Promise.all([
    filesApiGet(`rooms/${encodeURIComponent(agentId)}`),
    readAgentSources(agentId),
    effectiveProfile(agentId),
  ]);
  if (!isObject(agent)) {
    throw new UpstreamShapeError("GET files/rooms/{id}");
  }
  return {
    agentId: getNumber(agent, "id") ?? Number(agentId),
    title: getString(agent, "title") ?? "",
    myRole: getNumber(agent, "access") ?? 0,
    canChat: getBoolean(agent, "inRoom") === true,
    profileId: profile.own,
    effectiveProfileId: profile.id,
    profileAvailable: profile.available,
    profileUnknown: profile.unknown,
    skillSetIds: sources.skillSetIds,
    knowledgeRoomIds: sources.knowledgeRoomIds,
    unavailableRoomIds: [],
  };
}

// The linked skill sets with their current skills, in the
// `actionArgs.contextRooms` shape: one read of the agent's skills catalog
// (`GET api/2.0/files/rooms/{id}/skills`), kept in linked order. Best-effort:
// when the catalog cannot be read the round runs without the skills.
async function linkedSkillRooms(agentId: number, roomIds: number[]): Promise<JsonObject[]> {
  if (roomIds.length === 0) {
    return [];
  }
  let catalog = new Map<string, { id: string; name: string; description: string }[]>();
  try {
    const rooms = parseSkillsCatalog(
      await filesApiGet(`rooms/${encodeURIComponent(String(agentId))}/skills`),
    );
    catalog = new Map(rooms.map((room) => [room.id, room.skills]));
  } catch (err) {
    logger.warn(
      `AI agent ${agentId}: skills not read, the round runs without them: ${
        err instanceof Error ? err.message : String(err)
      }`,
    );
  }
  return roomIds.map((id) => ({
    cloud: CONTEXT_CLOUD,
    id: String(id),
    skills: (catalog.get(String(id)) ?? []).map(({ id: skillId, name, description }) => ({
      id: skillId,
      name,
      description,
    })),
  }));
}

/**
 * Bind a chat round to its AI agent. When the round's `entityId` is an
 * agent, rewrites the request body in place from the agent's stored
 * settings only — nothing the composer sent for these fields is kept:
 * `profileId` becomes the agent's effective model, `actionArgs.contextRooms`
 * the linked skill sets with their skills and
 * `actionArgs.knowledgeRooms` the linked knowledge bases (each limited to the
 * rooms the caller can read, in linked order). The context folders are the
 * ones the caller picked in the agent (`actionArgs.folderContexts`, up to
 * `CONTEXT_FOLDERS_LIMIT`); the first of them becomes `contextEntityId` (the
 * scope of the file tools). With none picked that scope is the caller's My
 * documents, which an agent has no location of its own to offer.
 * Returns the refusal to answer instead of the round — 403 when the caller
 * may not chat in the agent, 400 `unknown profileId` when the model the
 * round would run on names no profile any more, 409 `projectModelUnavailable`
 * when there is no model or it cannot chat — or `null` to go on.
 *
 * Outside an agent the body keeps what the composer sent, except that the
 * skills of the picked skill sets are read again for this round.
 */
export async function applyAiAgentChatContext(body: unknown): Promise<AiAgentRoundRefusal | null> {
  if (!isObject(body)) {
    return null;
  }
  const entityId = typeof body["entityId"] === "string" ? body["entityId"] : undefined;
  const context = await readAiAgentChatContext(entityId);
  if (!context) {
    await refreshContextRoomSkills(body);
    return null;
  }
  // From here the round's folder is the agent's choice, not the user's location.
  markAiAgentRound();
  if (!context.canChat) {
    return {
      status: 403,
      body: { error: "You cannot chat in this AI agent" },
    };
  }
  // The model the round would run on names no profile any more - removed, or
  // restricted out of the portal's catalogue after it was bound - so it is an
  // unknown profile, as send-with-stream answers one outside an agent: 400
  // `unknown profileId` (Bug 84301). The Files service reports an agent's
  // own model that is gone as no model, so the round falls back to the
  // portal's binding and this fires when that binding is gone too; a gone
  // own model with a usable portal model runs on the portal's, never on the
  // restricted one. The code stays, so the client still shows its
  // agent-model note.
  if (context.profileUnknown && context.effectiveProfileId) {
    return {
      status: 400,
      body: {
        error: `unknown profileId: ${context.effectiveProfileId}`,
        code: "projectModelUnavailable",
      },
    };
  }
  if (!context.profileAvailable || !context.effectiveProfileId) {
    return {
      status: 409,
      body: {
        error: "The model of this AI agent is not available",
        code: "projectModelUnavailable",
      },
    };
  }

  body["profileId"] = context.effectiveProfileId;

  const actionArgs = isObject(body["actionArgs"]) ? body["actionArgs"] : {};
  const contextRooms = await linkedSkillRooms(context.agentId, context.skillSetIds);

  const knowledgeRooms = context.knowledgeRoomIds.map((id) => ({
    cloud: "docspace",
    id: String(id),
  }));

  const nextArgs: JsonObject = { ...actionArgs };
  if (contextRooms.length > 0) {
    nextArgs["contextRooms"] = contextRooms;
  } else {
    delete nextArgs["contextRooms"];
  }
  if (knowledgeRooms.length > 0) {
    nextArgs["knowledgeRooms"] = knowledgeRooms;
  } else {
    delete nextArgs["knowledgeRooms"];
  }
  delete nextArgs["knowledgeRoom"];
  const [pickedFolderId] = contextFolderIdsOf(nextArgs);
  if (pickedFolderId) {
    body["contextEntityId"] = pickedFolderId;
  } else {
    // My documents is where the round works, not a folder the user selected:
    // it is the location, and the list of context folders stays empty.
    delete nextArgs["folderContext"];
    delete nextArgs["folderContexts"];
    const myDocumentsId = await getMyDocumentsFolderId();
    if (myDocumentsId) {
      body["contextEntityId"] = myDocumentsId;
    } else {
      logger.warn(
        `AI agent ${context.agentId}: My documents not resolved, the round has no folder context`,
      );
      delete body["contextEntityId"];
    }
  }
  body["actionArgs"] = nextArgs;

  if (context.unavailableRoomIds.length > 0) {
    logger.debug(
      `AI agent ${context.agentId}: rooms ${context.unavailableRoomIds.join(",")} not usable by the caller`,
    );
  }
  return null;
}
