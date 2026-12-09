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
// source code, which remains licensed under the GNU AGPL version 3.
//
// SPDX-License-Identifier: AGPL-3.0-only

// The skill tool of the chat: `create_skill` saves one skill, written by the chat's own model in
// the conversation, into the Instructions room the user is in. Like `install_plugin` it is the
// step that puts the result of a conversation into the portal; unlike a plugin nothing is built
// or delegated - a skill is one Markdown file, and the model that talked the request through
// writes it.
//
// Offered in a round whose folder is an Instructions room the caller may create files in. The
// tool takes no room among its arguments: the room is the folder of the request that runs the
// call, checked under the caller's rights in that request.
//
// That folder is where the user is only outside an AI project. A round of a project is given
// the first context folder picked in the project, or My documents (`applyAiProjectChatContext`);
// were that folder an Instructions room, the skill would be saved into a room the user has not
// open and the approval card does not name. So a project round has no `create_skill`.

import type { TMCPItem, ToolCallOptions, ToolsAdapter } from "@onlyoffice/ai-chat/core";

import { SKILL_CREATE_TYPE } from "../../config/index.js";
import logger from "../log.js";
import { isObject } from "../narrow.js";
import { isAiProjectRound } from "../requestContext.js";
import { DocspaceApiHttpError, getFolderInfoCached } from "../storage/docspaceFilesApi.js";
import { UpstreamShapeError } from "../storage/upstreamShape.js";
import type { DocspaceFolderInfo } from "../storage/docspaceFilesApi.js";
import { uploadFile } from "../storage/docspaceFileTransfer.js";
import { getRoomSkills } from "../storage/roomSkills.js";
import { writeWasRefused } from "../storage/writeOutcome.js";
import {
  buildSkillFile,
  cleanTitle,
  flattenDescription,
  isInstructionsRoom,
  MAX_DESCRIPTION_LENGTH,
  MAX_NAME_LENGTH,
  parseSkill,
  toSkillName,
} from "./generateSkill.js";

export const CREATE_SKILL_TOOL_NAME = "create_skill";

/**
 * Length of the instructions a call may carry. The chat reads a skill's body up to 64 K
 * characters (`SKILL_BODY_CAP` of the widget, see `MAX_SKILL_BYTES` in `storage/roomSkills.ts`),
 * so a longer one would be saved and then followed only in part.
 */
export const MAX_INSTRUCTIONS_CHARS = 60_000;

// What the chat's model has to know to write a skill: the rules `generateSkill.ts` gives the
// model of the one-round generation, retold for a model that also talks to the user. Read both
// again when the format the Files service validates (`SkillFrontmatter`) changes.
const CREATE_SKILL_TOOL: TMCPItem = {
  name: CREATE_SKILL_TOOL_NAME,
  description:
    "Create a skill in the room the user is in, which is a set of skills. A skill is one " +
    "Markdown file that teaches an AI assistant how to do one kind of task: the assistant sees " +
    "only the skill's name and description until a request matches, then reads the instructions " +
    "and follows them. " +
    "Do not call this tool on a request that leaves the skill unclear. First ask the user what " +
    "is open, with the ask_user_question tool when it is offered and in plain text otherwise, " +
    "two or three questions at a time: what task the skill is for, which requests should " +
    "trigger it, what the result should look like, and the conventions, steps and checks that " +
    "matter to the user. Do not ask what the user has already said. Before the call, show the " +
    "user the name and a short outline of the skill and let them correct it. " +
    "The instructions: start with a level-one heading naming the skill and one or two sentences " +
    "on its purpose; stay concise, giving a capable model only the context it does not already " +
    "have; give the workflow as numbered steps in the imperative mood when the task has an " +
    "order, otherwise as short rules; include a template of the expected output when the " +
    "result has a fixed shape, and one or two short examples when they make it clearer; name " +
    "the edge cases and what to ask the user when information is missing; stay self-contained, " +
    "never referring to scripts, other files, folders or tools that are not part of a normal " +
    "conversation; a focused skill is usually 30 to 150 lines. Write the description and the " +
    "instructions in the language of the user's request unless the user asks for another one. " +
    "Returns the id and the title of the file created, and the skill's name and description " +
    "as they were saved. One call creates one skill, and a set of skills holds one skill " +
    "of a name: a call whose title gives the name of a skill that exists there is refused, so " +
    "do not repeat a call that succeeded. To change a skill that exists, tell the user to edit it in the room.",
  inputSchema: {
    type: "object",
    properties: {
      title: {
        type: "string",
        description:
          `The skill's title, which also names its file: two to five plain words that say what ` +
          `the skill does, at most ${MAX_NAME_LENGTH} characters, with no quotes, punctuation or ` +
          "file extension",
      },
      description: {
        type: "string",
        description:
          "What the skill does and when to use it - the tasks, the kinds of input and the " +
          "words in a request that should trigger it - in the third person, on one line, at " +
          `most ${MAX_DESCRIPTION_LENGTH} characters, with no angle brackets`,
      },
      instructions: {
        type: "string",
        description:
          "The body of the skill in Markdown, without a frontmatter: the name and the " +
          `description are written into the file from the two fields above. At most ${MAX_INSTRUCTIONS_CHARS} characters`,
      },
    },
    required: ["title", "description", "instructions"],
  },
  serverType: SKILL_CREATE_TYPE,
  // Asks under the default permission mode too, as `install_plugin` does: the call puts a file
  // into a room that other people's chats read their skills from. The user may pre-approve it,
  // and the mode that runs every tool unasked runs it as well.
  requireApproval: true,
  enabled: true,
};

/** Whether skills can be created in the folder by the caller. */
function takesSkills(info: DocspaceFolderInfo | undefined): boolean {
  return info !== undefined && isInstructionsRoom(info) && info.canCreate !== false;
}

const IN_AN_AI_PROJECT =
  "Skills are created in a set of skills the user has open, and this conversation is in an AI project. Nothing was created.";

const NOT_A_SET_OF_SKILLS =
  "The room is not a set of skills the user can create files in. Nothing was created.";

/**
 * Whether the round's folder takes skills from the caller. A 403 is the portal's answer that the
 * caller may not read the folder, so it is a "no" like a 404; any other failure is thrown.
 */
async function roomTakesSkills(roomId: string): Promise<boolean> {
  try {
    return takesSkills(await getFolderInfoCached(roomId));
  } catch (err) {
    if (err instanceof DocspaceApiHttpError && err.status === 403) {
      return false;
    }
    throw err;
  }
}

const WRAPPER_OPENS = /^```(?:markdown|md)?[ \t]*$/i;
const BLOCK_CLOSES = /^```[ \t]*$/;

/**
 * Instructions a model wrapped whole in a fence marked `markdown`, `md` or with no language,
 * without that fence. The fence is a wrapper when each block between its two lines opens with
 * a language and is closed. Anything else is returned trimmed: a block of another language, or
 * text where a fence without a language follows the first line outside a block - the first line
 * then opens a block of the text's own.
 */
function unwrapMarkdown(text: string): string {
  const trimmed = text.trim();
  const lines = trimmed.split(/\r?\n/);
  const inner = lines.slice(1, -1);
  if (
    lines.length < 2 ||
    !WRAPPER_OPENS.test(lines[0] ?? "") ||
    !BLOCK_CLOSES.test(lines[lines.length - 1] ?? "")
  ) {
    return trimmed;
  }
  let inBlock = false;
  for (const line of inner) {
    if (BLOCK_CLOSES.test(line)) {
      if (!inBlock) {
        return trimmed;
      }
      inBlock = false;
    } else if (line.startsWith("```") && !inBlock) {
      inBlock = true;
    }
  }
  return inBlock ? trimmed : inner.join("\n").trim();
}

async function createSkill(args: Record<string, unknown>, roomId: string): Promise<string> {
  const { title: rawTitle, description: rawDescription, instructions: rawInstructions } = args;
  if (
    typeof rawTitle !== "string" ||
    typeof rawDescription !== "string" ||
    typeof rawInstructions !== "string"
  ) {
    return `${CREATE_SKILL_TOOL_NAME} requires 'title', 'description' and 'instructions', three strings. Nothing was created.`;
  }
  const title = cleanTitle(rawTitle);
  if (!title) {
    return "'title' must contain a letter or a digit. Nothing was created.";
  }
  const description = flattenDescription(rawDescription);
  if (!description) {
    return "'description' must say what the skill does and when to use it. Nothing was created.";
  }
  if (description.length > MAX_DESCRIPTION_LENGTH) {
    return `'description' is over ${MAX_DESCRIPTION_LENGTH} characters: shorten it. Nothing was created.`;
  }
  if (rawInstructions.length > MAX_INSTRUCTIONS_CHARS) {
    return `'instructions' is over ${MAX_INSTRUCTIONS_CHARS} characters: shorten the skill. Nothing was created.`;
  }
  // A model that wrote the whole file all the same: its frontmatter is dropped, as the file's
  // own is written from the two fields the Files service validates. A leading block is a
  // frontmatter when the text, once unwrapped, starts with it and it has a `name:` or a
  // `description:` line. `parseSkill` is asked only then: it takes a fence of any language off.
  const unwrapped = unwrapMarkdown(rawInstructions);
  const parsed = unwrapped.startsWith("---") ? parseSkill(unwrapped) : undefined;
  const body =
    parsed === undefined || (parsed.name === undefined && parsed.description === undefined)
      ? unwrapped
      : parsed.body;
  if (!body) {
    return "'instructions' is empty. Nothing was created.";
  }
  // The request that approves a paused call is not the one that offered the tool, and names
  // its folder itself.
  if (!(await roomTakesSkills(roomId))) {
    return NOT_A_SET_OF_SKILLS;
  }

  const name = toSkillName(title);
  // The upload numbers the title of a same-named file, but the name in the frontmatter stays: a
  // repeated call would leave two skills answering one command. The catalog is what the chat
  // reads the room's skills from; a catalog that cannot be read is unknown, not empty, and the
  // failure is answered by `callTool` before anything is saved.
  const taken = (await getRoomSkills(roomId)).some((skill) => skill.name.toLowerCase() === name);
  if (taken) {
    return `A skill named "${name}" already exists in this set of skills. Nothing was created. Give the new skill another title, or tell the user to edit the existing one in the room.`;
  }
  const bytes = new TextEncoder().encode(buildSkillFile(name, description, body));
  try {
    const file = await uploadFile(roomId, `${title}.md`, bytes, "text/markdown");
    logger.info(`${CREATE_SKILL_TOOL_NAME}: "${name}" saved as file ${file.id} in ${roomId}`);
    return JSON.stringify({
      created: true,
      fileId: file.id,
      title: file.title,
      name,
      description,
    });
  } catch (err) {
    // The save answers for itself (ts-ai-failure-paths.md §6): only a refusal says that nothing
    // was made. For the log only: the message of an upstream error names the internal address.
    logger.warn(`${CREATE_SKILL_TOOL_NAME}: "${name}" was not saved in ${roomId}: ${String(err)}`);
    if (err instanceof DocspaceApiHttpError && writeWasRefused(err)) {
      // The Files service refuses a skill over the room's limit of skills and a file it cannot
      // read as one; its reason is not relayed (the error carries no body).
      return `The workspace refused to save the skill: it answered ${err.status}. Nothing was created.`;
    }
    return "The workspace's answer to saving the skill could not be read: the skill may or may not have been created. Ask the user to look for it in the room before creating it again.";
  }
}

export const skillTools: ToolsAdapter = {
  // Asked on every chat round, and nothing here fails the round. The folder is the round's own,
  // which a primed round already holds, so the offer costs no request of its own there.
  async getTools(entityId?: string): Promise<Record<string, TMCPItem[]>> {
    if (!entityId || isAiProjectRound()) {
      return {};
    }
    let offered: boolean;
    try {
      offered = await roomTakesSkills(entityId);
    } catch (err) {
      // A folder that could not be read is unknown, not absent (ts-ai-failure-paths.md §1). The
      // tool is left out of this round all the same: the round has to go on without it.
      logger.warn(`${CREATE_SKILL_TOOL_NAME}: the round's folder was not read: ${String(err)}`);
      offered = false;
    }
    return offered ? { [SKILL_CREATE_TYPE]: [CREATE_SKILL_TOOL] } : {};
  },

  async callTool(
    toolName: string,
    args: Record<string, unknown>,
    entityId?: string,
    _options?: ToolCallOptions,
  ): Promise<unknown> {
    if (toolName !== CREATE_SKILL_TOOL_NAME) {
      return `Unknown tool "${toolName}"`;
    }
    if (!entityId) {
      return "Skills are created in a set of skills, and this conversation is in no room. Nothing was created.";
    }
    if (isAiProjectRound()) {
      return IN_AN_AI_PROJECT;
    }
    try {
      return await createSkill(isObject(args) ? args : {}, entityId);
    } catch (err) {
      // Contract: a failure is a result, never a throw - a throw aborts the chat stream. The
      // save answers for itself above, so what arrives here failed before anything was saved.
      logger.warn(`${CREATE_SKILL_TOOL_NAME} failed: ${String(err)}`);
      if (err instanceof DocspaceApiHttpError) {
        return `The room could not be checked: the workspace answered ${err.status}. Nothing was created.`;
      }
      if (err instanceof UpstreamShapeError) {
        return "The room could not be checked: the workspace's answer could not be read. Nothing was created.";
      }
      return "The call could not be completed due to an internal error. Nothing was created.";
    }
  },
};
