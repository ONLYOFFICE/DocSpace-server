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

import { composeToolsAdapters } from "@onlyoffice/ai-chat/core";

import logger from "../log.js";
import { asString, isObject } from "../narrow.js";
import { markForwardHeadersToProvider, setKnowledgeRoomIds } from "../requestContext.js";
import {
  DOCSPACE_INTEGRATION_APPROVAL_SERVER_TYPE,
  HttpToolsAdapter,
  safeGetToolsPrompt,
} from "../tools/httpToolsAdapter.js";
import { KNOWLEDGE_ROOMS_LIMIT, parseKnowledgeRoomIds } from "../tools/knowledgeRooms.js";
import { systemToolsSource } from "../tools/systemTools.js";
import { asyncHandler } from "./_helpers.js";
import { assertAiAccess } from "./aiAccess.js";

// DocSpace tools for the document editor's AI plugin.
//
// The editor chat runs its engine client-side (in the plugin), but the
// DocSpace tools — .NET integration tools and admin-configured MCP
// servers — execute here, with the caller's forwarded credentials and
// the server's connections. The plugin registers them as a HostToolGroup
// whose handlers call these endpoints over the same ai_onExternalFetch
// bridge as chat completions and web search.
//
// The tool CATALOG mirrors what the DocSpace chat engine sees (the same
// composed adapter), so tool names and behavior match the DocSpace chat
// exactly. The web-search pair is excluded: the editor already has the
// engine-built-in web_search / web_crawling via the web-search
// passthrough, and a second identical search tool would only confuse
// the model.
//
// The knowledge bases the editor's chat has connected ride along as
// `knowledgeRoomIds` - repeated in the query of `list`, an array in the
// body of `call` - since the editor's rounds never pass through the chat
// routes that read them off `actionArgs.knowledgeRooms`. They scope the
// .NET knowledge search tool exactly as they do for the DocSpace chat:
// without them the tool is not in the catalog and a call to it is refused.

const EXCLUDED_TOOLS = new Set(["docspace_web_search", "docspace_web_crawling"]);

const httpTools = new HttpToolsAdapter(false, false);
const adapter = composeToolsAdapters(systemToolsSource, httpTools);

// Put the request's knowledge bases in place for the tool context
// (`HttpToolsAdapter.toContext` reads them back), cut and validated as the
// chat rounds cut and validate theirs.
function applyKnowledgeRooms(value: unknown, route: string): void {
  const list = Array.isArray(value) ? value : value === undefined ? [] : [value];
  const { ids, dropped } = parseKnowledgeRoomIds(list);
  if (dropped > 0) {
    logger.warn(
      `editor-tools/${route}: ${dropped} knowledgeRoomIds after the first ${KNOWLEDGE_ROOMS_LIMIT} room ids are ignored`,
    );
  }
  setKnowledgeRoomIds(ids);
}

// Server types whose tools require an approval dialog before execution —
// the same policy the DocSpace chat engine applies via systemServerTypes.
function approvalServerTypes(): Set<string> {
  return new Set([
    ...systemToolsSource.getServerTypes(),
    DOCSPACE_INTEGRATION_APPROVAL_SERVER_TYPE,
  ]);
}

export const editorToolsController = {
  // Sanitized catalog: exactly four fields per tool. Never forward the
  // raw TMCPItem entries — system-server listings can carry transport
  // details that must not reach the browser. `prompt` is the fragment the
  // .NET tools ship for this catalog (the knowledge search's "search first,
  // cite the files" among them), the one the DocSpace chat appends to its
  // system prompt; empty when it could not be read.
  list: asyncHandler(async (req, res) => {
    markForwardHeadersToProvider();
    const entityId = asString(req.query["entityId"]);
    // The listing asks the system MCP servers with the caller's credentials: the access gate
    // comes first (ts-ai-failure-paths.md §3).
    await assertAiAccess(entityId);
    applyKnowledgeRooms(req.query["knowledgeRoomIds"], "list");

    const [grouped, prompt] = await Promise.all([
      adapter.getTools(entityId, { attachmentId: [] }),
      safeGetToolsPrompt(httpTools, entityId, []),
    ]);
    const approval = approvalServerTypes();

    const tools: Array<{
      name: string;
      description: string;
      inputSchema: Record<string, unknown>;
      requireApproval: boolean;
    }> = [];
    for (const [serverType, items] of Object.entries(grouped)) {
      for (const item of items) {
        if (EXCLUDED_TOOLS.has(item.name)) continue;
        tools.push({
          name: item.name,
          description: item.description ?? "",
          inputSchema: item.inputSchema ?? { type: "object", properties: {} },
          // Server-type policy, overridable per tool: read-only (GET) MCP
          // operations arrive with `requireApproval: false` from
          // systemToolsSource and run without a dialog.
          requireApproval: approval.has(serverType) && item.requireApproval !== false,
        });
      }
    }

    res.json({ tools, prompt });
  }),

  call: asyncHandler(async (req, res) => {
    markForwardHeadersToProvider();
    const body = isObject(req.body) ? req.body : {};
    const name = typeof body["name"] === "string" ? body["name"].trim() : "";
    const args = isObject(body["arguments"]) ? body["arguments"] : {};
    const entityId = typeof body["entityId"] === "string" ? body["entityId"] : undefined;

    if (!name || EXCLUDED_TOOLS.has(name)) {
      res.status(400).json({ error: "Unknown tool name" });
      return;
    }
    // The system tools run against the MCP server with the caller's own
    // credentials and never pass through the AI service, so with AI switched
    // off a folder still got created and a file deleted (Bugs 84390, 84391).
    // The name is judged before the gate: that order is contract, pinned by
    // EditorToolAiDisabledTests (CONTRACT passthrough-13 in the route test).
    await assertAiAccess(entityId);
    // Before the catalog is read: the knowledge search is offered, and runs,
    // only for the bases the call names.
    applyKnowledgeRooms(body["knowledgeRoomIds"], "call");

    // A name no adapter owns fell through to the last one, whose "tool not
    // available" came back as a 200 tool result — right for a chat round,
    // where the model must read the failure, wrong for this REST route,
    // which documents a 400 (Bug 84394). The name is matched exactly
    // against what `list` would offer, surrounding whitespace aside.
    const offered = await adapter.getTools(entityId, { attachmentId: [] });
    const known = Object.values(offered).some((items) =>
      items.some((item) => item.name === name && !EXCLUDED_TOOLS.has(item.name)),
    );
    if (!known) {
      res.status(400).json({ error: "Unknown tool name" });
      return;
    }

    // The adapter returns whatever the tool produced; the plugin relays it
    // to the model as a string. Tool failures come back as `{ error }`
    // payloads from the adapters themselves, so the model sees the error
    // text instead of a broken round.
    const result = await adapter.callTool(name, args, entityId);
    res.json({
      result: typeof result === "string" ? result : JSON.stringify(result ?? {}),
    });
  }),
};
