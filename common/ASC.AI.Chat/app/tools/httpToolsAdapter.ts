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

import { randomUUID } from "crypto";
import { aiService } from "../storage/httpClient.js";
import { storage } from "../storage/index.js";
import {
  getKnowledgeRoomIds,
  getResolvedFormId,
  setResolvedFormId,
  getResolvedAttachmentId,
  setResolvedAttachmentId,
} from "../requestContext.js";
import { getArray, getString, isObject, parseInt10 } from "../narrow.js";
import logger from "../log.js";
import { UpstreamShapeError } from "../storage/upstreamShape.js";
import type { ToolsAdapter, TMCPItem } from "@onlyoffice/ai-chat/core";
import { toolErrorForLog } from "./toolErrorLog.js";

const LIST_PATH = "/tools/list";
const CALL_PATH = "/tools/call";

// Group key for the disabled / allow-always filters in `storage.toolPrefs`.
// DocSpace tools are a single logical source, so they share one serverType.
// Distinct from the MCP server name ("docspace") so Object.assign in
// composeToolsAdapters does not overwrite the 23 MCP tools with these 3.
// Canonical values live in config/index.ts (see the note there); re-exported
// here so existing importers keep working.
import {
  DOCSPACE_INTEGRATION_SERVER_TYPE as SERVER_TYPE,
  DOCSPACE_INTEGRATION_APPROVAL_SERVER_TYPE,
  getDocumentAgent,
  WEB_SEARCH_TYPE,
} from "../../config/index.js";

export { DOCSPACE_INTEGRATION_APPROVAL_SERVER_TYPE };

const APPROVAL_TOOL_NAMES = new Set<string>([
  "onlyoffice_generate_docx",
  "onlyoffice_generate_presentation",
  "onlyoffice_generate_form",
]);

type ToolsList = {
  tools: TMCPItem[];
  prompt: string;
};

// Relative editor link for a DocSpace file — the same shape the knowledge
// search citations use. Relative on purpose: the chat renders links as plain
// anchors, so a page-relative or invented href (`?fileId=1`, `Report.docx`)
// resolves against the current page and opens something else than the file
// (Bug 84152).
export function fileEditorUrl(fileId: string | number): string {
  return `/doceditor?fileId=${encodeURIComponent(String(fileId))}`;
}

const GENERATED_FILE_LINK_HINT =
  "The result contains `url`, the relative link to the created file. " +
  "When you mention the file in your reply, link it exactly as " +
  "`[<title>](<url>)`, copying `url` verbatim — never invent, shorten or " +
  "rewrite the link, and never link to the file by its id or title alone.";

// Attach `url` to a generate-tool result so the model has a real link to
// quote. C# `ToolResponse<GeneratedFileResult>` serializes as
// `{ data: { id, title, parentId, parentTitle } }` (camelCase; PascalCase
// tolerated for older servers). Anything else passes through untouched.
export function withGeneratedFileUrl(value: unknown): unknown {
  if (!isObject(value)) {
    return value;
  }
  const data = isObject(value["data"])
    ? value["data"]
    : isObject(value["Data"])
      ? value["Data"]
      : null;
  if (!data) {
    return value;
  }
  const id = data["id"] ?? data["Id"];
  if ((typeof id !== "number" && typeof id !== "string") || id === "") {
    return value;
  }
  const dataKey = "data" in value ? "data" : "Data";
  return { ...value, [dataKey]: { ...data, url: fileEditorUrl(id) } };
}

// `ToolContext` on the C# side — `{ folderId, formId, attachmentId, knowledgeRoomId, knowledgeRoomIds, webCrawlingAvailable }`.
// `entityId` is the opaque widget scope token; for room-bound chat it carries the room id.
// `attachmentId` keys the per-attachment analyze intent that gates the form-data tools.
// `knowledgeRoomIds` are the knowledge rooms the composer connected; `knowledgeRoomId` is the
// first of them (0 = none), what an older .NET side reads.
type ToolContextDto = {
  folderId: number;
  formId: number;
  attachmentId: string;
  formSubAgent: boolean;
  knowledgeRoomId: number;
  knowledgeRoomIds: number[];
  webCrawlingAvailable: boolean;
};

const WEB_CRAWLING_TOOL = "web_crawling";
const KNOWLEDGE_WEBSITES_TOOL = "onlyoffice_knowledge_websites";

async function webCrawlingAvailable(entityId: string | undefined): Promise<boolean> {
  const [config, disabled] = await Promise.all([
    storage.webSearch.read(entityId),
    storage.toolPrefs.readDisabled(entityId),
  ]);
  return config !== null && !(disabled[WEB_SEARCH_TYPE] ?? []).includes(WEB_CRAWLING_TOOL);
}

// A ref-carrying content part encodes `{ref, title, kind}` as JSON in
// `mimeType` (file parts) or `image` (image parts) — mirrors
// `@onlyoffice/ai-chat/core`'s internal (unexported) `extractRefIdsFromMessage`.
function parseRef(value: unknown): string | null {
  if (typeof value !== "string" || value.length === 0 || value[0] !== "{") {
    return null;
  }
  try {
    const parsed: unknown = JSON.parse(value);
    return isObject(parsed) && typeof parsed["ref"] === "string" ? parsed["ref"] : null;
  } catch {
    return null;
  }
}

/**
 * Extract attachment ref ids from a single `ThreadMessageLike`-shaped
 * message (loosely typed — only the fields read here matter). Used to give
 * `getPrompt` (called outside the engine, before `getTools` sees the
 * message) the same attachment context.
 */
export function extractAttachmentRefIds(message: unknown): string[] {
  if (!isObject(message)) {
    return [];
  }
  const content = message["content"];
  if (!Array.isArray(content)) {
    return [];
  }
  const ids: string[] = [];
  const seen = new Set<string>();
  for (const part of content) {
    if (!isObject(part)) {
      continue;
    }
    const ref =
      part["type"] === "file"
        ? parseRef(part["mimeType"])
        : part["type"] === "image"
          ? parseRef(part["image"])
          : null;
    if (ref && !seen.has(ref)) {
      seen.add(ref);
      ids.push(ref);
    }
  }
  return ids;
}

// Resolve an attachment ref id to the DocSpace numeric file id the C# side
// expects as `formId`. `HttpAttachmentsStorage` composes `path` as
// `${entryId}/${title}` (see `dtoToAttachment`) — the leading segment is the
// DocSpace entry id, echoed back verbatim from `/attachments`.
// Whether the file actually is a started form is validated on the C# side
// (`FormDataToolsFactory.TryInitAsync`); a non-form id resolves to an empty
// tool bundle.
async function resolveForm(
  attachmentId: string[] | undefined,
): Promise<{ formId: number; attachmentId: string }> {
  if (!attachmentId || attachmentId.length === 0) {
    return { formId: 0, attachmentId: "" };
  }
  // A failed read (5xx, timeout, a body of the wrong shape) is not "no form attached": it
  // rejects, so the list fails instead of offering the round's tools without the form. A ref
  // the AI service does not know comes back as null and is skipped below.
  const records = await storage.attachments.readManyByIds(attachmentId);
  for (const record of records) {
    const entryId = record?.path?.split("/", 1)[0];
    const numeric = parseInt10(entryId, 0) ?? 0;
    if (numeric > 0) {
      // The attachment id keys the analyze intent on the C# side.
      return { formId: numeric, attachmentId: record?.id ?? "" };
    }
  }
  return { formId: 0, attachmentId: "" };
}

// The failures of a read of the round's form, told apart from a failed
// tools/list call: the prompt may go missing, the form may not
// (`safeGetToolsPrompt`). The error itself travels on unchanged, so a caller
// still sees the read's own status.
const formReadFailures = new WeakSet<Error>();

function formReadFailure(err: unknown): Error {
  const failure = err instanceof Error ? err : new Error(String(err), { cause: err });
  formReadFailures.add(failure);
  return failure;
}

// Resolve the round's form context from the attachment refs the controller
// passes — the current message's own, or the thread history's when it has none
// (see `withToolsPrompt`). The resolved formId is cached in the per-request
// context so the engine's later `getTools` and same-turn `callTool` (whose
// signatures carry no attachment refs) reuse the same value.
async function toContext(
  entityId: string | undefined,
  attachmentId: string[] | undefined,
  formSubAgent: boolean,
  webTools: boolean,
): Promise<ToolContextDto> {
  const folderId = parseInt10(entityId, 0) ?? 0;
  const knowledgeRoomIds = getKnowledgeRoomIds();
  const knowledgeRoomId = knowledgeRoomIds[0] ?? 0;
  const webCrawling = webTools && !formSubAgent && (await webCrawlingAvailable(entityId));
  if (attachmentId && attachmentId.length > 0) {
    let resolved: { formId: number; attachmentId: string };
    try {
      resolved = await resolveForm(attachmentId);
    } catch (err) {
      throw formReadFailure(err);
    }
    if (resolved.formId > 0) {
      setResolvedFormId(resolved.formId);
      setResolvedAttachmentId(resolved.attachmentId);
    }
    return {
      folderId,
      formId: resolved.formId,
      attachmentId: resolved.attachmentId,
      formSubAgent,
      knowledgeRoomId,
      knowledgeRoomIds,
      webCrawlingAvailable: webCrawling,
    };
  }
  return {
    folderId,
    formId: getResolvedFormId() ?? 0,
    attachmentId: getResolvedAttachmentId() ?? "",
    formSubAgent,
    knowledgeRoomId,
    knowledgeRoomIds,
    webCrawlingAvailable: webCrawling,
  };
}

// `ToolDescriptor` on the C# side — `{ name, description, parameters }`,
// where `parameters` is the JSON Schema. Falls back to the schema's own
// `description` for older servers that didn't expose the dedicated field.
function parseTool(raw: unknown): TMCPItem | null {
  if (!isObject(raw)) {
    return null;
  }
  const name = getString(raw, "name") ?? getString(raw, "Name");
  if (!name) {
    return null;
  }
  const schema = raw["parameters"] ?? raw["Parameters"];
  const inputSchema = isObject(schema) ? schema : {};
  const description =
    getString(raw, "description") ??
    getString(raw, "Description") ??
    getString(inputSchema, "description") ??
    "";
  return { name, description, inputSchema, enabled: true };
}

/** The failure text of a call whose answer names no result. */
const UNREADABLE_RESULT = "the tool service answered in an unexpected shape";

/** The failure text of a result whose error is not a text. */
const UNDESCRIBED_ERROR = "the tool service reported an error without a description";

// `ToolListResponse` on the C# side — `{ prompt, tools }`. An answer without
// the list is unknown, not "no tools": it throws UpstreamShapeError. One tool
// that cannot be read is dropped.
function parseList(raw: unknown): ToolsList {
  if (!isObject(raw)) {
    throw new UpstreamShapeError("POST tools/list");
  }
  const rawTools = getArray(raw, "tools") ?? getArray(raw, "Tools");
  if (rawTools === undefined) {
    throw new UpstreamShapeError("POST tools/list");
  }
  const tools: TMCPItem[] = [];
  for (const item of rawTools) {
    const tool = parseTool(item);
    if (tool) {
      tools.push(tool);
    }
  }
  const prompt = getString(raw, "prompt") ?? getString(raw, "Prompt") ?? "";
  return { tools, prompt };
}

// Tell the model how to link the file a generate tool created; the C# tool
// descriptions say nothing about links, so without this it improvises one.
function withLinkHints(tools: TMCPItem[]): TMCPItem[] {
  return tools.map((tool) =>
    APPROVAL_TOOL_NAMES.has(tool.name)
      ? { ...tool, description: `${tool.description} ${GENERATED_FILE_LINK_HINT}`.trim() }
      : tool,
  );
}

/**
 * {@link ToolsAdapter} backed by the DocSpace AI integration endpoints
 * (`tools/list` / `tools/call`). Most tools served
 * by this adapter are executed in-engine and the chat resumes automatically
 * with no approval round-trip; the tools in `APPROVAL_TOOL_NAMES` are
 * emitted under a separate serverType so the engine surfaces an approval
 * dialog before running them.
 */
export class HttpToolsAdapter implements ToolsAdapter {
  // Set by the form-analysis sub-agent so C# emits the form-data tools for it only; false for main.
  constructor(
    private readonly formSubAgent = false,
    private readonly webTools = true,
  ) {}

  // `_config.attachmentId` (the engine's whole-thread ref collection) is
  // unused: the controller already resolved the formId into the request
  // context, which this `list` reads back through `toContext`.
  async getTools(
    entityId?: string,
    _config?: { attachmentId: string[] },
  ): Promise<Record<string, TMCPItem[]>> {
    const { tools } = await this.list(entityId);
    if (tools.length === 0) {
      return {};
    }
    // Split into the silent group and the approval-required group so the
    // engine shows an approval dialog only for `APPROVAL_TOOL_NAMES`.
    const silent: TMCPItem[] = [];
    const approval: TMCPItem[] = [];
    // `deferLoading: false` keeps every one of them loaded: carrying a
    // serverType and no `requireApproval`, they look like the tools of an
    // MCP server to the engine, which holds those back behind the
    // provider's tool search once a round has enough tools. These are few, and the
    // prompt the .NET side ships with them names them outright.
    for (const tool of tools) {
      (APPROVAL_TOOL_NAMES.has(tool.name) ? approval : silent).push({
        ...tool,
        deferLoading: false,
      });
    }
    const grouped: Record<string, TMCPItem[]> = {};
    if (silent.length > 0) {
      grouped[SERVER_TYPE] = silent;
    }
    if (approval.length > 0) {
      grouped[DOCSPACE_INTEGRATION_APPROVAL_SERVER_TYPE] = approval;
    }
    return grouped;
  }

  async callTool(
    toolName: string,
    args: Record<string, unknown>,
    entityId?: string,
  ): Promise<unknown> {
    const body = {
      ...(await toContext(
        entityId,
        undefined,
        this.formSubAgent,
        this.webTools && toolName === KNOWLEDGE_WEBSITES_TOOL,
      )),
      calls: [{ id: randomUUID(), name: toolName, arguments: args }],
    };
    // Verbose lifecycle logging: DocSpace integration tools run silently
    // in-engine, so without this a tool that stalls the C# round-trip
    // (up to the upstream timeout, getUpstreamTimeoutMs, 5 min by default) is invisible — the UI just shows a
    // hanging tool card. Log start, elapsed, and the result classification
    // (no-result / failed / ok) so the stall point is pinpointable.
    const started = Date.now();
    logger.info(
      `docspaceTools.callTool name=${toolName} args=[${Object.keys(args).join(
        ",",
      )}] entityId=${entityId ?? "-"} -> ${CALL_PATH}`,
    );
    let raw: unknown;
    try {
      raw = await aiService.post(CALL_PATH, body);
    } catch (err) {
      logger.error(
        `docspaceTools.callTool name=${toolName} threw after ${
          Date.now() - started
        }ms: ${err instanceof Error ? err.message : String(err)}`,
      );
      throw err;
    }
    // `IReadOnlyList<ToolCallResult>` (`{ id, name, result, error }`), one
    // per call. An answer without one is unknown: the model is told the call
    // failed, never that it succeeded with nothing to show.
    const result = Array.isArray(raw) ? raw.find((r) => isObject(r)) : undefined;
    if (!isObject(result)) {
      logger.warn(
        `docspaceTools.callTool name=${toolName} no-result after ${Date.now() - started}ms`,
      );
      return `Tool "${toolName}" failed: ${UNREADABLE_RESULT}`;
    }
    const errorValue = result["error"] ?? result["Error"];
    if (errorValue !== undefined && errorValue !== null) {
      // An error the service did not put into words is still an error.
      const error =
        typeof errorValue === "string" && errorValue !== "" ? errorValue : UNDESCRIBED_ERROR;
      // Contract: stringify failures into the result so the model can
      // react instead of aborting the stream.
      // The text is the AI service's and can quote what the tool was given; the log line keeps
      // its last line, cut (`toolErrorForLog`). The model gets the whole text below.
      logger.warn(
        `docspaceTools.callTool name=${toolName} failed after ${Date.now() - started}ms: ${toolErrorForLog(error)}`,
      );
      return `Tool "${toolName}" failed: ${error}`;
    }
    const rawValue = "result" in result ? result["result"] : result["Result"];
    const value = APPROVAL_TOOL_NAMES.has(toolName) ? withGeneratedFileUrl(rawValue) : rawValue;
    // Contract: a tool result must reach the engine as a string — the
    // same shape MCP tools produce. An object here would be spliced
    // verbatim into the tool message's `content` and break providers
    // that expect text (or text-part arrays).
    const text = typeof value === "string" ? value : JSON.stringify(value ?? null);
    logger.info(
      `docspaceTools.callTool name=${toolName} ok in ${
        Date.now() - started
      }ms (resultLength=${text.length})`,
    );
    return text;
  }

  /**
   * System-prompt fragment that accompanies the tool list. Consumed by
   * the controller to append to the chat's system prompt. `attachmentId`
   * lets the caller (which runs before the engine's own `getTools` call)
   * pass the current message's attachment refs so the fragment reflects
   * the form actually attached to this turn.
   */
  async getPrompt(entityId?: string, attachmentId?: string[]): Promise<string> {
    const { prompt } = await this.list(entityId, attachmentId);
    return prompt;
  }

  // Tools + prompt in one `tools/list` hit, flat (ungrouped) — for the form-analysis sub-agent,
  // which needs both and passes the tools straight to the model (no approval split needed).
  async listToolset(entityId?: string): Promise<{ tools: TMCPItem[]; prompt: string }> {
    return this.list(entityId);
  }

  private async list(entityId: string | undefined, attachmentId?: string[]): Promise<ToolsList> {
    // Runs on every stream (tool list + prompt fragment) before the
    // assistant reply starts; a stalled list here delays the whole chat,
    // so time it and report the tool count.
    const started = Date.now();
    const context = await toContext(entityId, attachmentId, this.formSubAgent, this.webTools);
    logger.info(
      `docspaceTools.list entityId=${entityId ?? "-"} -> ${LIST_PATH} context=${JSON.stringify(context)}`,
    );
    let raw: unknown;
    try {
      raw = await aiService.post(LIST_PATH, context);
    } catch (err) {
      logger.error(
        `docspaceTools.list entityId=${entityId ?? "-"} request failed after ${Date.now() - started}ms: ${err instanceof Error ? err.message : String(err)}`,
      );
      throw err;
    }
    const parsed = parseList(raw);
    // The generate tools only create an empty file; with a document agent
    // configured the model gets `document_agent` instead, which fills it.
    if (getDocumentAgent()) {
      parsed.tools = parsed.tools.filter((tool) => !APPROVAL_TOOL_NAMES.has(tool.name));
    }
    parsed.tools = withLinkHints(parsed.tools);
    const names = parsed.tools.map((t) => t.name).join(", ") || "<none>";
    logger.info(
      `docspaceTools.list entityId=${entityId ?? "-"} -> ${parsed.tools.length} tool(s) in ${Date.now() - started}ms: [${names}]`,
    );
    return parsed;
  }
}

/**
 * The tools prompt for the controller. A failed tools/list call leaves the
 * system prompt unchanged with a warning; a failed read of the round's form
 * rejects with that read's own error, so the round fails instead of running
 * without its form (ts-ai-failure-paths.md §1).
 */
export async function safeGetToolsPrompt(
  adapter: HttpToolsAdapter,
  entityId: string | undefined,
  attachmentId?: string[],
): Promise<string> {
  try {
    return await adapter.getPrompt(entityId, attachmentId);
  } catch (err) {
    if (err instanceof Error && formReadFailures.has(err)) {
      throw err;
    }
    logger.warn(
      `tools/list prompt fetch failed: ${err instanceof Error ? err.message : String(err)}`,
    );
    return "";
  }
}
