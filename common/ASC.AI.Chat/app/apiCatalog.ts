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

import {
  DEFAULT_AI_ROUTES,
  DEFAULT_ASSIGNMENTS_ROUTES,
  DEFAULT_ATTACHMENTS_ROUTES,
  DEFAULT_CONTEXT_ROUTES,
  DEFAULT_PREFERENCES_ROUTES,
  DEFAULT_PROFILES_ROUTES,
  DEFAULT_PROMPTS_ROUTES,
  DEFAULT_THREADS_ROUTES,
  DEFAULT_TOOLS_ROUTES,
  DEFAULT_WEB_SEARCH_ROUTES,
} from "@onlyoffice/ai-chat/core";
import type { RouteSpec } from "@onlyoffice/ai-chat/core";
import type { EngineDoc, CustomRouteDoc } from "./openapi.js";

// Declarative catalog of the service's HTTP surface, decoupled from the
// Express app. `routes.ts` consumes it to register handlers; the build-time
// OpenAPI emitter (`scripts/generate-openapi.ts`) consumes the very same
// data to produce the document — so the two cannot drift. Kept free of app,
// config and controller imports so the emitter stays a pure, offline build
// step (no storage/appsettings needed).

// `save-image` / `save-images-many` are deliberately not served here
// (Bug 83289): the C# backend stores attachments only as references to
// existing DocSpace entries, so a raw base64 draft has nowhere to go and
// these routes could never succeed. The library keeps them for
// local-storage hosts (and the DocSpace widget never calls them — image
// drops go through the host's own `onDropFiles` upload); this service
// unmounts them → 404. Tool-generated images take the dedicated upload
// path in `attachmentsStorage.uploadToolImage` instead.
const {
  saveImage: _saveImage,
  saveImagesMany: _saveImagesMany,
  ...BASE_ATTACHMENTS_ROUTES
} = DEFAULT_ATTACHMENTS_ROUTES;

// NewAi-only long-poll for an attached form's starter questions (the questions
// are no longer inlined in save-files-many). Added to the attachments group so
// it registers via `bindEngine` and documents exactly like the engine's own
// routes — id in the body, like `get`/`save-files-many`.
const ATTACHMENTS_ROUTES: Readonly<Record<string, RouteSpec>> = {
  ...BASE_ATTACHMENTS_ROUTES,
  getSuggestedQuestions: { method: "POST", path: "attachments/suggested-questions" },
};

// Not served: the account of another DocSpace portal, read from an address and with a key the
// caller names. The library asks for it for a profile that points at a bare portal, which hosts
// outside DocSpace have; its widget shows no wallet notice when the call fails.
const { getPortalAccount: _getPortalAccount, ...PROFILES_ROUTES } = DEFAULT_PROFILES_ROUTES;

// `search` and `crawl` call the portal's web-search provider on the portal's key with no model
// round, so they are not served under the prefix, where any member of the portal could reach
// them. The server crawls a page through `POST /internal/web-search/crawl` instead
// (`routes.ts`), which the portal's nginx does not pass from outside.
const { search: _search, crawl: _crawl, ...WEB_SEARCH_ROUTES } = DEFAULT_WEB_SEARCH_ROUTES;

// Engine groups backed by an `@onlyoffice/ai-chat` service. `name` is the
// controller key used in `routes.ts`; `tag`/`description` drive the docs.
export const ENGINE_DOCS: ReadonlyArray<EngineDoc> = [
  {
    name: "ai",
    tag: "AI",
    description: "Chat completions and tool-call approval.",
    routes: DEFAULT_AI_ROUTES,
  },
  {
    name: "assignments",
    tag: "Assignments",
    description: "Profile-to-entity assignment resolution.",
    routes: DEFAULT_ASSIGNMENTS_ROUTES,
  },
  {
    name: "attachments",
    tag: "Attachments",
    description: "Message file and image attachments.",
    routes: ATTACHMENTS_ROUTES,
  },
  {
    name: "context",
    tag: "Context",
    description:
      "Instructions rooms connected to the chat as context with their skills, and the Knowledge rooms the chat may search.",
    routes: DEFAULT_CONTEXT_ROUTES,
  },
  {
    name: "preferences",
    tag: "Preferences",
    description:
      "Chat preferences: the per-entity extended-thinking depth with its deep-mode toggle, and the per-user tool permission mode.",
    routes: DEFAULT_PREFERENCES_ROUTES,
  },
  {
    name: "profiles",
    tag: "Profiles",
    description: "AI provider profiles and model discovery.",
    routes: PROFILES_ROUTES,
  },
  {
    name: "prompts",
    tag: "Prompts",
    description: "Saved prompts and prompt folders.",
    routes: DEFAULT_PROMPTS_ROUTES,
  },
  {
    name: "threads",
    tag: "Threads",
    description: "Chat threads and their messages.",
    routes: DEFAULT_THREADS_ROUTES,
  },
  {
    name: "tools",
    tag: "Tools",
    description: "MCP custom servers and system tool preferences.",
    routes: DEFAULT_TOOLS_ROUTES,
  },
  {
    name: "webSearch",
    tag: "Web search",
    description: "Web-search provider configuration.",
    routes: WEB_SEARCH_ROUTES,
  },
];

// Routes registered explicitly in `routes.ts` that are not backed by an
// engine. Kept in sync by hand with those `router.<verb>(...)` calls.
// `operationId`s are lowerCamelCase and `ai`-scoped so they never clash
// with the .NET AI service's ids (e.g. its own `getProjects`) once merged.
export const CUSTOM_ROUTE_DOCS: ReadonlyArray<CustomRouteDoc> = [
  {
    method: "POST",
    path: "/text-to-docx",
    tag: "Export",
    operationId: "aiExportTextToDocx",
    summary: "Start markdown export",
    hasBody: true,
  },
  {
    method: "POST",
    path: "/meta/generate",
    tag: "Metadata",
    operationId: "aiMetaGenerate",
    summary: "Generate metadata fields",
    hasBody: true,
  },
  {
    method: "POST",
    path: "/meta/fill",
    tag: "Metadata",
    operationId: "aiMetaFill",
    summary: "Fill metadata values",
    hasBody: true,
  },
  {
    method: "POST",
    path: "/skills/generate",
    tag: "Skills",
    operationId: "aiSkillsGenerate",
    summary: "Generate a skill",
    hasBody: true,
  },
  {
    method: "POST",
    path: "/skills/create",
    tag: "Skills",
    operationId: "aiSkillsCreate",
    summary: "Create a skill from the template",
    hasBody: true,
  },
  {
    method: "GET",
    path: "/templates",
    tag: "Templates",
    operationId: "aiTemplatesList",
    summary: "Get the templates",
  },
  {
    method: "POST",
    path: "/templates/install",
    tag: "Templates",
    operationId: "aiTemplatesInstall",
    summary: "Install a template",
    hasBody: true,
  },
  {
    method: "GET",
    path: "/config",
    tag: "Settings",
    operationId: "aiSettingsGet",
    summary: "Get AI settings",
  },
  {
    method: "GET",
    path: "/config/vectorization",
    tag: "Settings",
    operationId: "aiSettingsGetVectorization",
    summary: "Get vectorization settings",
  },
  {
    method: "PUT",
    path: "/config/vectorization",
    tag: "Settings",
    operationId: "aiSettingsSetVectorization",
    summary: "Update vectorization settings",
    hasBody: true,
  },
  {
    method: "GET",
    path: "/config/user",
    tag: "Settings",
    operationId: "aiSettingsGetUser",
    summary: "Get user AI settings",
  },
  {
    method: "PUT",
    path: "/config/user",
    tag: "Settings",
    operationId: "aiSettingsSetUser",
    summary: "Update user AI settings",
    hasBody: true,
  },
  {
    method: "GET",
    path: "/config/tool-mode",
    tag: "Settings",
    operationId: "aiSettingsGetToolMode",
    summary: "Get the tool permission mode",
  },
  {
    method: "PUT",
    path: "/config/tool-mode",
    tag: "Settings",
    operationId: "aiSettingsSetToolMode",
    summary: "Set the tool permission mode",
    hasBody: true,
  },
  {
    method: "GET",
    path: "/document-agent/settings",
    tag: "Settings",
    operationId: "aiSettingsGetDocumentAgent",
    summary: "Get the document agent settings",
  },
  {
    method: "PUT",
    path: "/document-agent/settings",
    tag: "Settings",
    operationId: "aiSettingsSetDocumentAgent",
    summary: "Set the document agent settings",
    hasBody: true,
  },
  {
    method: "GET",
    path: "/plugin-agent",
    tag: "Settings",
    operationId: "aiSettingsGetPluginAgent",
    summary: "Get the availability of the plugin agent",
  },
  {
    method: "POST",
    path: "/vectorization/tasks",
    tag: "Vectorization",
    operationId: "aiVectorizationStartTask",
    summary: "Start a vectorization task",
    hasBody: true,
  },
  {
    method: "GET",
    path: "/byok",
    tag: "BYOK",
    operationId: "aiByokKeysList",
    summary: "List BYOK keys",
  },
  {
    method: "GET",
    path: "/byok/providers",
    tag: "BYOK",
    operationId: "aiByokProviders",
    summary: "List BYOK providers",
  },
  {
    method: "PUT",
    path: "/byok/{id}",
    tag: "BYOK",
    operationId: "aiByokKeysSet",
    summary: "Set a BYOK key",
    pathParams: ["id"],
    hasBody: true,
  },
  {
    method: "DELETE",
    path: "/byok/{id}",
    tag: "BYOK",
    operationId: "aiByokKeysDelete",
    summary: "Delete a BYOK key",
    pathParams: ["id"],
  },
  {
    method: "POST",
    path: "/openai/{profileId}/v1/chat/completions",
    tag: "OpenAI passthrough",
    operationId: "aiOpenaiChatCompletions",
    summary: "OpenAI chat completions passthrough",
    pathParams: ["profileId"],
    hasBody: true,
  },
  {
    method: "POST",
    path: "/openai/{profileId}/v1/images/generations",
    tag: "OpenAI passthrough",
    operationId: "aiOpenaiImagesGenerations",
    summary: "OpenAI image generation passthrough",
    pathParams: ["profileId"],
    hasBody: true,
  },
  {
    method: "POST",
    path: "/openai/{profileId}/v1/images/edits",
    tag: "OpenAI passthrough",
    operationId: "aiOpenaiImagesEdits",
    summary: "OpenAI image editing passthrough",
    pathParams: ["profileId"],
    hasBody: true,
  },
  {
    method: "GET",
    path: "/editor-tools/list",
    tag: "Editor tools",
    operationId: "aiEditorToolsList",
    summary: "List editor tools",
  },
  {
    method: "POST",
    path: "/editor-tools/call",
    tag: "Editor tools",
    operationId: "aiEditorToolsCall",
    summary: "Call an editor tool",
    hasBody: true,
  },
  {
    method: "POST",
    path: "/websearch/v1/search",
    tag: "Web search",
    operationId: "aiWebSearchPassthroughSearch",
    summary: "Web search passthrough",
    hasBody: true,
  },
  {
    method: "POST",
    path: "/websearch/v1/contents",
    tag: "Web search",
    operationId: "aiWebSearchPassthroughContents",
    summary: "Web page contents passthrough",
    hasBody: true,
  },
  {
    method: "POST",
    path: "/ai/queue-messages",
    tag: "AI",
    operationId: "aiQueueMessages",
    summary: "Queue messages for a running reply",
    hasBody: true,
  },
];

// One-line description for every tag used by `CUSTOM_ROUTE_DOCS` that is not
// already described by an engine (`Web search` is, so it is absent here).
// The emitter declares a global `tags` entry for each custom tag; a tag an
// operation uses but the document does not declare is an OpenAPI lint error
// (`operation-tag-defined`), so a new custom tag belongs here as well.
export const CUSTOM_TAG_DOCS: Readonly<Record<string, string>> = {
  BYOK: "The portal's own provider keys that override built-in models.",
  Export: "Markdown → docx export.",
  Metadata:
    "AI-proposed custom metadata fields for files, and AI-filled values of an entry's fields.",
  Skills: "New skills for Instructions rooms: written by AI or created from the template.",
  Settings: "Portal-wide, vectorization and per-user AI settings.",
  Templates: "Shipped templates of agents, skill sets and knowledge bases, and their installation.",
  Vectorization: "Vectorization tasks over portal content.",
  "OpenAI passthrough": "OpenAI-compatible endpoints proxied to a profile's provider.",
  "Editor tools": "DocSpace tool catalog and execution for the editor AI plugin.",
};

// Base path the service is mounted under (the DocSpace nginx route). Shared
// by the router registration and the emitted document's absolute paths.
export const API_PREFIX = "/api/2.0/ai";
