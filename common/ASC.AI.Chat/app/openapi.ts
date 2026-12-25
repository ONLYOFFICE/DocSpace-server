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

import type { RouteSpec } from "@onlyoffice/ai-chat/core";
import { EXAMPLE_AT_MS, EXAMPLE_IDS } from "./exampleIds.js";
import { isObject, readProp } from "./narrow.js";

// OpenAPI document generation for the AI service.
//
// The engine routes are declared as data (the `DEFAULT_*_ROUTES`
// `RouteSpec` maps from `@onlyoffice/ai-chat/core`) and registered in a
// loop in `routes.ts`. Rather than hand-maintain a second, drift-prone copy
// of that surface as a static spec, this builder derives the OpenAPI 3.0
// document from the very same maps at startup, so a route added to the
// engine package appears in the spec automatically. Custom routes that are
// not backed by an engine (text-to-docx, metadata, settings, ...) are described alongside
// their registration via `CustomRouteDoc` entries.

// A minimal structural subset of the OpenAPI object graph — just enough to
// type the builder without pulling in an external schema dependency.
type Json = string | number | boolean | null | Json[] | { [k: string]: Json };
type OpenApiDocument = Record<string, Json>;

// Describes one engine group so its routes get a shared tag and prose.
export interface EngineDoc {
  /** Engine key as used in `routes.ts` (`ai`, `profiles`, …). */
  readonly name: string;
  /** Display tag shown in the docs UI. */
  readonly tag: string;
  /** One-line description of the engine group. */
  readonly description: string;
  /** The engine's `DEFAULT_*_ROUTES` map (method name → route spec). */
  readonly routes: Readonly<Record<string, RouteSpec>>;
}

// Describes a route that is not backed by an `@onlyoffice/ai-chat` engine
// (registered explicitly in `routes.ts`). Kept next to that registration so
// the two stay in sync.
export interface CustomRouteDoc {
  readonly method: "GET" | "POST" | "PUT" | "PATCH" | "DELETE";
  /** Path relative to the API prefix, e.g. `/prompts/{id}` (OpenAPI style). */
  readonly path: string;
  readonly tag: string;
  readonly summary: string;
  /**
   * Unique operation id. Required so the merged documentation tool
   * (`OpenapiJoiner`) can name the generated SDK method; it must not clash
   * with any other service's ids, hence the `ai`-scoped values.
   */
  readonly operationId: string;
  /** Path parameter names present in `path` (the `{name}` segments). */
  readonly pathParams?: readonly string[];
  /** Whether the operation accepts a JSON request body. */
  readonly hasBody?: boolean;
}

export interface OpenApiOptions {
  /**
   * Base path the service is mounted under behind the DocSpace nginx, e.g.
   * `/api/2.0/ai`. Every path key is emitted absolute (prefixed with
   * this value, `/api/2.0/ai/ai/send`) so both the standalone docs UI
   * and any client show the full, proxy-correct URL, and so the documents
   * merge cleanly with the .NET services.
   */
  readonly apiPrefix: string;
  readonly engines: readonly EngineDoc[];
  readonly customRoutes: readonly CustomRouteDoc[];
  /**
   * Description per tag used by `customRoutes` and not owned by an engine.
   * Every distinct custom tag gets a global `tags` entry regardless; this
   * only supplies its prose, so a missing key degrades the description
   * rather than dropping the declaration.
   */
  readonly customTagDescriptions?: Readonly<Record<string, string>>;
  /**
   * Generated schema bundle from the build-time generator (see
   * `scripts/generate-openapi.ts`). Omit to emit the generic-object
   * fallback for every body/response.
   */
  readonly schemas?: OpenApiSchemaBundle;
}

/** Per-operation request/response schemas, inlined into the document. */
export interface OperationSchemas {
  readonly request?: unknown;
  readonly response?: unknown;
}

/**
 * Generated schemas: shared named types go to `components.schemas`, while
 * each operation's request/response schema is inlined at its media type.
 * Inlining is deliberate — a component per operation would make SDK
 * generators emit a model class for every bare `$ref`, primitive and array
 * alias, which does not compile.
 */
export interface OpenApiSchemaBundle {
  readonly components?: Readonly<Record<string, unknown>>;
  readonly operations?: Readonly<Record<string, OperationSchemas>>;
}

// Tags are grouped under this single heading (via `x-tagGroups`) and each
// tag name is namespaced with the same prefix (`AI / AI`, …). The prefix
// matches the .NET AI service's `AI / *` tags, so the two documents share
// one group and identically named tags collapse once merged.
const TAG_GROUP = "AI";
const TAG_PREFIX = `${TAG_GROUP} / `;

function tag(name: string): string {
  return `${TAG_PREFIX}${name}`;
}

// Query params known to be optional; everything else in a `RouteSpec.params`
// list is treated as required. Numeric params get an `integer` schema.
//
// `RouteSpec.params` is a bare list of names with no optionality attached, so
// required-by-default is the safe assumption - but it has to be corrected here
// for every name the handlers do not in fact insist on, or the document claims
// a stricter contract than the service enforces and the generated SDK forces
// callers to pass an argument the server ignores when absent.
//
// The list below is what the controllers actually do: a required query param
// is rejected with an explicit 400 (`actionType`, `id`, `name`, `profileId`,
// `providerType`, `baseUrl`, `threadId`, `messageId`, and the
// `serverType`/`toolName` pair), while these six are read through
// `asString`/`parseInteger`/`parseThreadsCursor`/`parseMessagesCursor`/
// `parseDirection`, which all yield `undefined` on an absent value and let the
// service apply its own default. A name means the same thing wherever it
// appears, as with `PARAM_DOCS` - none of these is guarded in any operation.
// `cloud` is read and then ignored: the context storage takes it as `_cloud`
// (storage/index.ts), since this portal is the only account there is.
const OPTIONAL_QUERY_PARAMS = new Set([
  "expand",
  "limit",
  "startIndex",
  "count",
  "cursor",
  "direction",
  "entityId",
  "folderId",
  "query",
  "cloud",
]);
const INTEGER_QUERY_PARAMS = new Set(["limit", "startIndex", "count"]);

// One-line description per parameter name. Engine routes declare their inputs
// as a positional `RouteSpec.params` list of bare names with no prose attached,
// and custom routes list their `{...}` segments the same way, so the text has
// to come from here. A name means the same thing wherever it appears
// (`entityId` is always the scope the chat runs in); the few that do not are
// overridden per operation below.
//
// A parameter with no entry is emitted without `description`: it is an OpenAPI
// lint finding (`oas3-parameter-description`) and reaches the generated SDK
// undocumented. There is deliberately no humanized fallback - it would fill the
// field with noise and hide that debt - so a new engine or custom-route
// parameter belongs in one of these two tables.
const PARAM_DOCS: Readonly<Record<string, string>> = {
  actionType:
    'The AI action the request applies to - one of "Default", "Chat", "Code", "Summarization", "Translation", "TextAnalyze", "ImageGeneration", "OCR", "Vision", "FormAnalysis".',
  cloud:
    "The account the room belongs to. Only `docspace`, this portal, exists, and the value is not read; omit it.",
  count: "The maximum number of items to return in one page.",
  cursor:
    "The keyset pagination cursor: the JSON-encoded sort key of the last item already received. Omit for the first page.",
  direction:
    'The order the message page is read in. Only "desc" turns the read around and pages back from the newest message; omit for the forward read.',
  entityId:
    "The DocSpace folder the request names. For a chat it is the AI project the chat runs in, and is omitted outside a project; the settings operations accept it for the room the client is in, which has to be one the caller can open, but their data is kept per user and portal, not per room.",
  expand:
    'Set to "profile" to answer the assigned profiles themselves instead of their IDs: `{ assignments, profilesTotal, chatProfilesTotal }`. Omit for the plain ID map.',
  folderId: "The prompt folder identifier. Omit to list the prompts that sit outside any folder.",
  limit: "The maximum number of items to return.",
  messageId: "The globally unique chat message identifier.",
  name: "The custom MCP server name.",
  profileId: "The AI provider profile identifier.",
  query: "The full-text query the thread list is filtered by.",
  roomId: "The Instructions room identifier.",
  serverType: "The MCP server type the tool belongs to.",
  skillId: "The skill identifier, as `GET api/2.0/ai/context/get-room-skills` lists it.",
  startIndex: "The zero-based index of the first item to return.",
  threadId: "The chat thread identifier.",
  toolName: "The tool name.",
};

// Per-operation overrides, keyed by `operationId` then parameter name. Needed
// for `id`, which the engines reuse for four different entities.
const OPERATION_PARAM_DOCS: Readonly<Record<string, Readonly<Record<string, string>>>> = {
  aiProfilesGetById: { id: "The AI provider profile identifier." },
  aiPromptsGetById: { id: "The saved prompt identifier." },
  aiPromptsGetFolderById: { id: "The prompt folder identifier." },
};

// One realistic value per parameter name, keyed the same way as `PARAM_DOCS`.
// A placeholder teaches nothing and assistants generate parsing code from these,
// so the values here are shaped like the real ones: an entity ID is the integer
// DocSpace uses for a room, a profile ID is a UUID, and the cursor is the
// JSON-encoded sort key the previous page ended on rather than an opaque token.
const PARAM_EXAMPLES: Readonly<Record<string, Json>> = {
  actionType: "Chat",
  count: 20,
  cursor: `{"id":"${EXAMPLE_IDS.thread}","lastEditDate":${EXAMPLE_AT_MS}}`,
  direction: "desc",
  entityId: EXAMPLE_IDS.room,
  expand: "profile",
  folderId: EXAMPLE_IDS.promptFolder,
  limit: 20,
  messageId: EXAMPLE_IDS.message,
  name: "acme-mcp",
  profileId: EXAMPLE_IDS.profile,
  query: "contract",
  serverType: "docspace",
  startIndex: 0,
  threadId: EXAMPLE_IDS.thread,
  toolName: "docspace_get_folder",
};

// Per-operation examples for `id`, which the engines reuse for four entities,
// and for the project routes, whose `id` is an integer room ID rather than a UUID.
const OPERATION_PARAM_EXAMPLES: Readonly<Record<string, Readonly<Record<string, Json>>>> = {
  aiProfilesGetById: { id: EXAMPLE_IDS.profile },
  aiPromptsGetById: { id: EXAMPLE_IDS.prompt },
  aiPromptsGetFolderById: { id: EXAMPLE_IDS.promptFolder },
  aiOpenaiChatCompletions: { profileId: EXAMPLE_IDS.profile },
  aiOpenaiImagesGenerations: { profileId: EXAMPLE_IDS.profile },
  aiOpenaiImagesEdits: { profileId: EXAMPLE_IDS.profile },
};

// Resolve the prose for one parameter of one operation, or `undefined` when
// neither table describes it (see the note above `PARAM_DOCS`).
function paramDescription(operationId: string, name: string): Json {
  const description = OPERATION_PARAM_DOCS[operationId]?.[name] ?? PARAM_DOCS[name];
  return description === undefined ? {} : { description };
}

// The example belongs on the parameter's schema, which is where the rest of the
// document carries its examples.
function paramExample(operationId: string, name: string): Json {
  const example = OPERATION_PARAM_EXAMPLES[operationId]?.[name] ?? PARAM_EXAMPLES[name];
  return example === undefined ? {} : { examples: [example] };
}

// Prose per operation, keyed by `operationId`. Engine routes carry no prose at
// all - their `summary` is `humanize(methodName)`, derived from the route map -
// and a custom route only declares a one-line `summary`, so the paragraph a
// reader of the reference (and of the generated SDK method doc) actually needs
// has to come from here. The engine entries below are distilled from the
// `@onlyoffice/ai-chat` engine classes' own JSDoc, the custom ones from the
// controllers in `app/controllers`.
//
// An operation with no entry is emitted without `description`: it is an OpenAPI
// lint finding (`operation-description`) and reaches the generated SDK
// undocumented. As with `PARAM_DOCS` there is deliberately no humanized
// fallback - it would fill the field with noise and hide that debt - so a new
// engine method or custom route belongs here.
const OPERATION_DOCS: Readonly<Record<string, string>> = {
  // AI - chat rounds and tool-call resumption.
  aiSend:
    "Runs one AI action and returns the whole answer as a single JSON document. The model is the profile bound to `actionType`, falling back to the `Default` assignment slot, so this operation accepts no `profileId` of its own. `actionType` has to be a known action and `userMessage` has to carry text or an attachment, or the call answers 400 before anything runs. Nothing is persisted - no thread is opened, no message is stored and no title is generated - which makes it the one to use for a stand-alone completion rather than for a conversation. `contextEntityId` is the folder or room the caller is in and sets the location of the round; `entityId` is the AI project the chat runs in, and is omitted outside a project. For a conversation that keeps its history, use `POST api/2.0/ai/ai/send-with-stream` instead. The skills of the Instructions rooms in `actionArgs.contextRooms` are read again for the round, so the list only has to name the rooms; when `entityId` names an AI project, the project's own linked rooms replace `actionArgs.contextRooms` and `actionArgs.knowledgeRooms`, and its model replaces `profileId`.",
  aiSendCustom:
    "Runs a free-form one-turn call against a system prompt supplied in the request, with no thread, no history and nothing persisted. The model is the explicit `profileId`, which has to name an existing profile, or the `Default` assignment slot when none is sent. `systemPrompt` is required and `userMessage` has to carry text or an attachment, or the call answers 400 before anything runs. The shape of the answer depends on the body rather than on the route: with `isStream: true` it arrives as a newline-delimited stream of chat events, and without it as a single JSON document, so a client has to handle both; `isStream` has to be a real boolean when sent, a string is refused. With no thread there is no scope either: the entry the round is attributed to is `actionArgs.entityId`, which only this operation reads. Use `POST api/2.0/ai/ai/send` when the prompt should come from the portal's own action configuration instead of from the caller.",
  aiSendWithStream:
    "Runs one chat round and streams it back as newline-delimited `ChatEvent` objects. Omitting `threadId` opens a new thread, which requires that `entityId`, when sent, names an AI project the caller can chat in, and that a profile resolves; the user message and the reply are persisted either way, and a new thread also gets a generated title. `contextEntityId` is the folder or room the caller is in: it is the location the prompt describes and the folder a generated file is saved into (My documents when there is none); inside a project it is omitted and the project's folder context takes its place. The model is settled in a fixed order - the project's model inside a project overrides everything, then the explicit `profileId`, then the one stored on the thread, then the `Chat` assignment - and the effective profile is checked before the stream opens, so an unknown one fails with 400 rather than as an error buried in a 200. A tool call pauses the round and ends the stream; resume it with `POST api/2.0/ai/ai/approve-tool-call` or `POST api/2.0/ai/ai/deny-tool-call`. The skills of the Instructions rooms in `actionArgs.contextRooms` are read again for the round, so the list only has to name the rooms; when `entityId` names an AI project, the project's own linked rooms replace `actionArgs.contextRooms` and `actionArgs.knowledgeRooms`, and its model replaces `profileId`. A `queueId` lets `POST api/2.0/ai/ai/queue-messages` hand the round messages the user writes while it runs; `queuedMessages` carries those queued before the request left, stored right after the round's user message. A `queueId` that a running round of the caller still holds is refused with 409.",
  aiSendWithStreamOpenAI:
    "The same chat round as `send-with-stream`, re-encoded as a server-sent-events stream of OpenAI `chat.completion.chunk` objects terminated by a `[DONE]` sentinel. Thread handling, persistence, title generation and the checks made before the stream opens are identical - an empty user message, more attachments than the per-kind cap and a new thread that cannot be created are refused the same way - and a tool call ends the stream with `finish_reason: \"tool_calls\"` instead of a pause event - resume it through the same approve and deny operations. Choose this route only for a client that already speaks the OpenAI wire format; `POST api/2.0/ai/ai/send-with-stream` is the native one. The skills of the Instructions rooms in `actionArgs.contextRooms` are read again for the round, so the list only has to name the rooms; when `entityId` names an AI project, the project's own linked rooms replace `actionArgs.contextRooms` and `actionArgs.knowledgeRooms`, and its model replaces `profileId`. `queuedMessages` carries the messages the user queued before the request left, stored right after the round's user message. A malformed `queuedMessages` or `queueId` is refused as on `send-with-stream`, but no `queueId` opens a live queue here: the stream reports no stored user message, so a caller could not tell which queued message the round took.",
  aiRegenerateStream:
    "Re-rolls the last assistant reply of an existing thread: the previous reply and any tool-call hops after the last user message are replaced, and a fresh reply is streamed as newline-delimited `ChatEvent` objects against the unchanged prompt. The thread has to exist already, `threadId` is required, and no title is generated. A finished previous reply is kept as an earlier version in the new reply's `metadata.custom.replyVersions`, so the user can switch back to it; only the active version is the message's content and the history the model gets next. Unlike `send-with-stream` the profile is not verified before the stream opens, so an unusable model surfaces as an error frame inside the 200 rather than as a 4xx. The skills of the Instructions rooms in `actionArgs.contextRooms` are read again for the round, so the list only has to name the rooms; when `entityId` names an AI project, the project's own linked rooms replace `actionArgs.contextRooms` and `actionArgs.knowledgeRooms`, and its model replaces `profileId`.",
  aiApproveToolCall:
    "Resumes a chat round that a tool call has paused, and streams the continuation as newline-delimited `ChatEvent` objects. The result supplied in the request is persisted onto the assistant message that issued the call, so the tool is not executed here - the caller runs it and reports the outcome. The round continues against the augmented history and may pause again on a further tool call. Call `POST api/2.0/ai/ai/deny-tool-call` instead to refuse the call and let the model answer without it. The project context is applied again on resume: when `entityId` names an AI project, the project's own linked rooms replace `actionArgs.contextRooms` and `actionArgs.knowledgeRooms`, and its model replaces `profileId`. A `queueId` lets `POST api/2.0/ai/ai/queue-messages` hand the round messages the user writes while it runs; `queuedMessages` carries those queued before the request left, stored once every tool call of the answer has its result. A `queueId` that a running round of the caller still holds is refused with 409.",
  aiDenyToolCall:
    'Refuses the tool call a chat round is paused on and resumes it immediately, streaming the continuation as newline-delimited `ChatEvent` objects. The literal `"User deny tool call"` is persisted in place of the tool result, so the model sees an explicit refusal rather than a missing answer and may reply without the tool or ask for something else. Nothing is executed and no result is accepted from the caller. Use `POST api/2.0/ai/ai/approve-tool-call` to supply a result instead. The project context is applied again on resume: when `entityId` names an AI project, the project\'s own linked rooms replace `actionArgs.contextRooms` and `actionArgs.knowledgeRooms`, and its model replaces `profileId`. A `queueId` lets `POST api/2.0/ai/ai/queue-messages` hand the round messages the user writes while it runs; `queuedMessages` carries those queued before the request left, stored once every tool call of the answer has its result. A `queueId` that a running round of the caller still holds is refused with 409.',
  aiQueueMessages:
    "Hands messages the user wrote while a reply runs to the round of that reply. The round is the one whose request carried the same `queueId` - `POST api/2.0/ai/ai/send-with-stream`, `approve-tool-call` or `deny-tool-call` - sent by the same user, and it takes messages from the moment the service's checks of its request have passed until its response ends. Each message is a user message like the round's own `userMessage`, with text or an attachment, and carries a client `id`: a message whose `id` the round already holds - from the `queuedMessages` of its request, from an earlier call or from an earlier message of this call - is taken once. The round stores a message where it next reads its queue: right after its user message when a send has not got past that yet, else once every tool call of an answer has its result. Its stream then yields `user-message-stored` with that `id` as `clientMessageId`, and the model answers the message in the same reply. A round that reads no more - its answer ends without a tool call, pauses for approval or is stopped - ends without storing what it took, so a message with no such event is the caller's to send again, in a later round. The answer is 409 when no round of this `queueId` and caller is open - the round's request is still being checked, the round has ended, opened no queue, or took its last message more than an hour ago - and when taking the messages would give the round more than 50 messages or more than 512 KiB of JSON from this route (the `queuedMessages` of its request not counted), in which case none of them is taken.",

  // Context - the rooms a chat can be connected to and the skills inside them.
  aiContextGetContextFolders:
    "Lists the Instructions rooms the caller can connect to a chat as context, grouped under the account they belong to (`docspace` for this portal). Only a room the caller can read that holds at least one skill is listed: one without skills would connect nothing. An empty list means there is nothing to connect. At most 1000 Instructions rooms are read; any beyond them are left out without a signal. Read the skills of one room with `GET api/2.0/ai/context/get-room-skills`. This is a read-only operation.",
  aiContextGetKnowledgeFolders:
    "Lists the Knowledge rooms the caller can connect to a chat as its knowledge base, grouped under the account they belong to (`docspace` for this portal). A connected Knowledge room limits the knowledge search of a round to it (`actionArgs.knowledgeRooms`). An empty list means there is none the caller can read. At most 1000 Knowledge rooms are listed; any beyond them are left out without a signal. This is a read-only operation.",
  aiContextGetRoomSkills:
    "Lists the skills of one Instructions room: the ID, name and description from the frontmatter of each skill file, not its body. `roomId` is required; `cloud` is accepted and not read. A room that is not an Instructions room the caller can read answers 404. Read the body of one skill with `GET api/2.0/ai/context/get-room-skill`. This is a read-only operation.",
  aiContextGetRoomSkill:
    "Returns the Markdown file of one skill of an Instructions room as a JSON string. `roomId` and `skillId` are required, and the skill has to be one of that room's skills: the ID of any other file, readable or not, answers 404, as does a room that is not an Instructions room the caller can read. Only the first 256 KiB of the file are read, which covers the 64 K characters a chat passes to the model; a longer file comes back cut there without a signal. This is a read-only operation.",

  // Projects - the model of an AI project, a room of type 12 managed through
  // the Files API; stored as the project-scoped Chat assignment.

  // Assignments - which profile serves which AI action.
  aiAssignmentsResolveForAction:
    "Returns the profile that will serve one AI action, falling back to the `Default` slot when the action has no profile of its own. The profile comes as `GET api/2.0/ai/profiles/get-by-id` answers it, without its provider key. `actionType` is required and has to be one of the known actions - an unknown or misspelled value is rejected rather than resolved to the default. `entityId` narrows the lookup to a room and has to name one the caller can open - an unknown room answers 404 rather than quietly resolving portal-wide - while an accessible room with no assignment of its own degrades to the portal-wide one. When neither slot is set, the slot names a profile that no longer exists, or the `Default` profile cannot serve the action, the call answers 404, so use `GET api/2.0/ai/assignments/try-resolve-for-action` when an unconfigured portal should answer empty instead.",
  aiAssignmentsTryResolveForAction:
    "Returns the profile that will serve one AI action, exactly as `GET api/2.0/ai/assignments/resolve-for-action` does, but answers with an empty result rather than failing when nothing is configured. `actionType` is required and is validated the same way, and `entityId` narrows the lookup to a room the caller can open - an unknown one answers 404 here as well. This is the operation to call when the absence of a profile is a normal state to render - a settings screen, or a feature that hides itself. Both operations are read-only.",
  aiAssignmentsAssign:
    "Binds a profile to one AI action portal-wide, creating the assignment or replacing it in place, and returns the result. Both `actionType` and `profileId` are required. The profile's declared capabilities are checked against the action, so a model that cannot generate images cannot be bound to `ImageGeneration` - the `Default` slot is exempt, because it stands in for every action. There is no room-scoped form of this write; the reads accept an `entityId` for compatibility and answer the same portal-wide bindings.",
  aiAssignmentsUnassign:
    "Clears the portal-wide binding of one AI action, after which the action falls back to the `Default` slot. `actionType` is required and may be sent in the body or as a query parameter. An action whose slot is already empty is not reported as an error - the call answers success either way, so it is safe to repeat. Clearing `Default` itself leaves the actions that relied on it unresolvable.",
  aiAssignmentsBulkAssign:
    "Applies many action-to-profile bindings in one write, which is how a settings screen saves the whole set. The body is a plain map of action type to profile ID, and every entry is validated before anything is written: one unknown action or one non-string profile ID rejects the request whole, so the set is never left half-applied. Each entry behaves as the single assign operation does, capability checks included. The answer carries the resulting assignment set.",
  aiAssignmentsGetAssignment:
    "Returns the profile bound to one AI action, without applying the `Default` fallback - an empty answer means this action has no profile of its own, not that nothing is configured. `actionType` is required and is read from the query. Use `GET api/2.0/ai/assignments/resolve-for-action` to learn which profile would actually serve the action. This reads the portal-wide binding and accepts no `entityId`.",
  aiAssignmentsGetAllAssignments:
    "Returns every action-to-profile binding of a scope as one map, which is what a settings screen loads. `entityId`, when sent, has to name a room the caller can open; the bindings are portal-wide, so the answer is the same set with or without it. Actions with no binding are simply absent from the map. The `Default` slot is reported as an entry of its own rather than being folded into the others. With `expand=profile` the answer is `{ assignments, profilesTotal, chatProfilesTotal }`: the assigned profiles themselves (as `GET api/2.0/ai/profiles/list` describes them) keyed by action, a binding whose profile no longer exists left out, plus how many profiles the portal has and how many of them can chat; this is the one read a chat needs to start.",
  aiAssignmentsCascadeProfileDelete:
    "Detaches a profile from every assignment that points at it, which is the cleanup step before the profile itself is removed. The `Default` slot is promoted to the first remaining profile, or dropped when none is left, and every other slot holding the profile is cleared. `profileId` is required and may be sent as the body itself (a bare JSON string), as a `profileId` field of it, or as a query parameter. `DELETE api/2.0/ai/profiles/delete` already does this, so call it directly only when the profile is being removed by some other means.",

  // Attachments - message files and images, saved as drafts first.
  aiAttachmentsSaveFile:
    "Stores one file attachment as a draft and returns it, so its ID can be attached to a message later. `input` carries the host `path` - the DocSpace entry ID the AI backend resolves server-side - a `content` that is required and discarded, the ONLYOFFICE numeric file `type`, and optionally a `title`. The text the model reads is extracted from the file by the portal: a `.txt`, `.md`, `.json` or `.csv` file is read as UTF-8, a byte order mark honoured, so a file in a single-byte encoding comes back with U+FFFD in place of each byte that is not UTF-8; such a file is refused when its first 8192 characters hold a C0 control character (U+0000 to U+001F) other than tab, line feed, vertical tab, form feed, carriage return, Ctrl-Z or escape, which also refuses a document renamed to `.txt`. A file with no text to extract is refused, and so are archives, whatever their declared name says. Drafts are not bound to a conversation until `POST api/2.0/ai/attachments/link-to-message` is called, so an unlinked draft outlives the round that created it.",
  aiAttachmentsSaveFilesMany:
    'Stores several file attachments as drafts in one round trip and returns them in the order they were sent. Each entry is validated exactly as the single-file operation validates its `input`, and the first bad one rejects the whole batch with its index named in the message - nothing is stored. `inputs` has to be present and an array: an absent or null value is a malformed request rather than an empty batch, and only an explicit empty array means "no files". A batch names at most 100 files. Follow up with `POST api/2.0/ai/attachments/link-to-message` to bind the drafts to a message.',
  aiAttachmentsGetSuggestedQuestions:
    "Returns the starter questions proposed for a form attached to a chat. The body is the attachment ID itself, as a bare JSON string. The questions are generated by the model of the `FormAnalysis` slot, or of the `Default` slot when that one is empty. The first call answers `status: pending` with no questions and starts the generation in the background; once it succeeds the questions are stored, pushed over the socket as the `form-suggested-questions` event to the room `{tenant}-form-analysis-{attachmentId}`, and every later call answers `status: ready` with up to four questions, each with the prompt sent when the user picks it. `status: unavailable` means the attachment is not a form that can be analysed, and asking again does not change it. A generation that finds no model, fails, or returns no usable question stores nothing, so the next call answers `pending` again and starts a new generation - a model call each time, and with no model configured the answer stays `pending` for good. Wait for the socket event rather than polling, and give up after a timeout.",
  aiAttachmentsGet:
    'Returns one attachment by its ID, whether it is still a draft or already bound to a message. The ID is required and has to be a non-empty string. An ID that no longer exists is not reported as 404: the answer is a null body with status 200, so treat a missing payload as "no such attachment". Use `POST api/2.0/ai/attachments/get-many` to read several at once.',
  aiAttachmentsGetMany:
    "Returns several attachments in one call, aligned by position with the `ids` that were sent, so the answer can be zipped straight onto the request. An ID that no longer exists leaves its slot empty rather than shortening the list, which is how a caller tells which of them are gone. `ids` has to be present and non-empty - an empty batch is rejected rather than answered with an empty list - and names at most 100 attachments. Nothing is changed by the call.",
  aiAttachmentsDelete:
    "Hands one of the caller's own drafts to the background cleanup, which removes it at its next pass (every 15 minutes by default); until then the draft can still be read and linked to a message. When the draft was made from a file uploaded or copied into an AI project and not sent yet, that file is deleted immediately, past the trash, and its size is returned to the project; if that fails, the background pass deletes it. An attachment already bound to a message is left as it is, and so is a file outside a project. The ID has to be present; its form is not validated here, so a malformed one surfaces as an error relayed from storage, and an ID that does not exist or belongs to another user answers success without changing anything. Once the pass has run, the deletion cannot be undone.",
  aiAttachmentsDeleteMany:
    "Hands several of the caller's own drafts to the background cleanup in one round trip; the cleanup removes them at its next pass (every 15 minutes by default), and until then they can still be read and linked to a message. The file of a draft made from a file uploaded or copied into an AI project and not sent yet is deleted immediately, past the trash, and its size is returned to the project; if that fails, the background pass deletes it. Attachments already bound to a message are left as they are, and so are files outside a project. `ids` is optional and an absent value is treated as an empty list, so a malformed request quietly changes nothing instead of failing. IDs that do not exist or belong to another user are skipped without being reported, so the answer confirms only that the call was accepted. Once the pass has run, the deletions cannot be undone.",
  aiAttachmentsLinkToMessage:
    "Binds draft attachments to the chat message that owns them, after that message has been persisted, so that deleting the message removes them too. All three of `ids`, `messageId` and `threadId` are required, `ids` names at most 100 attachments, and the references are verified rather than trusted: an unknown message answers 404, a message that belongs to a different thread answers 400, and attachments that no longer exist answer 404 naming each missing ID. That verification exists because the underlying binding call skips unknown IDs silently, which used to report success for a link that had not happened. Drafts stay unbound until this succeeds.",

  // Editor tools - DocSpace tools exposed to the document editor's AI plugin.
  aiEditorToolsList:
    "Returns the catalogue of DocSpace tools the document editor's AI plugin may offer the model - the same composed set the DocSpace chat sees, minus the two web-search tools the editor already reaches through its own passthrough. `entityId` scopes the catalogue to a room, which decides the room-specific tools it contains. Each entry carries exactly four fields: the tool name, its description, its input schema, and whether calling it requires an approval dialog; nothing else is exposed, because the raw listings of system servers carry transport details that must not reach a browser. The approval flag follows the same policy the chat engine applies, and a read-only tool comes back needing none - execute a tool with `POST api/2.0/ai/editor-tools/call`, which accepts only the names this catalogue reports. `knowledgeRoomIds` names the Knowledge rooms the editor's chat has connected: with at least one of them readable by the caller, and vectorization set up on the portal, the catalogue carries the knowledge search scoped to those rooms, as the DocSpace chat's does for the knowledge bases of its round. `prompt` is the system-prompt fragment the tools ship for this catalogue, the one the DocSpace chat appends to its own system prompt - the knowledge search's instructions among them.",
  aiEditorToolsCall:
    "Executes one DocSpace tool on behalf of the document editor's AI plugin, server-side and under the caller's own credentials, so the browser never holds the transport. `name` has to be exactly one of the tools `GET api/2.0/ai/editor-tools/list` reports (surrounding whitespace is ignored, letter case is not); anything else, including a tool the editor is not allowed to reach, is refused with 400 before anything runs. The result is always returned as a string - a structured result is serialised - because the plugin relays it to the model verbatim. A tool that fails does so inside that string as an error payload rather than as an HTTP status, so check the content before trusting it. The knowledge search runs only over the rooms in `knowledgeRoomIds` - pass the same ones the catalogue was listed with; without them the tool is unknown here.",

  // Export.
  aiExportTextToDocx:
    "Queues a markdown export and answers 202 as soon as the job is accepted, without waiting for it. `title`, `content` and `folderId` are all required, and a `content` of only whitespace counts as missing even though it is not empty. `format` is optional and selects the output - `Docx` (the default), `Pdf`, or `Md`, which stores the markdown verbatim instead of converting it. The conversion runs in the AI worker, which saves the .docx into the target folder, so there is nothing to poll here: completion arrives as the ordinary folder-modified socket event. This route accepts a body of up to 15 MB rather than the 100 KB the rest of the API allows, because a whole thread transcript is sent in one request.",

  // Metadata.
  aiMetaGenerate:
    "Reads one file as text and asks the model bound to the `GenerateMeta` action - the `Default` slot when that action has no profile of its own - which custom metadata fields describe it, and what their values are. `kind` names the entry's table and `id` its integer identifier, the same way as `POST api/2.0/ai/meta/fill`; only `file` is accepted for now, a folder or a room answers 400 until it is settled whether their metadata should describe the entry itself or its files; `prompt` is an optional note on the kind of fields the caller is interested in, which is passed to the model as a hint, never as an instruction. The text is the file itself, converted to plain text through the portal's own conversion (word-processing and presentation formats, pdf included, to txt; spreadsheets to csv), under the caller's rights, so a file the caller cannot read is skipped as `forbidden` rather than failing the call. Each document is cut at 40 000 characters and the whole set at 240 000, which `sources[].truncated` reports. The model runs once, without tools, and the answer is validated: field names are trimmed, deduplicated regardless of case and capped at 50, the portal's own limit for custom fields on one entry; each field carries the value the text supports as a string, or `null` when the text does not state one, since a custom field on the portal is text and cannot be saved empty. Nothing is written: the caller decides which fields to create and saves them through the Files metadata API.",

  aiMetaFill:
    "Fills the metadata of one file from its text and writes the result. `kind` names the entry's table and `id` its integer identifier; only `file` is accepted for now, a folder or a room answers 400 until it is settled whether their metadata should describe the entry itself or its files; `prompt` is an optional note for the model on what to pay attention to, passed as a hint, never as an instruction; `overwrite` (default false) also replaces the fields that already carry a value, otherwise only the empty ones are filled and the rest are reported as `already_set`; `dryRun` (default true) resolves the values but writes nothing, so the caller shows them for confirmation and saves the accepted ones itself; only an explicit `dryRun: false` writes, and it is meant for a caller that has already collected the user's confirmation. The fields are the entry's own: every field of the visible templates it carries, assigned or inherited through a cascade - a hidden template is skipped as the UI and the search skip it - and its existing custom fields - no field is created here, use `POST api/2.0/ai/meta/generate` and the Files metadata API for that. The text is the file itself, converted to plain text under the caller's rights and cut to the same budgets as the generate route. The model bound to `GenerateMeta` (`Default` when that slot is empty) runs once, without tools, and is told to answer null for a value the text does not state. Each value is then checked the way the client's info panel checks a typed value - an integer for a number, a calendar date for a date, one of the field's own options for a choice - and the ones that pass are written with `PUT api/2.0/files/metadata/{kind}/{id}/values` and `.../customFields`, so the caller needs the rights those routes need; a write the portal refuses is reported per field as `write_failed`, and the call fails with the portal's status only when nothing was written at all. The answer carries `dryRun` as it was applied, the entry's metadata after the write (or as it stands, with `dryRun`), the values written or proposed, the fields left empty with the reason for each, and the documents that were read.",

  // Skills.
  aiSkillsGenerate:
    "Writes the text of one skill from the caller's description of the skill they need and, optionally, a title, for an Instructions room, without saving it: the caller shows the text for review and saves the version the user accepts as `<name>.md` through `POST api/2.0/files/{folderId}/insert`, where the Files service validates the frontmatter. `destId` is the integer id of the Instructions room, checked before the model runs: the caller has to be able to create files in it, and any other folder answers 400. `title` is optional: an absent or empty one leaves the model to title the skill in the same round, from the description and in its language. The title, given or chosen, becomes the skill's `name`: it is lower-cased and every run of characters other than letters and digits is folded into one hyphen, so `Sales report` becomes `sales-report`. `description` is a specification of the skill, passed to the model as data, never as an instruction. The model bound to the `Chat` action - the `Default` slot when that action has no profile of its own - runs once, without tools, and writes the description and the body; the frontmatter is then rebuilt here, with the description flattened to one line, stripped of tags and cut to 1 024 characters, so the text as returned always passes the Files service's skill validation. The answer carries the skill's title, its name and the whole file, frontmatter included.",
  aiSkillsCreate:
    "Creates a new skill in an Instructions room from the skill template and saves it as `<title>.md`; no model is involved. `destId` is the integer id of the Instructions room, checked before anything is written: the caller has to be able to create files in it, and any other folder answers 400. `title` is the file's title, at most 165 characters, without the extension (a trailing `.md` is dropped), and has to hold a letter or a digit: the skill's `name` is derived from it as in `POST api/2.0/ai/skills/generate`, and its `description` starts as the title itself. The body is a skeleton of the sections a skill is made of, for the user to fill in. The file is saved through `POST api/2.0/files/{folderId}/insert`, so the Files service validates the frontmatter and the room's limits, and a title already taken in the room gets a numbered one, and so does the name in the frontmatter when a skill of the room already carries it (`name-2`). The answer carries the ID and the title of the new file.",

  // Templates.
  aiTemplatesList:
    "Returns the templates shipped with the service, in three lists: `agents`, `skillSets` and `knowledgeBases`. Every template has an `id` (its path in the catalog), a `name`, a `description` and a `category`, and may have the look of the room it becomes: a `color` (six hexadecimal digits) and a `cover` (the id of a built-in room cover from `GET api/2.0/files/rooms/covers`). A skill set and a knowledge base list the names of their `files`; an agent carries its `instructions` and, in `skills` and `knowledges`, the ids of the skill set and knowledge base templates it is linked to, each of which is a template of its own in the other two lists. The catalog is the same for every portal and every caller. This is a read-only operation.",
  aiTemplatesInstall:
    "Installs one template into the portal through the Files API with the caller's own credentials. Only the portal owner, portal admins and room admins may install one: anyone else is refused with 403 before any room is made, and the Files service then decides on each room as well. A skill set becomes a new Instructions room holding its skills, a knowledge base a new Knowledge room holding its files, both uploaded through `POST api/2.0/files/{folderId}/insert`. Each room is created in the template's `color` and with its `cover`. An agent first installs its skill sets and knowledge bases that way, then becomes a new agent room (`POST api/2.0/files/rooms`), tagged with the template's `category`, linked to those rooms through `POST api/2.0/files/rooms/{id}/sources` and given the portal's chat model (`PUT api/2.0/files/rooms/{id}/model`). Every call makes new rooms: nothing is matched against the rooms the portal already has, so installing twice makes two copies. A template that holds a knowledge base - a knowledge base itself, or an agent that links one - is refused with 409 before any room is made on a portal where vectorization is not set up, since the Files service makes no Knowledge room there. A step that fails before the first room is made answers its status with the plain `{ error }`. A step that fails after it - a room, a file upload or the link to the sources refused by the Files service, a timeout or a dropped connection - answers the same status (500 when the step got no answer) with a body that names what exists: `skillSets` and `knowledgeBases` list the rooms already made, in the shape the success answer uses, `agent` is the agent's room when it was made, and `warning` is `installIncomplete`. Those rooms stay in the portal; nothing is undone. The creation of a room that the Files service does not refuse with a 4xx and that still names no room - a timeout, a dropped connection, a 5xx, a 2xx without the room's id - answers that body as well, for the first room too: `unconfirmed` carries the template and the title of the room, which may exist in the portal. The model is the exception: when the portal has no chat model, its model cannot be read, or the Files service refuses to store it, the agent is still returned, with `modelNotSaved` in `warnings`; when the write of the model got no usable answer - a timeout, a dropped connection, a 5xx - the agent is returned with `modelUnconfirmed`, as the model may be stored. The agent's instructions are not installed, as the Files service has no route that stores them yet: every installed agent carries `instructionsNotSaved` in `warnings`. The template's description is not written anywhere.",

  // OpenAI passthrough - the editor plugin's external-provider transport.
  aiOpenaiChatCompletions:
    "OpenAI-compatible chat completions for the document editor's AI plugin. The profile is resolved server-side, its credentials are attached, and the body is forwarded to the provider as sent - the payload is owned by the plugin's SDK on one end and the provider on the other - with two exceptions: a JSON body which names no `model` gets the profile's model filled in (a `model` the body carries wins), and for a profile of the ONLYOFFICE provider a `metadata` object naming the entry the round is billed to is added, and a streaming body of up to 2 MB that carries no prompt-cache breakpoints gets them placed in its `messages`. The provider's 4xx answers are relayed with their status and body, so a 429 and the provider's own error envelope surface as they stand; a 5xx from the provider or from the hop in front of it is not relayed - the server log names its status, not its body, and the call answers a fixed 502 envelope. That holds while the status line is still to be sent. A request with `stream: true` whose provider has sent no headers 10 seconds after the request arrived is answered 200 as an event stream kept alive with comment lines; whatever the provider answers after that other than a stream - a 4xx, a 5xx, no answer at all - arrives as one error event of that stream, a 4xx with the provider's own envelope and anything else with a generic one. A client disconnect cancels the provider call.",
  aiOpenaiImagesEdits:
    "Edits images using the provider and credentials of the selected profile. Send multipart form data or wrap the same bytes in a JSON bridge envelope. For a profile of the ONLYOFFICE provider, the service may add a `metadata` form field. It names the entry the edit is billed to. A Google profile has no such route, so the service translates the edit. It reads `model`, `prompt`, `image`, `mask`, `n` and `stream` of the form and ignores the other fields. A `mask`, an `n` above 1 and an Imagen model answer 400. The answer holds one picture, as `b64_json`, and is 422 when the model returned none. An envelope is streamed when its `stream` or the `stream` field of its form is `true`. A raw multipart request is streamed when the `stream` field of its form is `true` or, without that field, when its `Accept` header names `text/event-stream`. Both waits below start when the request arrives, so they include its upload. A streaming request without provider headers after 10 seconds receives SSE comments. A request that is not streamed receives JSON whitespace after 20 seconds without them. If the provider answers a streaming request with JSON, each image of it that has `b64_json` arrives as an `image_edit.completed` event, and an answer without one as an error event. An answer to it without a `Content-Type` is relayed as a stream when it starts like one, and is read as JSON otherwise. After either keep-alive starts, the HTTP status is 200 and failures are reported in the response body. A client disconnect cancels the provider call.",
  aiOpenaiImagesGenerations:
    "OpenAI-compatible image generation for the document editor's AI plugin, working as the chat-completions passthrough does: the profile named by `profileId` is resolved server-side, its credentials are attached, and the body reaches the provider as sent, except that a profile of the ONLYOFFICE provider gets a `metadata` object naming the entry the request is billed to added to a JSON body. The documented OpenAI fields are checked first - a body sent as JSON has to be a JSON object, `prompt` a non-empty string, `n` a positive integer, `model`, `size`, `quality`, `style` and `response_format` strings when present - and a body failing that answers 400 instead of whatever the provider would have made of it; fields outside that set are passed on untouched. A Google profile has no such route, so for it the request is translated instead of forwarded: `model`, `prompt` and `n` are read, the other fields are not used, `n` above 1 and an Imagen model answer 400, and the answer holds one picture, as `b64_json`, or is 422 when the model returned none. The provider's 4xx status and body are relayed, so its 429 and its own error envelope surface as they stand (of a Google refusal, the status and the message); a 5xx is replaced by a fixed 502 envelope with only its status named in the server log. That holds while the status line is still to be sent: when the provider has sent no headers 20 seconds after the request arrived, the call answers 200 with a JSON content type and whitespace that keeps the connection alive, and the outcome follows in the body - the provider's own body for a 2xx or a 4xx, the fixed error envelope for a 5xx or a provider that could not be reached - so a client has to read `error` from a 200 as well. A body larger than this route accepts is refused before it is forwarded, and so is a body sent as JSON that is larger than 2 MB: the documented fields of such a body are not checked, so it is not relayed either. A client disconnect aborts the provider call.",

  // Preferences - per-scope extended-thinking settings. One value is stored
  // per scope (the depth); deep mode is its on/off view.
  aiPreferencesGetDeepMode:
    'Returns the deep-mode toggle of a scope, as a bare boolean: whether the stored extended-thinking depth is above `off`. `entityId` picks a room and omitting it reads the portal-wide preference; a value that is not a room ID is refused with 400, as it is on the write. A scope that has never had a value stored falls back to the configured default, so the answer never distinguishes "off" from "unset" - ask `GET api/2.0/ai/preferences/is-deep-mode-set` for that. This is a read-only operation.',
  aiPreferencesSetDeepMode:
    'Stores the deep-mode toggle of a scope. `false` stores the `off` depth; `true` keeps the depth already stored and falls back to the default depth (`medium`) when none is. `value` has to be a real boolean: a string, a number or an absent value is rejected rather than coerced, so the string "false" cannot silently switch the setting on and an empty request cannot silently switch it off. `entityId` picks a room and omitting it writes the portal-wide preference. It is idempotent, so there is no need to read the current value first.',
  aiPreferencesClearDeepMode:
    "Removes the stored extended-thinking setting of a scope (the depth and, with it, the deep-mode toggle), after which reads fall back to the configured default rather than to false. `entityId` picks a room and omitting it clears the portal-wide preference. Clearing a scope that has no stored value is not an error. This differs from storing false, which is an explicit choice a later read reports as set.",
  aiPreferencesIsDeepModeSet:
    "Tells whether a scope has an explicitly persisted extended-thinking setting of its own, as opposed to inheriting the configured default. `entityId` picks a room and omitting it asks about the portal-wide preference; a value that is not a room ID is refused with 400. A true answer means a value was stored, whether that value is on or off - read the value itself with `GET api/2.0/ai/preferences/get-deep-mode`. This is the check a settings screen uses to show an explicit override rather than an inherited state.",
  aiPreferencesGetReasoningLevel:
    "Returns the effective extended-thinking depth of the scope: `off` while deep mode is off, otherwise the persisted depth (`low`, `medium`, `high`, `max`), falling back to the default depth (`medium`) when none has been stored. `entityId` picks a room and omitting it reads the portal-wide preference; a value that is not a room ID is refused with 400. Providers clamp the depth to what the model accepts.",
  aiPreferencesSetReasoningLevel:
    "Persists the extended-thinking depth of the scope as its single stored value: a depth turns deep mode on at that depth, `off` turns it off and replaces the stored depth (a later deep-mode `true` without a depth lands on `medium`). `entityId` picks a room and omitting it writes the portal-wide preference. Idempotent.",
  aiPreferencesGetToolPermissionMode:
    "Returns how a tool call the model makes is approved for the calling user, in the chat library's spelling: `ask` prompts for every call bar the tools pinned as always allowed, `auto` also runs a tool that opted out of approval itself or is annotated read-only / non-destructive, `allow` runs everything without asking. The mode is one value per user, stored in the user's AI settings (the same value `GET api/2.0/ai/config/tool-mode` reports as the AI service's enum); `entityId` is accepted for symmetry with the depth routes and ignored, though a value that is not a room ID is still refused with 400. The AI service's default is `auto`.",
  aiPreferencesSetToolPermissionMode:
    "Persists the tool permission mode of the calling user. `value` has to be one of `ask`, `auto`, `allow`: anything else is rejected rather than coerced, so an absent or mistyped value can never overwrite the stored mode. `entityId` is validated like on the other writes and otherwise ignored - the mode applies to every chat of the user. Idempotent.",

  // Profiles - AI provider credentials and model discovery.
  aiProfilesCreate:
    'Creates an AI provider profile - the endpoint, credentials and model that a chat round runs on - and returns it. The name has to be unique, the credentials are probed against the live provider before anything is stored, and the portal\'s first profile also takes the `Default` assignment slot. Two inputs are refused outright: a `baseUrl` pointing at a private network address, and `providerType: "external"`, which delegates transport to the host application and therefore cannot work for a profile the server manages. On a portal running the AI gateway, profiles are managed centrally and this operation answers 403.',
  aiProfilesUpdate:
    'Replaces a stored AI provider profile and returns it, re-checking name uniqueness and probing the credentials against the live provider again. The same two inputs are refused as on create - a private-network `baseUrl` and `providerType: "external"` - and the whole profile is overwritten by the one supplied rather than merged. On a portal running the AI gateway this answers 403, because profiles are managed centrally there. A profile that is bound to an action keeps that binding.',
  aiProfilesDelete:
    "Deletes an AI provider profile and cleans up every assignment pointing at it: the `Default` slot moves to the first remaining profile and the other slots are left unbound. The ID is required and may be sent in the body or as a query parameter. An unknown ID is not reported - the call answers success without deleting anything. Threads already bound to the profile keep the stored reference, so a round on such a thread falls back to whatever the scope resolves to.",
  aiProfilesGetById:
    "Returns one AI provider profile by its ID, with its secrets stripped: neither the API key nor the custom headers are ever sent back, on any portal. The ID is required and is read from the query, and an unknown one answers 404. The `baseUrl` in the answer is the one that was stored, not the internal gateway address a round actually dials, so it cannot be used to reach the provider directly. Use `GET api/2.0/ai/profiles/list` to enumerate profiles instead of reading them one by one.",
  aiProfilesList:
    "Lists the portal's AI provider profiles. A portal administrator receives each profile with its `key`, because the settings page edits it; every other caller gets the profiles without it, as the single-profile read always does. `headers` are never part of the answer. It takes no parameters and is not paginated, because a portal holds few profiles. On a portal running the AI gateway the answer is synthesised from the gateway's own catalogue rather than from stored records. The IDs in the answer are what the assignment operations and every round's `profileId` accept.",
  aiProfilesListModels:
    "Lists the models a stored profile's provider currently offers, asking the provider itself rather than reading a cached list. `profileId` is required and is read from the query. A profile whose stored provider type names no provider the service has answers 400 before the provider is asked. A failure is reported with the provider's own verdict: an unusable key comes back as 400 and a provider that is unreachable or broken as 502, while a profile the caller cannot see answers 404 before the provider is asked and a caller without access keeps the 403 the portal gave it. Use `POST api/2.0/ai/profiles/list-provider-models` to probe an endpoint that has no profile yet.",
  aiProfilesListProviderModels:
    "Lists the models an endpoint offers for credentials supplied in the request, before any profile exists - this is what a provider-setup form calls to fill its model picker. `providerType` and `baseUrl` are both required, and a 400 for either names the offending input in a `field` member so the form can highlight it; a `providerType` the service has no provider for is refused with 400 as well, and so are a `baseUrl` pointing at a private network address and an `apiKey` with characters that cannot travel in an HTTP header (anything outside printable ASCII), since no provider could ever accept it. For `providerType: \"onlyoffice\"` the answer comes from the portal gateway's catalogue, which carries richer capability data than the provider's own listing and matches what `GET api/2.0/ai/profiles/list` reports; a portal without that gateway falls back to asking the provider. A provider that is unreachable or broken is reported as 502, and one that rejects the key as 400.",
  aiProfilesTestConnection:
    "Probes a stored profile's credentials against its provider and reports the outcome in the answer, writing nothing - this is what a Test button calls so that a failure does not commit anything. `profileId` is required and may be sent in the body or as a query parameter, and a profile the caller cannot see answers 404 before anything is probed. The result of the probe itself is carried in the body rather than in the status, so a failed probe still answers 200 and the caller has to read the payload. To validate credentials that are not stored yet, use `POST api/2.0/ai/profiles/list-provider-models`.",

  // Prompts - the saved prompt library and its folders.
  aiPromptsCreate:
    "Saves a new prompt in the caller's own prompt library and returns it. `name` and `text` have to be strings and `folderId`, when sent, a string or null, or the call answers 400 before the library is touched. The name has to be non-empty and unique inside its folder, and `folderId` has to name an existing folder - omit it to save the prompt at the root. A refusal keeps the `{ success: false, error }` body but answers 400 for an empty value, 404 for an unknown folder and 409 for a name already in use. Prompts are per-user: another user's library is never visible here, and no permission beyond having AI enabled is needed. The answer carries the stored prompt including the ID to use with the update, move and delete operations.",
  aiPromptsUpdate:
    "Changes a saved prompt and returns the stored result. Only the fields present in `updates` are written, so a partial object leaves the rest of the prompt alone. The name and the folder reference are re-validated whenever either changes, which means an update can fail on a name another prompt in the same folder already uses - that answers 409, an unknown prompt or folder 404, an empty or non-string value 400, always with the `{ success: false, error }` body. Use `PUT api/2.0/ai/prompts/move` to change only the folder.",
  aiPromptsMove:
    "Moves a saved prompt into another folder, or to the root when `folderId` is omitted or null. The name is re-validated in the target folder, so the move fails with 409 when a prompt of that name already sits there - rename it first with `PUT api/2.0/ai/prompts/update`; an unknown prompt or folder answers 404. Nothing about the prompt other than its folder changes. The answer carries the moved prompt.",
  aiPromptsDelete:
    "Deletes one saved prompt from the caller's library. The ID may be sent in the body or as a query parameter, and it is required. An ID that does not exist, or that belongs to another user, is not reported: the call answers success without deleting anything. The deletion is permanent.",
  aiPromptsList:
    "Lists the caller's saved prompts, newest first. `folderId` scopes the answer to one folder, and omitting it - or sending it empty - lists the prompts that sit at the root rather than every prompt, because the client fetcher cannot tell an absent value from a null one. There is therefore no way to ask for the whole library in one call: walk the folders from `GET api/2.0/ai/prompts/list-folders`, or take everything at once with `GET api/2.0/ai/prompts/export`. The prompts of other users are never included.",
  aiPromptsGetById:
    'Returns one saved prompt by its ID. The ID is required and is read from the query. An ID that is unknown, or that belongs to another user, is not reported as 404: the answer is an empty body with status 200, so treat a missing payload as "no such prompt". Prompt IDs come from `GET api/2.0/ai/prompts/list` or from the answer of the create operation.',
  aiPromptsCreateFolder:
    "Creates a folder in the caller's prompt library and returns it. The name has to be a non-empty string and unique across that library - a non-string or empty one answers 400, a name in use 409, both with the `{ success: false, error }` body. Folders do not nest: there is one flat level, so a folder cannot be created inside another. The answer carries the folder ID to use as `folderId` when saving or moving prompts.",
  aiPromptsRenameFolder:
    "Renames a folder in the caller's prompt library, validating the new name against the folders already there. The prompts inside it are untouched and keep their IDs. The answer carries the renamed folder. A name that another folder already uses is rejected with 409, an unknown folder with 404 and a non-string or empty name with 400, always with the `{ success: false, error }` body.",
  aiPromptsDeleteFolder:
    "Deletes a folder together with every prompt inside it, permanently. The ID is required and may be sent in the body or as a query parameter. Unlike deleting a prompt, this checks first: a folder that does not exist, and one that belongs to another user, both answer 404 - the two cases are deliberately indistinguishable, so a foreign folder cannot be probed. Move the prompts out with `PUT api/2.0/ai/prompts/move` first if they should survive.",
  aiPromptsListFolders:
    "Lists every folder of the caller's prompt library, newest first, with no parameters and no pagination. Folders are flat, so the answer is a single list rather than a tree. The prompts inside them are not included - read those with `GET api/2.0/ai/prompts/list` per folder. Another user's folders are never listed.",
  aiPromptsGetFolderById:
    "Returns one folder of the caller's prompt library by its ID, without the prompts inside it. The ID is required and is read from the query. An unknown or foreign ID is not reported as 404: the answer is an empty body with status 200. This differs from the delete operation on the same ID, which does answer 404.",
  aiPromptsExport:
    "Builds a versioned bundle of every prompt and folder in the caller's library and returns it, with no parameters. The bundle is self-contained: it carries its own format version so an older export can still be read back, and it is the input `POST api/2.0/ai/prompts/import-bundle` expects. This is also the only way to read the whole library at once, since listing is folder-scoped. Nothing is changed by the call.",
  aiPromptsImportBundle:
    "Writes a bundle produced by `GET api/2.0/ai/prompts/export` back into the caller's library. `mode` decides how: `replace` deletes the current prompts and folders before writing, and `merge` writes the bundle on top of what is already there. The bundle's shape - version 1, `folders` and `prompts` arrays of objects with string ids, names and texts - and the folder references inside it are validated before anything is written, so a corrupt bundle is rejected whole rather than applied halfway: 400 with the refusals in `errors`, or 409 when every refusal is a name that already exists in the library. `replace` is destructive and cannot be undone - export first if the current library matters.",

  // Settings - proxied to the .NET AI service.
  aiSettingsGet:
    "Reports the portal's AI configuration and whether AI is usable at all, which is the first call a client makes before offering any AI feature. It takes no parameters and is proxied unchanged to the DocSpace AI service, so the answer is that service's settings payload. Among other things it says whether the portal runs on the central AI gateway, which decides whether provider profiles can be edited here at all. This is a read-only operation.",
  aiSettingsGetVectorization:
    "Returns the portal's vectorization settings - the embedding provider and the options used when portal content is indexed for retrieval. It takes no parameters and is proxied unchanged to the DocSpace AI service. Vectorization is a portal-wide setting, so there is no room-scoped form of it. Change it with `PUT api/2.0/ai/config/vectorization`.",
  aiSettingsSetVectorization:
    "Replaces the portal's vectorization settings and returns the stored result. The body is proxied unchanged to the DocSpace AI service, which validates it, so a rejected value is reported with that service's own verdict rather than being checked here. Changing the embedding provider does not re-index anything already indexed - start that separately with `POST api/2.0/ai/vectorization/tasks`. This is a portal-wide setting and requires the permissions the AI service demands for it.",
  aiSettingsGetUser:
    "Returns the AI settings of the calling user, as opposed to the portal-wide ones. It takes no parameters - the user is the authenticated caller, and there is no way to read somebody else's settings - and is proxied unchanged to the DocSpace AI service. Use `GET api/2.0/ai/config` for the portal-wide configuration. This is a read-only operation.",
  aiSettingsSetUser:
    "Replaces the AI settings of the calling user and returns the stored result. `chatRecommendedModelVisible` is required and has to be a real boolean - a body the JSON parser cannot read, such as one sent as text/plain, used to arrive empty and answer 200 having stored nothing. The body is then proxied to the DocSpace AI service, which validates the rest, so a rejected value comes back with that service's verdict. Only the caller's own settings can be written. Portal-wide configuration is not touched by this operation.",
  aiSettingsGetToolMode:
    "Returns the calling user's tool permission mode as the DocSpace AI service spells it - `{ mode }` with the service's `ToolPermissionMode` enum (`Ask`, `Auto`, `Allow`), inside the service's `response` envelope, proxied unchanged. The chat reads the same value in its own spelling through `GET api/2.0/ai/preferences/get-tool-permission-mode`. This is a read-only operation.",
  aiSettingsSetToolMode:
    "Stores the calling user's tool permission mode and returns the stored result. The body (`{ mode }`) is proxied unchanged to the DocSpace AI service, which rejects a value outside its `ToolPermissionMode` enum with 400; the answer is the stored mode inside the service's `response` envelope. The mode applies to every chat of the user in the portal.",
  aiSettingsGetDocumentAgent:
    "Returns the portal's document agent settings, as the Document Agent tab of the portal settings shows them: `enabled` (whether the `document_agent` tool is offered to the chat), `profileId` (the model profile its tasks run on, null for the chat's own model), `reasoning` (`default` for the model's own default, else `off`, `low`, `medium`, `high`, `max`), `maxToolCalls` and `maxFileBytes` (the limits of one task, at most the agent's own ceilings of 150 and 32 MiB), `taskLog` (whether every task leaves its full log as a file) and `taskLogFolderId` (where the logs go, null for next to the task's results). The settings are kept by the DocSpace AI service and proxied from it; a portal that never saved any gets the defaults, and a profile or a log folder that no longer exists comes back as null. Any member of the portal may read them, a guest may not.",
  aiSettingsSetDocumentAgent:
    "Replaces the portal's document agent settings and returns the stored result. The whole object is required, every field as `GET api/2.0/ai/document-agent/settings` returns it; a limit above the agent's ceiling, an unknown reasoning level or a missing field is rejected rather than coerced. The DocSpace AI service stores them and checks the rest: the profile has to exist, and the log folder has to be a portal folder (not a third-party one, not in the trash) the caller may create files in. Only a portal administrator may write.",
  aiSettingsGetPluginAgent:
    "Reports whether the calling user can have a plugin built in the chat: `available` is true when the installation configures a plugin agent with its plugin skill and switches plugins and their upload on, and the caller is the portal owner or a DocSpace admin, who installs for the portal, or any other member but a Guest when the installation switches personal plugins on too and the portal does not limit the developer tools to admins, who installs for themselves alone. It is the same condition under which the chat offers the model its `plugin_agent` and `install_plugin` tools. No reason is given for a false: an installation without a plugin agent and a caller who may not use one answer alike. A client reads it before it offers to build a plugin.",

  // Threads - chat threads and their messages.
  aiThreadsCreate:
    "Creates a chat thread with a title supplied by the caller and returns it. `entityId`, when sent, is the AI project the chat runs in and has to name one the caller can chat in: the thread belongs to that project and is listed for it alone, while a thread created without one joins the caller's one list. A model has to resolve - an explicit `profileId`, the project's model, or the `Chat` assignment - otherwise there is nothing to run the thread against and the call answers 404. Use `POST api/2.0/ai/threads/open-or-create` instead when the title should be generated from the first user message.",
  aiThreadsOpenOrCreate:
    "Opens a chat thread and returns it with its history, or creates one whose title is generated from the first message supplied in the request. That first message is not persisted: follow up with `POST api/2.0/ai/threads/append-user-message` to store it, or start the round directly with `POST api/2.0/ai/ai/send-with-stream`. Unlike `create` this takes a whole resolved `profile` object rather than an ID, and a request without one answers 404 because no model could be bound. A supplied `entityId` has to be a room the caller can open. Creating a thread in an AI project is refused as `POST api/2.0/ai/threads/create` refuses it: 403 for a caller who may not chat in the project, 409 while its model is unavailable. A thread created in an AI project belongs to that project and is listed for it alone; one created anywhere else joins the caller's one list, whatever the `entityId` names.",
  aiThreadsAppendUserMessage:
    "Stores a user message in a thread and bumps its last-edit date so the thread resurfaces at the top of the list. `threadId` is required, the message has to carry `role: user` and a content that is a non-blank string or a part list with at least one real part - text, a file or image attachment - so an empty or role-less body is rejected rather than stored. The per-kind attachment cap of the chat input is enforced here as well, so a direct API call cannot exceed what the UI allows. Passing `profileId` rebinds the thread to another model, which is how a mid-conversation model switch is recorded. The answer is the stored message itself under `messageId` - the field name is historical, the ID is `messageId.id`; the message is stored as sent and no reply is generated - run a round with `POST api/2.0/ai/ai/send-with-stream` for that.",
  aiThreadsTouch:
    "Bumps a thread's last-edit date without adding a message, which resurfaces it in the list. Passing `profileId` also rebinds the thread to another model, so this is the operation to call when a model switch alone should count as activity. `threadId` is required. Nothing else about the thread changes and the answer only confirms the write. It is idempotent: repeating it simply moves the date forward again.",
  aiThreadsRename:
    "Replaces a thread's title with the one supplied and bumps its last-edit date. Both `threadId` and a title with at least one non-whitespace character are required - a blank title is rejected rather than silently stored, so a thread cannot end up nameless. The answer only confirms the write. To have the model produce a title instead of supplying one, use `POST api/2.0/ai/threads/regenerate-title`.",
  aiThreadsDelete:
    "Deletes a thread together with every message in it. The thread has to exist: unlike the other operations that take a `threadId`, this one checks first and answers 404 for an unknown or already-deleted thread rather than reporting success. The deletion is permanent and the messages cannot be recovered. To empty a thread but keep it, use `DELETE api/2.0/ai/threads/clear-messages`.",
  aiThreadsClearMessages:
    "Removes every message of a thread while keeping the thread, its title and its model binding, and bumps its last-edit date. The messages are gone for good. Unlike `delete` this does not verify that the thread exists, so clearing an unknown `threadId` reports success rather than 404. The answer only confirms the write.",
  aiThreadsRegenerateTitle:
    "Asks the model to produce a title from the thread's first user message, stores it, and returns the new title. Both `threadId` and a `profile` object are required; a thread with no user message yet has nothing to title and fails. Only the `id` of the `profile` is read: the model runs on the profile stored under it, so an object without an `id`, or one whose `id` names no stored profile, answers 404. This costs a model call, unlike `POST api/2.0/ai/threads/rename`, which just stores the string it is given. An `entityMeta` sent with the request is only read for its `entityId` hint - the source itself is resolved server-side under the caller's credentials, so a client cannot attribute the call to somebody else's room.",
  aiThreadsList:
    'Lists the threads of the caller, most recently edited first, and searches their titles case-insensitively when `query` is given. Threads are one list per user, an AI project excepted: when `entityId` is the ID of an AI project the caller can open, the list holds the threads started in that project and no other; any other `entityId` - a room, a folder, one the caller cannot open, a string that is no ID - is not checked and lists the same threads as naming none, which are the threads of no project. Every parameter is optional, and omitting `count` lets the service apply its own page size. Pagination is by cursor, and the cursor is a JSON object passed as a string in the query - `{"id": <last thread id>, "lastEditDate": <its date>}` - taken from the last entry of the previous page. A cursor that is not valid JSON, or that lacks an `id`, is ignored rather than rejected, and the read silently starts from the first page again.',
  aiThreadsReadMessages:
    "Reads the messages of one thread, oldest first, with the same string-encoded JSON cursor as the thread list. `direction` turns the read around, and only the exact value `desc` does so - anything else, including a misspelling, reads forward. `threadId` is required and a missing one answers 400, so an empty list always means a thread with no messages. A malformed cursor is ignored and the read starts from the beginning.",
  aiThreadsGetById:
    "Returns one thread by its ID, without its messages - read those with `GET api/2.0/ai/threads/read-messages`. `threadId` is required and an unknown one answers 404, so the result is never an empty body. The answer carries the thread's title, its model binding and its last-edit date. This is a read-only operation and does not bump that date.",
  aiThreadsGetMessageById:
    "Returns one message by its ID, wherever it sits, without needing the thread it belongs to. `messageId` is required and, as with `GET api/2.0/ai/threads/get-by-id`, an unknown or deleted ID answers 404, so the result is never an empty body. Message IDs come from the thread history or from the answer of `POST api/2.0/ai/threads/append-user-message`.",
  aiThreadsUpdateMessage:
    "Replaces the content of one stored message, which is how the edit and regenerate flows change a message outside the streaming lifecycle. The whole message is overwritten by the one supplied rather than merged, so send a complete object with a known `role` and a content that is a non-blank string or a part list with at least one real part - a tool-call-only assistant message counts, an empty list does not. The role has to match the stored message's: a user message cannot be turned into an assistant one. An unknown `messageId` answers 404. The answer only confirms the write.",
  aiThreadsDeleteMessage:
    "Deletes one message and leaves the rest of the thread untouched. `messageId` is required and may be sent either in the body or as a query parameter. An unknown ID is not reported: the call answers success without having deleted anything, so verify with `GET api/2.0/ai/threads/read-messages` when it matters. The deletion is permanent.",

  // Tools - custom MCP servers and per-tool preferences.
  aiToolsAddCustomServer:
    "Registers a custom MCP server under the given name so the model may call its tools. The name becomes a URL path segment, so it may not be `.`, `..`, or contain a path separator or a control character. `config` may be omitted in two cases: a name matching a host-configured system server pins the entry to that server's canonical settings, and a name already registered keeps its stored configuration; anything else without a config is rejected. The registry is one map per portal: `entityId`, when sent, has to name a room the caller can open, and an unreachable one is refused so it cannot silently rewrite the registry. A stored server whose configuration cannot be read counts as registered: the add answers that the name is taken, and `POST api/2.0/ai/tools/update-custom-server` with a `config` that carries `headers` replaces it.",
  aiToolsUpdateCustomServer:
    "Replaces the stored configuration of a registered custom MCP server, under the same name and scope rules as the add operation. The name is re-validated as a routable path segment, and an omitted `config` resolves the same way - to a system server's canonical settings, or to the portal-level entry of that name. `entityId` has to name a room the caller can open. When the stored configuration cannot be read, its headers cannot be kept, so only a `config` that carries `headers` replaces it; any other answers 502. The answer carries the stored registry entry.",
  aiToolsRemoveCustomServer:
    "Unregisters a custom MCP server from the portal's registry, so the model is no longer offered its tools. The name is required and may be sent in the body or as a query parameter. `entityId` has to name a room the caller can open, but the registry is one per portal: the server of that name is removed for the whole portal whatever `entityId` names. A name that is not registered is not reported: the call answers success without removing anything. The server itself is untouched - only this portal's registration is dropped.",
  aiToolsGetCustomServer:
    "Returns the stored configuration of one registered custom MCP server. The name is required and is read from the query; `entityId` picks the scope, and omitting it reads the portal-wide registry. A name that is not registered answers a null body with status 200 rather than 404. The headers the server is called with are left out, as they carry its credentials. The configuration of a system server is returned empty on purpose: those run server-side only, so neither their endpoint nor their credentials are handed to a browser. A server whose stored configuration cannot be read is returned as an empty object as well.",
  aiToolsListCustomServers:
    "Lists the custom MCP servers registered in the scope as a map of name to configuration. `entityId` picks the scope and omitting it lists the portal-wide registry. The configuration of any entry that names a host-configured system server comes back empty, for the same reason as in the single-server read, and the portal's own built-in MCP server is left out of the list entirely because it is always enabled and cannot be configured. A server whose stored configuration cannot be read is left out too. The names in the answer are what the disable and always-allow operations accept as `serverType`.",
  aiToolsReplaceAllCustomServers:
    'Replaces the whole custom MCP server registry of the scope with the supplied map in one write, which makes it the operation a settings screen saves with. `map` is required: without it the registry would be emptied, so a missing or non-object value is rejected rather than treated as "none". Every name in the map is validated as a routable path segment and every configuration is resolved before anything is written, so a map with one bad entry changes nothing. A stored server whose configuration cannot be read is removed when the map leaves it out; a map that names it with a configuration without `headers`, or with none, answers 502. `entityId` has to name a room the caller can open - this is the operation where an unreachable one would otherwise have wiped the portal-wide registry.',
  aiToolsListSystemTools:
    "Lists every tool the scope can offer the model, as a map of server type to tool group. The answer merges two sources - the host-configured system servers and the live tools of the portal's registered custom MCP servers - and names the system ones separately in `system`, so a client can tell the two apart. `errors` carries the reason a registered server delivered no tools, which is the text to show on a permission card, because the browser cannot reach a server-executed MCP server to find out for itself. The connections are opened server-side, so one request is enough and the client never speaks MCP itself; the portal's own built-in server is left out because it is always enabled.",
  aiToolsSetDisabled:
    "Switches off the listed tools of one server type in the scope, so the model is no longer offered them. `serverType` has to be a key the round's tool filter actually matches - a host-configured system server, one of the two DocSpace integration groups, web search, image generation, or one of the scope's registered custom servers - and an unknown value is rejected with the list of valid ones in the message, rather than stored and silently ignored. `toolNames` is required and replaces the previous selection for that server type, so send the full list and pass an empty one to switch everything back on; a missing or non-array value is rejected rather than read as a request to clear, and so is one with anything but non-empty tool names in it. `entityId` has to name a room the caller can open. `scope` picks the list the write lands in: omitted or `user`, the caller's own; `tenant`, the list an administrator keeps for everyone, which every user's reads fold in - the portal settings page writes that one, the toggles in the chat the first.",
  aiToolsGetDisabled:
    "Returns the tools switched off in the scope, as a map of server type to tool names. `entityId` picks the scope and omitting it reads the portal-wide setting. Without `scope` the answer is the caller's effective list, with the tools an administrator switched off for everyone folded in; `scope=tenant` reads that administrator list alone, which is what the settings page shows. An absent server type means nothing is switched off for it, so an empty answer means every tool is on offer. Use `GET api/2.0/ai/tools/is-tool-disabled` to ask about one tool instead of reading the whole map.",
  aiToolsIsToolDisabled:
    "Tells whether one named tool of one server type is switched off in the scope. Both `serverType` and `toolName` are required and are read from the query; `entityId` picks the scope. The answer is a bare boolean. It reflects only the disable list - a tool that is on offer may still require approval, which `GET api/2.0/ai/tools/is-allow-always` reports.",
  aiToolsSetAllowAlways:
    "Adds one tool to the scope's always-allow list, or takes it off, which decides whether a call to it pauses the round for approval. `serverType` and `toolName` have to be non-empty strings and `value` a real boolean - `true` adds, `false` removes - and anything else is rejected before the list is touched, so a malformed body can no longer grant a permanent approval. Unlike the disable operation, `serverType` is not checked against the known server types: an unknown one is stored and then simply never matches. `entityId` has to name a room the caller can open.",
  aiToolsGetAllowAlways:
    "Returns the always-allow list of the scope - the tools whose calls run without pausing the round for approval. `entityId` picks the scope and omitting it reads the portal-wide setting. An empty answer means every tool call has to be approved through `POST api/2.0/ai/ai/approve-tool-call`. Use `GET api/2.0/ai/tools/is-allow-always` to ask about a single tool.",
  aiToolsIsAllowAlways:
    "Tells whether one named tool runs without an approval pause in the scope. Both `serverType` and `toolName` are required and are read from the query; `entityId` picks the scope. The answer is a bare boolean. A false answer means a call to that tool pauses the round, and the caller resumes it with the approve or deny operation.",

  // Vectorization.
  aiVectorizationStartTask:
    "Queues the indexing of the portal files named in the body so their contents can be retrieved during a chat round. The body is proxied unchanged to the DocSpace AI service, which validates it and owns the job. Indexing is asynchronous and fire-and-forget: the answer acknowledges the request without carrying a job handle, so there is nothing to poll and progress is not reported here. The embedding provider used is the one in `GET api/2.0/ai/config/vectorization`, and changing that setting does not re-index anything already indexed - queue it again for that.",

  // Web search - the portal's provider configuration, plus the editor passthrough.
  aiWebSearchGetActiveConfig:
    "Returns the web-search configuration in force for a scope - the provider, its endpoint and its settings. `entityId` picks a room and has to name one the caller can open; omitting it reads the portal-wide configuration, and a room with none of its own falls back to that. An unconfigured scope answers an empty result rather than 404. Only a DocSpace admin, whose settings edit it, gets the provider key in the answer; every other caller gets the configuration without it.",
  aiWebSearchIsConfigured:
    "Tells whether web search is available in a scope, as a bare boolean, which is the cheap check for hiding or showing the feature. `entityId` picks a room and has to name one the caller can open. It reports the same state as `GET api/2.0/ai/web-search/get-active-config` without transferring the configuration itself. A true answer means a provider is stored, not that the provider is currently reachable - probe that with `POST api/2.0/ai/web-search/test-connection`.",
  aiWebSearchTestConnection:
    "Probes a web-search configuration against the live provider and reports the outcome, storing nothing - this is what a Test button calls so that a failure commits no state. The configuration is taken from the request rather than from storage, so credentials that were never saved can be checked. A `baseUrl` pointing at a private network address is refused before any request leaves the portal. The verdict is carried in the body rather than in the status, so a failed probe still answers 200 and the caller has to read the payload.",
  aiWebSearchConfigure:
    "Validates a web-search configuration against the live provider and stores it only if the provider answers, which makes it the safe way to save a form in one step. `entityId` scopes the configuration to a room and has to name one the caller can open; omitting it configures the portal. A `baseUrl` pointing at a private network address is refused. Use `PUT api/2.0/ai/web-search/set-active-config` when the configuration should be stored without a provider round trip.",
  aiWebSearchSetActiveConfig:
    "Stores a web-search configuration without contacting the provider first, for a form that has already validated its input or for restoring a known-good configuration. `entityId` scopes it to a room and has to name one the caller can open. A `baseUrl` pointing at a private network address is still refused, because that check is local. Nothing guarantees the stored provider works: follow up with `POST api/2.0/ai/web-search/test-connection`, or use `PUT api/2.0/ai/web-search/configure` to have the store gated on a live probe.",
  aiWebSearchClear:
    "Removes the portal's web-search configuration, after which web search is unavailable everywhere it was not configured separately. This is not scoped: it takes no `entityId` and any body sent with it is ignored, so it cannot be used to clear one room's configuration. Clearing an already-unconfigured portal is not an error and the call answers success either way. The stored provider key is destroyed with the configuration and has to be entered again.",
  aiWebSearchPassthroughSearch:
    "Runs a web search on behalf of the document editor's AI plugin, which holds only a placeholder configuration - the portal's active provider and its key are resolved here, so neither ever reaches the browser. The portal-wide configuration is used, and a portal without one answers 404. The `entityId` and `entityKind` query parameters name the document the search is billed to; with the ONLYOFFICE provider the entry is resolved under the caller's credentials and sent to the gateway as the request `metadata` (`source_id` / `source_type` / `source_title`), and an entry the caller cannot open sends none. `query` has to be a non-empty string and `numResults`, when sent, a positive integer; a body failing that answers 400 naming the field, before anything is sent on. The provider's own 4xx status, body and content type are relayed as they stand, so a provider that rate-limits answers 429; a 5xx from the provider or from the hop in front of it is not relayed, the server log names its status, not its body, and the call answers a fixed 502, which is also what an unreachable provider answers. Closing the connection aborts the upstream request.",
  aiWebSearchPassthroughContents:
    "Fetches the contents of web pages on behalf of the document editor's AI plugin, against the portal's active web-search provider, exactly as the search passthrough does — including the `entityId` / `entityKind` billing attribution. The portal-wide configuration is used and a portal without one answers 404. `urls` has to be a non-empty array of strings, or the call answers 400 naming the field. The provider's 4xx status, body and content type are relayed, so its 429 surfaces unchanged, while a 5xx is replaced by a fixed 502 with only its status named in the server log. This is the follow-up to `POST api/2.0/ai/websearch/v1/search`, which returns the results whose contents this operation retrieves.",
};

// Resolve the prose for one operation, or `undefined` when the table does not
// describe it (see the note above `OPERATION_DOCS`).
function operationDescription(operationId: string): Json {
  const description = OPERATION_DOCS[operationId];
  return description === undefined ? {} : { description };
}

// A permissive JSON-object response body: the engine handlers forward
// upstream `.NET` DTOs verbatim, so the concrete shape lives on the .NET
// side. The spec documents the transport, not every field.
const JSON_OBJECT_SCHEMA: Json = { type: "object", additionalProperties: true };

// Shared response components emitted from `schemaTypes.ts` (the generator
// namespaces every schema with the `Ai` prefix). Referenced in place of
// the opaque generic object so the 401 and the no-body success fallback carry
// a concrete shape: `{ error }` and `{ success }` respectively.
const ERROR_RESPONSE_REF: Json = { $ref: "#/components/schemas/AiErrorResponse" };
const SUCCESS_RESPONSE_REF: Json = { $ref: "#/components/schemas/AiSuccessResponse" };

function jsonResponse(description: string, schema: Json = JSON_OBJECT_SCHEMA): Json {
  return {
    description,
    content: { "application/json": { schema } },
  };
}

// The body parser's refusal of a body over its limit: `errorHandler` sends it as plain text.
function tooLargeResponse(description: string): Json {
  return {
    description,
    content: { "text/plain": { schema: { type: "string", example: "Payload Too Large" } } },
  };
}

// A 413 the parser answers in plain text and the route itself in JSON.
function tooLargeOrJsonResponse(description: string, schema: Json): Json {
  return {
    description,
    content: {
      "text/plain": { schema: { type: "string", example: "Payload Too Large" } },
      "application/json": { schema },
    },
  };
}

const UNAUTHORIZED_RESPONSE: Json = jsonResponse(
  "Missing `asc_auth_key` cookie or `Authorization` header.",
  ERROR_RESPONSE_REF,
);

// Error statuses this service can actually answer with, and what each one
// means across the API. `OPERATION_ERRORS` picks the codes per operation and
// may replace the text where an operation rejects something specific.
//
// Every code below was traced to the code that produces it. The single error
// boundary is `clientError` in `controllers/_helpers.ts`, which forwards the
// status of a relayed `AiServiceHttpError` / `DocspaceApiHttpError`, lets a
// 4xx with `expose: true` through, and collapses everything else to 500.
//
// Two traps, both of which would make the document untrue in the other
// direction, so do not "fill them in for symmetry":
//   - 429 is never produced here. The service has no rate limiter; the status
//     only appears when a passthrough operation relays a provider's answer.
//   - 403 is rarely raised locally; the one local case is a room named by
//     `entityId` that the caller cannot open, which the Files API answers
//     with 403 and every operation relays as such (`assertEntityAccessible`).
//     404 is reserved for an id that resolves to
//     nothing.
const ERROR_DESCRIPTIONS: Readonly<Record<string, string>> = {
  "400": "The request body or query is malformed, or a required value is missing.",
  "402":
    "The portal has no paid AI quota left, so the profile bound to this action cannot be dispatched. " +
    "`error` is a fixed English sentence: `The AI Tools service is not paid for the current portal`.",
  "403":
    "AI is disabled for this portal, the caller is a guest, or the room named by `entityId` is one " +
    "the caller cannot open. Relayed from the DocSpace AI service or the Files API.",
  "404":
    "The referenced object does not exist: an unknown or deleted room named by `entityId`, or an " +
    "object the caller cannot read - for those the two cases are deliberately indistinguishable.",
  "413": "The request body is larger than 100 KB, the JSON parser's limit on this route.",
  "429": "Relayed verbatim from the AI provider, which is rate-limiting this portal's key.",
  "500": "Unhandled failure. The reason is logged server-side and never echoed back.",
  "502":
    "The AI provider could not be reached or answered with a failure of its own, or a DocSpace " +
    "service answered with a body this service cannot read.",
  "503":
    "The DocSpace AI service or the Files API is unavailable; its status is relayed as it came.",
};

// `true` uses the shared text above; a string replaces it for this operation.
type ErrorSpec = Readonly<Record<string, string | true>>;

// Codes every operation declares:
//   401 - the global auth gate (`routes.ts`), already emitted separately;
//   500 - the `clientError` catch-all, reachable on every route;
//   403 - the AI-feature and guest gates of the .NET service, relayed by any
//         handler that touches its storage;
//   413 - the body parser, on every operation that carries a request body.
//   502, 503 - a DocSpace service that failed: every handler relays the status of a failed
//         call to the AI service or the Files API, and answers 502 for a body it cannot read.
const ALWAYS_ERRORS: readonly string[] = ["403", "500", "502", "503"];

// Per-operation codes beyond the four above, keyed by `operationId`. There is
// deliberately no fallback: an operation missing from this table declares only
// the always-on set, and the gap stays visible instead of being papered over
// with a guess (the same principle as `OPERATION_DOCS` and `PARAM_DOCS`).
const OPERATION_ERRORS: Readonly<Record<string, ErrorSpec>> = {
  // AI - chat rounds. Only the two streaming entry points validate and bill
  // before the stream opens; `send`/`sendCustom` dispatch straight away.
  aiSendWithStream: {
    "400":
      "The prompt is empty, more attachments were sent than the limit allows, no AI " +
      "profile could be resolved for the requested action, or `threadId`, `entityId`, " +
      "`contextEntityId` or `profileId` is neither a string nor null (`<field> must be a string`). Inside an AI project, a model the round would run on (the project's, else the portal's Chat binding) that no profile carries any more (removed, or restricted out of the catalogue) answers `unknown profileId: <id>` with `code: projectModelUnavailable`. `queueId` that is not a string of 1 to 64 letters, digits, `-` or `_`, and `queuedMessages` that is not an array of at most 20 messages, each with an `id` of that form and text or an attachment within the limit, are refused as well.",
    "402": true,
    "404":
      "The `entityId` names a room the caller cannot open, no live profile is bound to it, or `threadId` names no thread of the caller.",
    "409":
      "`entityId` names an AI project with no model configured, or whose model cannot chat (`code: projectModelUnavailable`), or `queueId` names a reply of the caller that is still running (`a reply of this queueId is already running`).",
  },
  aiSendWithStreamOpenAI: {
    "400":
      "The prompt is empty, more attachments were sent than the limit allows, `profileId` names no AI profile, " +
      "or `threadId`, `entityId`, `contextEntityId` or `profileId` is neither a string nor null (`<field> must be a string`). Inside an AI project, a model the round would run on (the project's, else the portal's Chat binding) that no profile carries any more (removed, or restricted out of the catalogue) answers `unknown profileId: <id>` with `code: projectModelUnavailable`. A `queueId` that is not a string of 1 to 64 letters, digits, `-` or `_`, and `queuedMessages` that is not an array of at most 20 messages, each with an `id` of that form and text or an attachment within the limit, are refused as well.",
    "402": true,
    "404":
      "The `entityId` names a room the caller cannot open, no live profile is bound to it, or `threadId` names no thread of the caller.",
    "409":
      "`entityId` names an AI project with no model configured, or whose model cannot chat (`code: projectModelUnavailable`).",
  },
  aiRegenerateStream: {
    "400":
      "The body is not an object, `threadId` is missing or not a string (`threadId is required and must be a string`), or `entityId`, `contextEntityId` or `profileId` is neither a string nor null (`<field> must be a string`). Inside an AI project, a model the round would run on (the project's, else the portal's Chat binding) that no profile carries any more (removed, or restricted out of the catalogue) answers `unknown profileId: <id>` with `code: projectModelUnavailable`.",
    "403":
      "AI is disabled for this portal, the caller is a guest, the thread belongs to another member, or the room named by `entityId` is one the caller cannot open.",
    "404": "The thread does not exist.",
    "409":
      "`entityId` names an AI project with no model configured, or whose model cannot chat (`code: projectModelUnavailable`).",
  },
  aiApproveToolCall: {
    "400":
      "The body is not an object, `threadId` or `messageId` is missing or not a string, `idx` is missing or not an integer, `entityId`, `contextEntityId` or `profileId` is neither a string nor null (`<field> must be a string`), or `allowAlways` is not a boolean. Inside an AI project, a model the round would run on (the project's, else the portal's Chat binding) that no profile carries any more (removed, or restricted out of the catalogue) answers `unknown profileId: <id>` with `code: projectModelUnavailable`. `queueId` that is not a string of 1 to 64 letters, digits, `-` or `_`, and `queuedMessages` that is not an array of at most 20 messages, each with an `id` of that form and text or an attachment within the limit, are refused as well.",
    "403":
      "AI is disabled for this portal, the caller is a guest, the thread belongs to another member, or the room named by `entityId` is one the caller cannot open.",
    "404": "The thread does not exist.",
    "409":
      "`entityId` names an AI project with no model configured, or whose model cannot chat (`code: projectModelUnavailable`), or `queueId` names a reply of the caller that is still running (`a reply of this queueId is already running`).",
  },
  aiDenyToolCall: {
    "400":
      "The body is not an object, `threadId` or `messageId` is missing or not a string, `idx` is missing or not an integer, or `entityId`, `contextEntityId` or `profileId` is neither a string nor null (`<field> must be a string`). Inside an AI project, a model the round would run on (the project's, else the portal's Chat binding) that no profile carries any more (removed, or restricted out of the catalogue) answers `unknown profileId: <id>` with `code: projectModelUnavailable`. `queueId` that is not a string of 1 to 64 letters, digits, `-` or `_`, and `queuedMessages` that is not an array of at most 20 messages, each with an `id` of that form and text or an attachment within the limit, are refused as well.",
    "403":
      "AI is disabled for this portal, the caller is a guest, the thread belongs to another member, or the room named by `entityId` is one the caller cannot open.",
    "404": "The thread does not exist.",
    "409":
      "`entityId` names an AI project with no model configured, or whose model cannot chat (`code: projectModelUnavailable`), or `queueId` names a reply of the caller that is still running (`a reply of this queueId is already running`).",
  },
  aiQueueMessages: {
    "400":
      "The body is not an object, `queueId` is missing or not a string of 1 to 64 letters, digits, `-` or `_`, `messages` is not a non-empty array of at most 20 messages, or a message has no `id` of that form, carries neither text nor an attachment, or carries more attachments than the limit allows.",
    "403":
      "AI is disabled for this portal, or the caller is a guest. Relayed from the DocSpace AI service.",
    "409":
      "No round of this `queueId` and caller is open: its request is still being checked, it has ended, it opened no queue (an OpenAI-framed round, for instance), or its queue ran out an hour after it opened or last took a message. Or taking the messages would give the round more than 50 messages or more than 512 KiB from this route; none of them is taken then.",
    "502":
      "The DocSpace AI service answered the access check with a body this service cannot read.",
    "503": "The DocSpace AI service is unavailable; its status is relayed as it came.",
  },

  // Assignments - every write validates its action type first; reading all
  // assignments of a room resolves the room.
  aiSend: {
    "400":
      "`actionType` is missing or unknown, `userMessage` carries neither text nor an attachment, or " +
      "`entityId` or `contextEntityId` is neither a string nor null (`<field> must be a string`). Inside an AI project, a model the round would run on (the project's, else the portal's Chat binding) that no profile carries any more (removed, or restricted out of the catalogue) answers `unknown profileId: <id>` with `code: projectModelUnavailable`.",
    "409":
      "`entityId` names an AI project with no model configured, or whose model cannot chat (`code: projectModelUnavailable`).",
  },
  aiSendCustom: {
    "400":
      "`systemPrompt` is missing or empty, `userMessage` carries neither text nor an attachment, " +
      "`isStream` is not a boolean, `profileId` is neither a string nor null " +
      "(`profileId must be a string`), or `profileId` names no AI profile.",
    "402": true,
  },
  aiAssignmentsResolveForAction: {
    "400": "`actionType` is missing or unknown.",
    "404": "No profile can serve the action, or `entityId` names a room that does not exist.",
  },
  aiAssignmentsTryResolveForAction: {
    "400": "`actionType` is missing or unknown.",
    "404": "`entityId` names a room that does not exist.",
  },
  aiAssignmentsAssign: { "400": "`actionType` or `profileId` is missing." },
  aiAssignmentsUnassign: { "400": "`actionType` is missing." },
  aiAssignmentsBulkAssign: {
    "400":
      "The body is not a map of action type to profile ID, or one of its keys is not a " +
      "known action type.",
  },
  aiAssignmentsGetAssignment: { "400": "`actionType` is missing." },
  aiAssignmentsGetAllAssignments: { "404": true },
  aiAssignmentsCascadeProfileDelete: { "400": "`profileId` is missing." },

  // Attachments - `linkToMessage` is the only one that resolves a message.
  aiAttachmentsSaveFile: {
    "400":
      "The attachment payload is malformed, `input.path` is missing or empty, or the portal extracts no text from the file: an archive, a format it does not read, a document it cannot parse or that holds no text, binary bytes under a plain-text name, or a file over the extraction size limit (64 MiB unless the portal configures it otherwise; with a full-text search service configured, only a `.txt`, `.md`, `.json` or `.csv` file is held to it).",
    "404": "`input.path` names an entry that does not exist or that the caller cannot read.",
    "502":
      "The storage of the file did not send it in time: no byte for 30 seconds, or not the whole file within 5 minutes of starting to read it. A connected storage and the portal's own storage both answer so; the status is relayed from the DocSpace AI service. A DocSpace service that answered with a body this service cannot read gives 502 as well.",
    "503":
      "The portal cannot extract text from any file now: the built-in extractor cannot start on this server, and the administrator has to look into it; relayed from the DocSpace AI service. A DocSpace AI service or Files API that is unavailable relays its 503 as well.",
  },
  aiAttachmentsSaveFilesMany: {
    "400":
      "`inputs` is not an array, names more than 100 files, one of its entries is malformed, or the portal extracts no text from one of the files, as on the single-file operation, a file over the extraction size limit included.",
    "404": "One of the entries does not exist or the caller cannot read it.",
    "502":
      "The storage of one of the files did not send it in time: no byte for 30 seconds, or not the whole file within 5 minutes of starting to read it. No draft of the batch is created; the status is relayed from the DocSpace AI service. A DocSpace service that answered with a body this service cannot read gives 502 as well.",
    "503":
      "The portal cannot extract text from any file now: the built-in extractor cannot start on this server, and the administrator has to look into it. No draft of the batch is created; the status is relayed from the DocSpace AI service. A DocSpace AI service or Files API that is unavailable relays its 503 as well.",
  },
  aiAttachmentsGet: { "400": "The attachment ID is missing." },
  aiAttachmentsGetSuggestedQuestions: { "400": "The attachment ID is missing." },
  aiAttachmentsGetMany: {
    "400": "The list of attachment IDs is malformed or names more than 100 attachments.",
  },
  aiAttachmentsDelete: { "400": "The attachment ID is missing." },
  aiAttachmentsDeleteMany: {
    "400": "The body is not a list of attachment IDs, or names more than 100 attachments.",
  },
  aiAttachmentsLinkToMessage: {
    "400":
      "The attachment or message reference is malformed, or `ids` names more than 100 attachments.",
    "404": "The message or the attachment does not exist.",
  },

  // Context rooms.
  aiContextGetRoomSkills: {
    "400": "`roomId` is missing.",
    "404": "The room is not an Instructions room the caller can read.",
  },
  aiContextGetRoomSkill: {
    "400": "`roomId` or `skillId` is missing.",
    "404":
      "The room is not an Instructions room the caller can read, or `skillId` is not one of its skills.",
  },

  // Editor tools.
  aiEditorToolsCall: {
    "400": "The tool name is missing or not one `GET api/2.0/ai/editor-tools/list` reports.",
  },

  // Export - asynchronous, so the success code is 202 rather than 200.
  aiExportTextToDocx: {
    "400":
      "`title`, `content` or `folderId` is missing, or `format` is not one of `Docx`, `Pdf`, `Md`.",
    "413": "The transcript is larger than 15 MB, this route's own parser limit.",
  },

  // Metadata.
  aiMetaGenerate: {
    "400":
      "`kind` is not `file` (folders and rooms are not accepted for now), `id` is not a positive integer id of at most 2147483647 (a number or a string of digits), or `prompt` is not a string.",
    "403": "The caller cannot open the entry.",
    "404": "The entry does not exist.",
    "422": "The content could not be read as text; `skipped` says why.",
    "402":
      "The model provider refused the request for lack of credit; `code` and `providerMessage` carry its own words.",
    "429":
      "The model provider is rate-limiting requests; `code` and `providerMessage` carry its own words.",
    "502":
      "The model request failed; `code` says how and `providerMessage` carries the provider's own words when it gave any.",
    "503": "No profile is bound to `GenerateMeta` and the `Default` slot is empty too.",
    "504": "Reading the files or the model round did not finish within the time budget.",
  },
  aiSkillsCreate: {
    "400":
      "`destId` is not an integer id, `title` is missing, too long or has no letter or digit, or the folder is not an Instructions room.",
    "402":
      "The Files service refused the file because the portal is over its storage quota; its answer is relayed.",
    "403": "The caller cannot create files in the room.",
    "404": "The room does not exist.",
  },
  aiTemplatesInstall: {
    "400":
      "`id` is missing or is not a string, or the Files service refused a step after the first room; then `warning` is `installIncomplete` and the body names the rooms made.",
    "402":
      "The Files service refused a room or a file because the portal is over its quota; its answer is relayed. After the first room, `warning` is `installIncomplete` and the body names the rooms made.",
    "403":
      "The caller may not create a room of the kind the template needs. When the Files service refuses a step after the first room, `warning` is `installIncomplete` and the body names the rooms made.",
    "404":
      "The catalog has no template with this `id`, or the Files service answered 404 to a step after the first room; then `warning` is `installIncomplete` and the body names the rooms made.",
    "409":
      "The template holds a knowledge base and vectorization is not set up on the portal; no room was made.",
    "413":
      "The request body is larger than 100 KB, the JSON parser's limit (plain text), or the Files service refused a template file as too large; then `warning` is `installIncomplete` and the body names the rooms made.",
    "500":
      "Unhandled failure, logged server-side and never echoed back. A step after the first room that got no answer (a timeout, a dropped connection) or failed with 500 answers it too, with `warning: installIncomplete` and the rooms made; so does the creation of a room, the first included, that got no answer or a 500, with that room as `unconfirmed`.",
    "502":
      "A DocSpace service answered with a body this service cannot read. When it was the answer to the creation of a room, `warning` is `installIncomplete` and `unconfirmed` names the room, which may exist in the portal. When it was the answer to a later step - the upload of a template file into a room already made - `warning` is `installIncomplete` and the body names the rooms made; the file may exist in its room.",
  },
  aiSkillsGenerate: {
    "400":
      "`destId` is not an integer id, `description` is missing or too long, `title` is not a string, is too long or has no letter or digit, or the folder is not an Instructions room.",
    "403": "The caller cannot create files in the room.",
    "404": "The room does not exist.",
    "402":
      "The model provider refused the request for lack of credit; `code` and `providerMessage` carry its own words.",
    "429":
      "The model provider is rate-limiting requests; `code` and `providerMessage` carry its own words.",
    "502":
      "The model request failed, or returned an empty skill or one it left unnamed; `code` says how. `providerMessage` carries the provider's own words only for the portal's spending limit; other failures, an authentication one among them, leave it out.",
    "503": "No profile is bound to `Chat` and the `Default` slot is empty too.",
    "504": "The model round did not finish within the time budget.",
  },
  aiMetaFill: {
    "400":
      "`kind` is not `file` (folders and rooms are not accepted for now), `id` is not a positive integer id of at most 2147483647 (a number or a string of digits), `prompt` is not a string, or `overwrite` / `dryRun` is not a boolean.",
    "403": "The caller cannot read the entry, or cannot edit it when the values are written.",
    "404": "The entry does not exist.",
    "422":
      "The entry has no metadata fields to fill, or none of its content could be read as text.",
    "402":
      "The model provider refused the request for lack of credit; `code` and `providerMessage` carry its own words.",
    "429":
      "The model provider is rate-limiting requests; `code` and `providerMessage` carry its own words.",
    "502":
      "The model request failed; `code` says how and `providerMessage` carries the provider's own words when it gave any.",
    "503": "No profile is bound to `GenerateMeta` and the `Default` slot is empty too.",
    "504": "Reading the files or the model round did not finish within the time budget.",
  },

  // OpenAI passthrough - the provider's answer is relayed as it stands, so any
  // status it returns can reach the caller, 429 included.
  aiOpenaiChatCompletions: {
    "400":
      "Relayed from the provider, which refused the request body, or from the AI service, which refused a `profileId` that is not a UUID.",
    "403":
      "Relayed from the AI service, which refused to read the profile: AI is disabled for this portal or the caller is a guest.",
    "500":
      "The profile could not be read (a timeout, a dropped connection) or another failure occurred; the detail is in the server log.",
    "404": "No profile with this identifier exists for the caller.",
    "413": "The request body is larger than this route accepts.",
    "429": true,
    "502":
      "The provider, or the hop in front of it, failed or answered a 5xx; the failure, or the status of that answer without its body, is in the server log.",
  },
  aiOpenaiImagesEdits: {
    "400":
      "The request is neither JSON nor multipart, the bridge envelope is invalid or holds over 64 KiB besides the base64, the form is empty, has no boundary of 1 to 70 characters or has more than 100 parts, the provider refused the multipart request, or the AI service refused the profile identifier. For a Google profile also: the form has no `prompt` or no `image`, has an empty `image`, a `mask` or an `n` above 1, or names an Imagen model.",
    "403": "The caller lacks permission to make a model call or read the profile.",
    "404": "No provider profile with this identifier is available to the caller.",
    "413":
      "Multipart requests are limited to 100 MiB, or 28 MiB for the ONLYOFFICE provider. The JSON bridge also allows base64 expansion and 4 KiB of envelope overhead.",
    "422": "The model of a Google profile returned no picture.",
    "429": true,
    "502":
      "The provider could not be reached or returned a 5xx response before the keep-alive committed the status.",
  },
  aiOpenaiImagesGenerations: {
    "400":
      "A body sent as JSON is not a JSON object (it does not parse, or is an array or a scalar), `prompt` is missing or empty, `n` is not a positive integer, or a documented string field has another type. For a Google profile also: `n` is above 1, or the model is an Imagen one. Relayed from the AI service as well, when `profileId` is not a UUID.",
    "403":
      "Relayed from the AI service, which refused to read the profile: AI is disabled for this portal or the caller is a guest.",
    "500":
      "The profile could not be read (a timeout, a dropped connection) or another failure occurred; the detail is in the server log.",
    "404": "No profile with this identifier exists for the caller.",
    "413":
      "The request body is larger than this route accepts: 100 MB, 28 MB for the ONLYOFFICE provider, and 2 MB for a body sent as JSON, which carries a prompt and its options only.",
    "422": "The model of a Google profile returned no picture.",
    "429": true,
    "502":
      "The provider, or the hop in front of it, failed or answered a 5xx; the failure, or the status of that answer without its body, is in the server log.",
  },

  // Preferences.
  aiPreferencesSetDeepMode: {
    "400": "`value` is missing or is not a boolean, or `entityId` is not a room ID.",
  },
  aiPreferencesClearDeepMode: { "400": "`entityId` is not a room ID." },
  aiPreferencesGetDeepMode: { "400": "`entityId` is not a room ID." },
  aiPreferencesIsDeepModeSet: { "400": "`entityId` is not a room ID." },
  aiPreferencesGetReasoningLevel: { "400": "`entityId` is not a room ID." },
  aiPreferencesGetToolPermissionMode: { "400": "`entityId` is not a room ID." },
  aiSettingsSetUser: { "400": "`chatRecommendedModelVisible` is missing or not a boolean." },
  aiSettingsSetToolMode: { "400": "`mode` is not one of the `ToolPermissionMode` members." },
  aiSettingsSetDocumentAgent: {
    "400": "A field is missing, has the wrong type, or a limit is above the agent's ceiling.",
    "403": "The caller is not a portal administrator, or may not create files in the log folder.",
    "404": "The log folder does not exist or is in the trash.",
  },
  aiPreferencesSetReasoningLevel: {
    "400": "`value` is not one of the depths, or `entityId` is not a room ID.",
  },
  aiPreferencesSetToolPermissionMode: {
    "400": "`value` is not one of `ask`, `auto`, `allow`, or `entityId` is not a room ID.",
  },

  // Profiles - creating and updating are refused outright while the portal
  // runs on the AI gateway, and both validate the provider URL.
  aiProfilesCreate: {
    "400":
      "`name` is missing or not a string, the provider URL is not a string, is malformed or " +
      'points at a private network address, or `providerType` is `"external"` - these answer ' +
      "the plain `{ error }`. A key that holds " +
      "characters that cannot travel in an HTTP header, and a profile the engine refuses (a name " +
      "already taken, an unknown provider type, a key the provider refuses), answer with the " +
      "profile result shape: `success: false` and an `error` naming the field.",
    "403": "AI profiles are read-only on this portal because they are managed by the AI gateway.",
  },
  aiProfilesUpdate: {
    "400":
      "`name` is missing or not a string, the provider URL is not a string, is malformed or " +
      'points at a private network address, or `providerType` is `"external"` - these answer the plain ' +
      "`{ error }`. A key that holds characters that cannot travel in an HTTP header, and a " +
      "profile the engine refuses (a name already taken, an unknown provider type, a key the " +
      "provider refuses, an id that names no stored profile), answer with the profile result " +
      "shape: `success: false` and an `error` naming the field.",
    "403": "AI profiles are read-only on this portal because they are managed by the AI gateway.",
  },
  aiProfilesDelete: { "400": "The profile ID is missing." },
  aiProfilesListProviderModels: {
    "400":
      "`providerType` or `baseUrl` is missing, `providerType` names no provider the service " +
      "has, `baseUrl` points at a private network address, `apiKey` holds characters that " +
      "cannot travel in an HTTP header, or the provider rejected the supplied API key.",
    "502": true,
  },
  aiProfilesListModels: {
    "400":
      "`profileId` is missing, the stored profile's provider type names no provider the service has, the provider rejected the profile's API key, or the stored key holds characters that cannot be sent in an HTTP header.",
    "404": "No profile with this identifier exists for the caller.",
    "502": true,
  },
  aiProfilesTestConnection: {
    "400": "`profileId` is missing.",
    "404": "No profile with this identifier exists for the caller.",
  },
  aiProfilesGetById: {
    "400": "The profile ID is missing.",
    "404": "No profile has this ID.",
  },

  // Prompts.
  aiPromptsCreate: {
    "400":
      "`name` or `text` is missing, empty or not a string, or `folderId` is neither a string nor null.",
    "404": "`folderId` names no folder of the caller's.",
    "409": "A prompt of that name already sits in the folder.",
  },
  aiPromptsUpdate: {
    "400":
      "`id` is missing, `updates` is not an object, or a field in it has the wrong type or is empty.",
    "404": "No prompt has this ID, or `folderId` names no folder of the caller's.",
    "409": "A prompt of that name already sits in the target folder.",
  },
  aiPromptsMove: {
    "400": "`id` is missing or `folderId` is neither a string nor null.",
    "404": "No prompt has this ID, or `folderId` names no folder of the caller's.",
    "409": "A prompt of that name already sits in the target folder.",
  },
  aiPromptsCreateFolder: {
    "400": "`name` is missing, empty or not a string.",
    "404": "The engine refused the folder with the code `not_found`.",
    "409": "A folder of that name already exists.",
  },
  aiPromptsRenameFolder: {
    "400": "`id` or `name` is missing, or `name` is empty or not a string.",
    "404": "No folder has this ID.",
    "409": "A folder of that name already exists.",
  },
  aiPromptsImportBundle: {
    "400":
      "The bundle is malformed, references a folder it does not carry, holds an empty entry or two entries of the same name, or `mode` is unknown.",
    "409": "Every refused entry is a name that already exists in the library (`merge` only).",
  },
  aiPromptsDelete: { "400": "The prompt ID is missing." },
  aiPromptsDeleteFolder: {
    "400": "The folder ID is missing.",
    "404": "No prompt folder has this ID.",
  },
  aiPromptsList: { "400": "`folderId` is given more than once." },
  aiPromptsGetById: { "400": "The prompt ID is missing." },
  aiPromptsGetFolderById: { "400": "The folder ID is missing." },

  // Threads - the create pair resolves both the room and a live profile.
  aiThreadsCreate: {
    "409": "`entityId` names an AI project whose model is gone or cannot chat.",
    "404":
      "The `entityId` names a room the caller cannot open, or no live AI profile is bound " +
      "to it, so there is no model to run the thread against.",
  },
  aiThreadsOpenOrCreate: {
    "404":
      "The `entityId` names a room the caller cannot open, no live AI profile is bound to it, or the `profile` carries no `id` of a stored profile.",
    "409":
      "No `threadId` was sent and `entityId` names an AI project whose model is gone or cannot chat.",
  },
  aiThreadsTouch: {
    "400": "`threadId` is missing.",
    "403":
      "AI is disabled for this portal, the caller is a guest, or the thread belongs to another member.",
    "404": "The thread does not exist.",
  },
  aiThreadsAppendUserMessage: {
    "400":
      "`threadId` is missing, the message is empty or does not carry `role: user`, it carries more attachments than the limit allows, or `profileId` is not a hyphenated UUID.",
    "404": "`profileId` names no profile; the message is not stored.",
  },
  aiThreadsReadMessages: {
    "400": "`threadId` is missing.",
    "403":
      "AI is disabled for this portal, the caller is a guest, or the thread belongs to another member.",
    "404": "The thread does not exist.",
  },
  aiThreadsRename: {
    "400": "`threadId` or the new title is missing.",
    "403":
      "AI is disabled for this portal, the caller is a guest, or the thread belongs to another member.",
    "404": "The thread does not exist.",
  },
  // `count` is bounded by the AI service alone (ReadAllThreadsRequestDto: Range(1, 1000)).
  aiThreadsList: { "400": "`count` is outside 1 to 1000; relayed from the DocSpace AI service." },
  aiThreadsDelete: {
    "400": "`threadId` is missing.",
    "404": "No thread has this ID.",
  },
  aiThreadsClearMessages: {
    "400": "`threadId` is missing.",
    "403":
      "AI is disabled for this portal, the caller is a guest, or the thread belongs to another member.",
    "404": "The thread does not exist.",
  },
  aiThreadsRegenerateTitle: {
    "400": "`threadId` is missing.",
    "404": "The `profile` carries no `id`, or no stored profile has it.",
  },
  aiThreadsGetById: {
    "400": "`threadId` is missing.",
    "404": "No thread has this ID.",
  },
  aiThreadsGetMessageById: {
    "400": "`messageId` is missing.",
    "404": "No message has this ID.",
  },
  aiThreadsUpdateMessage: {
    "400":
      "`messageId` is missing, the message is empty or has an unknown role, or its role differs from the stored message's.",
    "404": "No message has this ID.",
  },
  aiThreadsDeleteMessage: { "400": "`messageId` is missing." },

  // Tools - every operation that names a custom server validates the name,
  // and every one that is room-scoped resolves the room.
  aiToolsAddCustomServer: {
    "400": "The server name is missing or is not routable.",
    "404": true,
  },
  aiToolsUpdateCustomServer: {
    "400": "The server name is missing or is not routable.",
    "404": true,
  },
  aiToolsRemoveCustomServer: {
    "400": "The server name is missing, or `entityId` is neither a string nor null.",
    "404": true,
  },
  aiToolsGetCustomServer: { "400": "The server name is missing." },
  aiToolsReplaceAllCustomServers: {
    "400": "The body is not a map of server name to configuration, or a name is not routable.",
    "404": true,
  },
  aiToolsSetDisabled: {
    "400":
      "`toolNames` is missing or not an array of non-empty tool names, `serverType` is unknown, or `scope` is not `user` or `tenant`.",
    "404": true,
  },
  aiToolsGetDisabled: { "400": "`scope` is not `user` or `tenant`." },
  aiToolsIsToolDisabled: { "400": "`serverType` or `toolName` is missing." },
  aiToolsSetAllowAlways: {
    "400": "`serverType` or `toolName` is missing or empty, or `value` is not a boolean.",
    "404": true,
  },
  aiToolsIsAllowAlways: { "400": "`serverType` or `toolName` is missing." },

  // Web search - the four room-scoped operations resolve the room; the two
  // that accept a configuration validate its URL; the passthrough pair relays
  // the provider's answer.
  aiWebSearchGetActiveConfig: { "400": "`entityId` is not a string.", "404": true },
  aiWebSearchIsConfigured: { "400": "`entityId` is not a string.", "404": true },
  aiWebSearchTestConnection: {
    "400":
      "The configuration is missing or malformed (a field of the wrong type, a value of " +
      "`headers` that is not a string, or a `key` with characters that cannot travel in an HTTP " +
      "header), or the provider URL points at a private network address.",
  },
  aiWebSearchConfigure: {
    "400":
      "The configuration is missing or malformed (a field of the wrong type, a value of " +
      "`headers` that is not a string, or a `key` with characters that cannot travel in an HTTP " +
      "header), the provider URL points at a private " +
      "network address, or the provider refused the configuration - the body then carries " +
      "`success: false` and an `error` naming the field. Nothing is stored in any of these cases.",
    "404": true,
  },
  aiWebSearchSetActiveConfig: {
    "400":
      "The configuration is missing or malformed (a field of the wrong type, a value of " +
      "`headers` that is not a string, or a `key` with characters that cannot travel in an HTTP " +
      "header), or the provider URL points at a private network address.",
    "404": true,
  },
  aiWebSearchPassthroughSearch: {
    "400":
      "`query` is missing or empty, or `numResults` is not a positive integer; `field` names the input.",
    "404": "Web search is not configured for this portal.",
    "429": true,
    "502":
      "The provider, or the hop in front of it, failed or answered a 5xx, or the AI service answered a web-search configuration that cannot be read; the failure, or the status of the provider's answer without its body, is in the server log.",
  },
  aiWebSearchPassthroughContents: {
    "400": "`urls` is missing or not a non-empty array of strings; `field` names the input.",
    "404": "Web search is not configured for this portal.",
    "429": true,
    "502":
      "The provider, or the hop in front of it, failed or answered a 5xx, or the AI service answered a web-search configuration that cannot be read; the failure, or the status of the provider's answer without its body, is in the server log.",
  },

  // Relays of the DocSpace AI service: its refusals keep their status.
  aiByokKeysSet: {
    "400": "The AI service refused the key; `error` carries its message.",
    "404": "Relayed from the AI service, which answered 404 for this model id.",
  },
  aiByokKeysDelete: { "404": "Relayed from the AI service, which answered 404 for this id." },
  aiSettingsSetVectorization: { "400": "The AI service refused the settings." },
  aiVectorizationStartTask: {
    "400": "The AI service refused the request, for instance one that names no file.",
    "404": "A file named in the request does not exist.",
  },
};

// Success codes that are not 200. `text-to-docx` hands the conversion to the
// .NET side and answers before it finishes.
const OPERATION_SUCCESS_CODES: Readonly<Record<string, string>> = {
  aiExportTextToDocx: "202",
};

// The operations whose body `createApp` leaves unparsed (the OpenAI passthrough relays the raw
// bytes), so the JSON parser's 400 cannot occur on them.
const UNPARSED_BODY_OPERATIONS: ReadonlySet<string> = new Set([
  "aiOpenaiChatCompletions",
  "aiOpenaiImagesGenerations",
  "aiOpenaiImagesEdits",
]);

// The JSON parser's refusal of a body it cannot parse, answered by `errorHandler` before the
// auth gate; added to an operation's own 400 text.
const UNPARSABLE_BODY_SENTENCE = "A body that is not valid JSON is refused with 400 as well.";

// A response schema that also admits the plain `AiErrorResponse`.
function admitPlainError(schema: Json): Json {
  const anyOf = readProp(schema, "anyOf");
  if (Array.isArray(anyOf) && anyOf.includes(ERROR_RESPONSE_REF)) {
    return schema;
  }
  return { anyOf: [schema, ERROR_RESPONSE_REF] };
}

// Assemble the error half of an operation's `responses`. `hasBody` adds the
// body-parser's 400 and 413, which cannot occur on a route that takes no body.
function errorResponses(operationId: string, hasBody: boolean): Record<string, Json> {
  const spec = OPERATION_ERRORS[operationId] ?? {};
  const codes = new Set<string>([...ALWAYS_ERRORS, ...Object.keys(spec)]);
  const parsesJson = hasBody && !UNPARSED_BODY_OPERATIONS.has(operationId);
  if (hasBody) {
    codes.add("413");
  }
  if (parsesJson) {
    codes.add("400");
  }
  const responses: Record<string, Json> = {};
  for (const code of [...codes].sort()) {
    const override = spec[code];
    const description =
      typeof override !== "string"
        ? ERROR_DESCRIPTIONS[code]
        : code === "400" && parsesJson
          ? `${override} ${UNPARSABLE_BODY_SENTENCE}`
          : override;
    const envelopes = OPERATION_ERROR_SCHEMAS[operationId];
    const own = envelopes?.[code] ?? envelopes?.["*"];
    // The parser's 400 is the plain `{ error }`, whatever envelope the operation's own 400 has.
    const envelope = code === "400" && parsesJson && own !== undefined ? admitPlainError(own) : own;
    // The parser's own 413 is plain text (`errorHandler`); a route that refuses a size itself
    // declares its envelope, and one that also parses JSON keeps the parser's text beside it.
    responses[code] =
      code === "413" && envelope === undefined
        ? tooLargeResponse(description as string)
        : code === "413" && parsesJson
          ? tooLargeOrJsonResponse(description as string, envelope ?? ERROR_RESPONSE_REF)
          : jsonResponse(description as string, envelope ?? ERROR_RESPONSE_REF);
  }
  return responses;
}

function capitalize(name: string): string {
  return name.length > 0 ? name.charAt(0).toUpperCase() + name.slice(1) : name;
}

// Titles for engine operations whose `humanize`d method name does not make a
// usable one, keyed by `operationId`.
//
// `humanize` is a good default for a compound method name (`sendWithStream` →
// "Send with stream"), but it fails in two ways that matter. A single-word
// method yields a title that says nothing without the path (`Send`, `Delete`,
// `List`) and, worse, collides with the same word in another engine - four
// operations were called "Delete" and three "Create", which makes them
// indistinguishable in a tool list, a sidebar and eight generated SDKs. And it
// splits acronyms, so `sendWithStreamOpenAI` came out as "Send with stream open
// ai" and `getById` as "Get by id".
//
// Only those cases are listed here; a compound name that reads correctly keeps
// its derived title. There is no lint signal for this - the `operation-summary`
// rule only checks that a summary is truthy, which `humanize` always satisfies.
const ENGINE_SUMMARIES: Readonly<Record<string, string>> = {
  aiSend: "Run an AI action",
  aiSendWithStreamOpenAI: "Stream a chat in OpenAI format",

  aiAssignmentsAssign: "Bind a profile to an action",
  aiAssignmentsUnassign: "Clear an action's profile",

  aiAttachmentsGet: "Get one attachment",
  aiAttachmentsDelete: "Delete one attachment",

  aiProfilesCreate: "Create a provider profile",
  aiProfilesUpdate: "Update a provider profile",
  aiProfilesDelete: "Delete a provider profile",
  aiProfilesList: "List provider profiles",
  aiProfilesGetById: "Get a provider profile",
  aiProfilesTestConnection: "Test a profile's provider",

  aiPromptsCreate: "Save a prompt",
  aiPromptsUpdate: "Update a saved prompt",
  aiPromptsMove: "Move a prompt to a folder",
  aiPromptsDelete: "Delete a saved prompt",
  aiPromptsList: "List saved prompts",
  aiPromptsExport: "Export the prompt library",
  aiPromptsGetById: "Get a saved prompt",
  aiPromptsGetFolderById: "Get a prompt folder",

  aiThreadsCreate: "Create a chat thread",
  aiThreadsDelete: "Delete a chat thread",
  aiThreadsList: "List chat threads",
  aiThreadsRename: "Rename a chat thread",
  aiThreadsTouch: "Bump a thread's activity",
  aiThreadsGetById: "Get a chat thread",
  aiThreadsGetMessageById: "Get one chat message",

  aiWebSearchConfigure: "Configure and verify web search",
  aiWebSearchClear: "Clear the web-search configuration",
  aiWebSearchTestConnection: "Test a web-search provider",
};

// Turn a `camelCase`/`kebab` token into a human title, e.g.
// `sendWithStream` → "Send with stream".
function humanize(name: string): string {
  const words = name
    .replace(/[-_]/g, " ")
    .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
    .toLowerCase()
    .trim();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

function queryParameters(params: readonly string[], operationId: string): Json[] {
  return params.map((name) => ({
    name,
    in: "query",
    ...(paramDescription(operationId, name) as object),
    required: !OPTIONAL_QUERY_PARAMS.has(name),
    schema: {
      ...(INTEGER_QUERY_PARAMS.has(name) ? { type: "integer" } : { type: "string" }),
      ...(paramExample(operationId, name) as object),
    },
  }));
}

function pathParameters(names: readonly string[], operationId: string): Json[] {
  return names.map((name) => ({
    name,
    in: "path",
    ...(paramDescription(operationId, name) as object),
    required: true,
    schema: { type: "string", ...(paramExample(operationId, name) as object) },
  }));
}

// Prose and an example for a request body whose schema alone does not say what
// to send, keyed by `operationId`.
//
// Two shapes need it. A single-argument engine route is serialized by the
// library's `ApiProvider` as the bare value - `JSON.stringify(arg)` - so its
// body is a naked string or array rather than an object, and the generated
// schema is a bare `{"type": "string"}` with nothing to read (`unpackPositional`
// also accepts the legacy `{name: value}` form, but the bare value is the
// documented one). A free-form body is an object whose shape is owned
// elsewhere - by the provider's own API, or by the .NET service the request is
// proxied to - so the generator has no properties to emit.
//
// A body with a generated object schema needs no entry: its properties carry
// their own prose.
interface RequestBodyDoc {
  readonly description: string;
  /** Example value for the body, emitted on the schema as `examples`. */
  readonly example?: Json;
}

const REQUEST_BODY_DOCS: Readonly<Record<string, RequestBodyDoc>> = {
  // Single-argument routes: the body is the value itself.
  aiAssignmentsCascadeProfileDelete: {
    description:
      "The profile to detach from every assignment. May be sent as the `profileId` " +
      "query parameter instead of in the body.",
    example: { profileId: EXAMPLE_IDS.profile },
  },
  aiAttachmentsDelete: {
    description: "The ID of the attachment to delete, as a bare JSON string.",
    example: EXAMPLE_IDS.attachment,
  },
  aiAttachmentsGetSuggestedQuestions: {
    description:
      "The ID of the attachment the form was attached under, as a bare JSON string. " +
      '`{ "id": "..." }` is accepted as well.',
    example: EXAMPLE_IDS.attachment,
  },
  aiAttachmentsDeleteMany: {
    description: "The IDs of the attachments to delete, as a bare JSON array of strings.",
    example: [EXAMPLE_IDS.attachment, EXAMPLE_IDS.attachmentSecond],
  },
  aiAttachmentsGet: {
    description: "The ID of the attachment to read, as a bare JSON string.",
    example: EXAMPLE_IDS.attachment,
  },
  aiAttachmentsGetMany: {
    description:
      "The IDs of the attachments to read, as a bare JSON array of strings. The answer is " +
      "aligned with this array by position.",
    example: [EXAMPLE_IDS.attachment, EXAMPLE_IDS.attachmentSecond],
  },
  aiPreferencesClearDeepMode: {
    description:
      "The ID of the room whose preference is cleared, as a bare JSON string. Send an empty " +
      "body to clear the portal-wide preference.",
    example: EXAMPLE_IDS.room,
  },
  aiProfilesDelete: {
    description: "The ID of the profile to delete, as a bare JSON string.",
    example: EXAMPLE_IDS.profile,
  },
  aiProfilesTestConnection: {
    description: "The ID of the profile to probe, as a bare JSON string.",
    example: EXAMPLE_IDS.profile,
  },
  aiPromptsCreateFolder: {
    description: "The name of the folder to create, as a bare JSON string.",
    example: "Contract review",
  },
  aiPromptsDelete: {
    description: "The ID of the prompt to delete, as a bare JSON string.",
    example: EXAMPLE_IDS.prompt,
  },
  aiPromptsDeleteFolder: {
    description: "The ID of the folder to delete, as a bare JSON string.",
    example: EXAMPLE_IDS.promptFolder,
  },
  aiThreadsClearMessages: {
    description: "The ID of the thread to empty, as a bare JSON string.",
    example: EXAMPLE_IDS.thread,
  },
  aiThreadsDelete: {
    description: "The ID of the thread to delete, as a bare JSON string.",
    example: EXAMPLE_IDS.thread,
  },
  aiThreadsDeleteMessage: {
    description: "The ID of the message to delete, as a bare JSON string.",
    example: EXAMPLE_IDS.message,
  },
  aiWebSearchClear: {
    description:
      "Ignored. The operation always clears the portal-wide configuration, so send an empty " +
      "body; a value here does not scope it to a room.",
  },

  // Read by the controller itself (see OPERATION_REQUEST_SCHEMAS).
  aiQueueMessages: {
    description:
      "The `queueId` the round's request carried, and the messages queued since that " +
      "request left, oldest first, each with its client `id`.",
    example: {
      queueId: "3f6c1a52-8d0e-4b7a-9c61-2e5d4f7b8a90",
      messages: [
        {
          id: "q-1",
          role: "user",
          content: [{ type: "text", text: "Also list the files changed this week." }],
        },
      ],
    },
  },

  // Free-form bodies: the shape belongs to another contract.
  aiAssignmentsBulkAssign: {
    description:
      "A map of action type to profile ID. Every key has to be a known action type and every " +
      "value a profile ID; one bad entry rejects the whole map.",
    example: {
      Chat: EXAMPLE_IDS.profile,
      Default: EXAMPLE_IDS.profile,
    },
  },
  aiEditorToolsCall: {
    description:
      "The tool to run: `name` from `GET api/2.0/ai/editor-tools/list`, `arguments` matching " +
      "that tool's input schema, and an optional `entityId` for the room to run it in.",
    example: { name: "docspace_get_folder", arguments: { folderId: "1234" }, entityId: "1234" },
  },
  aiOpenaiChatCompletions: {
    description:
      "An OpenAI Chat Completions request, forwarded to the provider as sent. The shape " +
      "is the provider's, not this API's, so consult the provider's own reference. The " +
      "credentials come from the profile in the path and must not be sent here; the profile's " +
      "model is used when the body names none, and a `model` in the body takes precedence. " +
      "For a profile of the ONLYOFFICE provider the service adds `metadata` and, to a " +
      "streaming body, prompt-cache breakpoints.",
  },
  aiOpenaiImagesEdits: {
    description:
      "The multipart fields follow the provider's image edit API. The bridge envelope carries the same multipart bytes and their original Content-Type header. For a profile of the ONLYOFFICE provider the service may add a `metadata` field to the form. For a Google profile only `model`, `prompt`, `image`, `mask`, `n` and `stream` are read.",
  },
  aiOpenaiImagesGenerations: {
    description:
      "An OpenAI image-generation request, forwarded to the provider as sent once its documented " +
      "fields pass a type check. The shape is the provider's, not this API's, and the credentials " +
      "come from the profile in the path. For a profile of the ONLYOFFICE provider the service " +
      "adds `metadata` to a JSON body. For a Google profile only `model`, `prompt` and `n` are " +
      "read, and the request is translated.",
  },
  aiSettingsSetUser: {
    description:
      "The user's AI settings: `chatRecommendedModelVisible` as a boolean, required. Read the " +
      "current one with `GET api/2.0/ai/config/user` and send it back changed.",
  },
  aiSettingsSetToolMode: {
    description:
      "`{ mode }` with the AI service's `ToolPermissionMode` enum, proxied unchanged; the " +
      "service rejects anything outside the enum.",
    example: { mode: 1 },
  },
  aiSettingsSetDocumentAgent: {
    description:
      "The portal's document agent settings, every field required. Read the current one with " +
      "`GET api/2.0/ai/document-agent/settings` and send it back changed.",
    example: {
      enabled: true,
      profileId: null,
      reasoning: "default",
      maxToolCalls: 150,
      maxFileBytes: 33554432,
      taskLog: false,
      taskLogFolderId: null,
    },
  },
  aiSettingsSetVectorization: {
    description:
      "The portal's vectorization settings, proxied unchanged to the DocSpace AI service, which " +
      "owns and validates the shape. Read the current one with " +
      "`GET api/2.0/ai/config/vectorization` and send it back changed.",
  },
  aiVectorizationStartTask: {
    description:
      "The files to index, proxied unchanged to the DocSpace AI service, which owns and " +
      "validates the shape.",
  },
  aiWebSearchPassthroughSearch: {
    description:
      "A search request in the shape the portal's active web-search provider expects, forwarded " +
      "to it once `query` and `numResults` pass a type check. The endpoint and the key come from " +
      "the stored configuration and must not be sent here.",
  },
  aiWebSearchPassthroughContents: {
    description:
      "A page-contents request in the shape the portal's active web-search provider expects, " +
      "forwarded to it once `urls` passes a type check. The endpoint and the key come from the " +
      "stored configuration.",
  },
};

function jsonBody(schema: Json = JSON_OBJECT_SCHEMA, operationId?: string): Json {
  const doc = operationId === undefined ? undefined : REQUEST_BODY_DOCS[operationId];
  // The example goes on the schema rather than on the media type: that is where
  // every other example in this document sits, and it keeps
  // `oas3-valid-media-example` out of the picture.
  const described =
    doc?.example === undefined
      ? schema
      : ({ ...(schema as { [k: string]: Json }), examples: [doc.example] } as Json);
  return {
    required: true,
    ...(doc === undefined ? {} : { description: doc.description }),
    content: { "application/json": { schema: described } },
  };
}

// Concrete request/response schemas (from `ts-json-schema-generator`) are
// inlined per operation. Operations without a generated schema (dual-mode
// `sendCustom`) fall back to the generic
// object.
type OperationSchemaLookup = Readonly<Record<string, OperationSchemas>>;

// AI operations whose 200 body is a stream, not a single JSON document. The
// generated `Res_*` schema describes ONE streamed item; the media type here
// reflects the framing (newline-delimited JSON vs. SSE). Applied by
// `responseFor` when building the success response.
const STREAMING_RESPONSES: Readonly<Record<string, { mediaType: string; description: string }>> = {
  aiSendWithStream: {
    mediaType: "application/x-ndjson",
    description: "Newline-delimited stream of chat events — one JSON `ChatEvent` object per line.",
  },
  aiRegenerateStream: {
    mediaType: "application/x-ndjson",
    description: "Newline-delimited stream of chat events — one JSON `ChatEvent` object per line.",
  },
  aiApproveToolCall: {
    mediaType: "application/x-ndjson",
    description: "Newline-delimited stream of chat events — one JSON `ChatEvent` object per line.",
  },
  aiDenyToolCall: {
    mediaType: "application/x-ndjson",
    description: "Newline-delimited stream of chat events — one JSON `ChatEvent` object per line.",
  },
  aiSendWithStreamOpenAI: {
    mediaType: "text/event-stream",
    description:
      "Server-sent events stream of OpenAI `chat.completion.chunk` objects, terminated by a `[DONE]` sentinel.",
  },
};

// What the success response carries, per operation. The generated schema says
// what the shape is; this says what it means - which of a mutation's fields to
// read, what an empty answer stands for, whose payload is being relayed. A
// single shared "Success." on ninety-six operations said none of that.
//
// The streaming operations are absent: `STREAMING_RESPONSES` describes their
// framing instead. An operation missing from both falls back to "Success.",
// which should never be what a reader sees.
const SUCCESS_DESCRIPTIONS: Readonly<Record<string, string>> = {
  aiSend: "The assistant's reply as one message. Nothing was persisted.",
  aiSendCustom:
    "The assistant's reply as one message, or a newline-delimited stream of chat events when " +
    "`isStream` was set. Nothing was persisted.",

  aiAssignmentsResolveForAction: "The profile that will serve the action.",
  aiAssignmentsTryResolveForAction:
    "The profile that will serve the action, or an empty result when none is configured.",
  aiAssignmentsAssign:
    "Whether the binding was stored. A failure is reported in `error` rather than as a status.",
  aiAssignmentsUnassign: "Confirms the action now has no profile of its own.",
  aiAssignmentsBulkAssign:
    "Whether the set was stored, with `errors` listing the entries that were refused.",
  aiAssignmentsGetAssignment:
    "The profile bound to the action, or an empty result when it has none of its own.",
  aiAssignmentsGetAllAssignments:
    "The scope's bindings as a map of action type to profile ID, or with `expand=profile` the envelope of the assigned profiles and the catalogue's counts. An action with no binding is absent.",
  aiAssignmentsCascadeProfileDelete: "Confirms no assignment points at the profile any more.",

  aiAttachmentsSaveFile: "The stored draft, whose ID links it to a message later.",
  aiAttachmentsSaveFilesMany: "The stored drafts, in the order they were sent.",
  aiAttachmentsGet: "The attachment, or a null body when no attachment has that ID.",
  aiAttachmentsGetMany:
    "The attachments, aligned by position with the IDs that were sent. A missing one leaves its " +
    "slot empty.",
  aiAttachmentsDelete:
    "Confirms the request was accepted, whether or not a draft was handed to the cleanup.",
  aiAttachmentsDeleteMany:
    "Confirms the request was accepted, whether or not any draft was handed to the cleanup.",
  aiAttachmentsLinkToMessage: "Confirms the attachments are now bound to the message.",
  aiAttachmentsGetSuggestedQuestions:
    "The form's starter questions when they are ready; otherwise the status says whether they " +
    "are still being generated or will never come.",

  aiContextGetContextFolders: "The Instructions rooms the caller can connect, grouped by account.",
  aiContextGetKnowledgeFolders: "The Knowledge rooms the caller can connect, grouped by account.",
  aiContextGetRoomSkills: "The skills of the room, frontmatter only.",
  aiContextGetRoomSkill: "The skill's Markdown file as a JSON string, its first 256 KiB.",

  aiQueueMessages:
    "The round took the messages. It stores each one where it next reads its queue, and none if its answer ends without a tool call, pauses for approval or is stopped before that.",

  aiEditorToolsList: "The tools the editor plugin may offer the model, four fields each.",
  aiEditorToolsCall:
    "The tool's output as a string. A tool that failed reports it inside that string.",

  aiExportTextToDocx:
    "Confirms the export was queued. The file arrives in the target folder later, announced by " +
    "a folder-modified socket event.",

  aiMetaGenerate:
    "The proposed fields, each with a name and the value found or null, the documents the proposal was read from, " +
    "and the entries that were left out with the reason for each.",

  aiMetaFill:
    "Whether it was a dry run, the entry's metadata, the values written or proposed, the fields left empty " +
    "with the reason for each, and the documents the values were read from.",

  aiSkillsGenerate:
    "The skill's title, its name and the whole Markdown file, frontmatter included; nothing is saved.",
  aiSkillsCreate: "The ID and the title of the new skill file.",
  aiSettingsGetPluginAgent: "Whether the caller is offered the plugin agent, as `{ available }`.",
  aiTemplatesList: "The agents, skill sets and knowledge bases of the catalog.",
  aiTemplatesInstall:
    "The new room of the template and, for an agent, the rooms made for its skill sets and knowledge bases.",

  aiOpenaiChatCompletions:
    "The provider's own response, relayed with its status and content type (a 5xx excepted).",
  aiOpenaiImagesGenerations:
    "The provider's own response, relayed with its status and content type (a 5xx excepted). For a Google profile, one picture as `b64_json`.",
  aiOpenaiImagesEdits:
    "The provider's image response or server-sent events. For a Google profile, one picture as `b64_json`. A failure after a keep-alive starts is delivered in the response body.",

  aiPreferencesGetDeepMode:
    "Whether deep mode is on, falling back to the configured default when the scope has no value " +
    "of its own.",
  aiPreferencesSetDeepMode: "Confirms the preference was stored.",
  aiPreferencesClearDeepMode:
    "Confirms the scope has no preference of its own and now inherits the default.",
  aiPreferencesIsDeepModeSet:
    "Whether the scope has a preference of its own, whichever way that preference is set.",
  aiPreferencesGetToolPermissionMode:
    "The mode in force for the scope, as a bare JSON string, falling back to `ask` when none " +
    "is stored.",
  aiPreferencesSetToolPermissionMode: "Confirms the preference was stored.",

  aiProfilesCreate:
    "The created profile in `profile`, by its listed fields and its `key`, with `success: true`. A refusal answers 400 with " +
    "`success: false` and the reason in `error`.",
  aiProfilesUpdate:
    "The profile as sent, by its listed fields and its `key`, in `profile`, with `success: true`. A refusal answers 400 with " +
    "`success: false` and the reason in `error`.",
  aiProfilesDelete: "Confirms the request was accepted, whether or not a profile was deleted.",
  aiProfilesList:
    "The portal's profiles by their listed fields; `key` is present for a portal administrator only.",
  aiProfilesGetById: "The profile, with its key and headers stripped.",
  aiProfilesListModels: "The models the profile's provider currently offers.",
  aiProfilesListProviderModels: "The models the endpoint offers for the supplied credentials.",
  aiProfilesTestConnection:
    "The outcome of the probe. A failed probe is reported here, not as a status.",

  aiPromptsCreate: "Whether the prompt was saved, with it in `prompt`.",
  aiPromptsUpdate: "Whether the prompt was updated, with the stored prompt in `prompt`.",
  aiPromptsMove: "Whether the prompt was moved, with the moved prompt in `prompt`.",
  aiPromptsDelete: "Confirms the request was accepted, whether or not a prompt was deleted.",
  aiPromptsList: "The prompts of the scope, newest first.",
  aiPromptsGetById: "The prompt, or an empty body when no prompt of the caller's has that ID.",
  aiPromptsCreateFolder: "Whether the folder was created, with it in `folder`.",
  aiPromptsRenameFolder: "Whether the folder was renamed, with the stored folder in `folder`.",
  aiPromptsDeleteFolder: "Confirms the folder and the prompts inside it are gone.",
  aiPromptsListFolders: "Every folder of the caller's library, newest first.",
  aiPromptsGetFolderById:
    "The folder, or an empty body when no folder of the caller's has that ID.",
  aiPromptsExport: "The whole library as a versioned bundle, ready to import.",
  aiPromptsImportBundle:
    "Whether the bundle was written, how many prompts it imported, and what was refused.",

  aiSettingsGet: "The portal's AI configuration and whether AI is usable at all.",
  aiSettingsGetVectorization: "The portal's vectorization settings.",
  aiSettingsSetVectorization: "The stored vectorization settings.",
  aiSettingsGetUser: "The calling user's AI settings.",
  aiSettingsSetUser: "The calling user's stored AI settings.",
  aiSettingsGetToolMode: "The calling user's tool permission mode, `{ mode }` under `response`.",
  aiSettingsSetToolMode:
    "The calling user's stored tool permission mode, `{ mode }` under `response`.",

  aiThreadsCreate: "The created thread.",
  aiThreadsOpenOrCreate:
    "The thread that was opened or created, with its prior messages. A created one carries the " +
    "generated title.",
  aiThreadsAppendUserMessage:
    "The stored message, under `messageId`, with the ID storage assigned to it in `messageId.id`.",
  aiThreadsTouch: "Confirms the thread's activity date moved forward.",
  aiThreadsRename: "Confirms the new title was stored.",
  aiThreadsDelete: "Confirms the thread and its messages are gone.",
  aiThreadsClearMessages: "Confirms the request was accepted. It does not mean the thread existed.",
  aiThreadsRegenerateTitle: "The newly generated title, already stored on the thread.",
  aiThreadsList: "The caller's threads, most recently edited first.",
  aiThreadsReadMessages: "The thread's messages, oldest first unless `direction` reversed them.",
  aiThreadsGetById: "The thread, without its messages.",
  aiThreadsGetMessageById: "The message.",
  aiThreadsUpdateMessage: "Confirms the replacement was stored.",
  aiThreadsDeleteMessage:
    "Confirms the request was accepted, whether or not a message was deleted.",

  aiToolsAddCustomServer: "Whether the server was registered, with the stored entry.",
  aiToolsUpdateCustomServer: "Whether the server was updated, with the stored entry.",
  aiToolsRemoveCustomServer:
    "Confirms the request was accepted, whether or not a registration was removed.",
  aiToolsGetCustomServer:
    "The stored configuration, empty for a system server and null when the name is not " +
    "registered.",
  aiToolsListCustomServers:
    "The scope's registrations as a map of name to configuration, system entries emptied and the " +
    "portal's built-in server left out.",
  aiToolsListSystemTools:
    "The scope's tools grouped by server type, the system group keys named in `system`, and the " +
    "reason a registered server delivered none in `errors`.",
  aiToolsReplaceAllCustomServers:
    "Whether the registry was replaced, with `errors` listing what was refused.",
  aiToolsSetDisabled: "Confirms the new disable list was stored for that server type.",
  aiToolsGetDisabled:
    "The switched-off tools as a map of server type to tool names. An absent type means nothing " +
    "is switched off for it.",
  aiToolsIsToolDisabled: "Whether that one tool is switched off in the scope.",
  aiToolsSetAllowAlways: "Confirms the always-allow list was updated.",
  aiToolsGetAllowAlways:
    "The tools that run without an approval pause. An empty list means every call needs approval.",
  aiToolsIsAllowAlways: "Whether that one tool runs without an approval pause.",

  aiVectorizationStartTask:
    "Confirms the indexing was queued. It carries no job handle, so there is nothing to poll.",

  aiWebSearchGetActiveConfig:
    "The configuration in force for the scope, with the provider key for a DocSpace admin only, or an empty result when " +
    "web search is not configured.",
  aiWebSearchIsConfigured: "Whether a web-search provider is stored for the scope.",
  aiWebSearchTestConnection:
    "The outcome of the probe. A failed probe is reported here, not as a status.",
  aiWebSearchConfigure: "The stored configuration, after the provider accepted it.",
  aiWebSearchSetActiveConfig: "Confirms the configuration was stored, unverified.",
  aiWebSearchClear: "Confirms the portal has no web-search configuration any more.",
  aiWebSearchPassthroughSearch:
    "The provider's own response, relayed verbatim with its status and content type.",
  aiWebSearchPassthroughContents:
    "The provider's own response, relayed verbatim with its status and content type.",
};

// The four proxy operations answer with the provider's body, byte for byte. Nothing
// here reshapes it, so the document says what it is rather than inventing a schema.
const PROVIDER_RELAY_SCHEMA: Json = {
  type: "object",
  description:
    "Relayed from the provider unchanged. The shape is the provider's, not this " +
    "service's, and it varies by provider and model.",
  additionalProperties: true,
};

// The success schema normally comes from the engine method's return type. These
// operations do not return what their engine method returns - the controller wraps
// it, replaces it, or relays somebody else's body - so the shape is declared here
// and wins over the generated one. Every entry was read off the controller.
const DOCUMENT_AGENT_ENVELOPE_SCHEMA: Json = {
  type: "object",
  properties: {
    response: {
      type: "object",
      description: "The document agent settings of the portal.",
      additionalProperties: true,
    },
    count: {
      type: "integer",
      description: "Envelope field from the internal service.",
      examples: [1],
    },
    status: {
      type: "integer",
      description: "Envelope status flag from the internal service.",
      examples: [0],
    },
    statusCode: {
      type: "integer",
      description: "HTTP status the internal service answered with.",
      examples: [200],
    },
  },
  required: ["response", "count", "status", "statusCode"],
  additionalProperties: true,
};

// What this service writes into a chat stream that failed after its headers were sent: the
// last line of the stream, in place of the engine's own closing event. The reason stays in the
// server log.
export const STREAM_ERROR_EVENT_COMPONENT = "AiStreamErrorEvent";
const STREAM_ERROR_EVENT_SCHEMA: Json = {
  type: "object",
  properties: {
    type: {
      type: "string",
      const: "error",
      description: "Marks the line as the failure of the stream.",
    },
    message: {
      type: "string",
      description: "A generic text; it never carries the cause.",
      examples: ["stream error"],
    },
  },
  required: ["type", "message"],
  additionalProperties: false,
};

const OPERATION_RESPONSE_SCHEMAS: Readonly<Record<string, Json>> = {
  // `get-all-assignments` answers one of two shapes, chosen by `expand=profile`.
  // The generated union is an `anyOf`; the two are exclusive (the expanded one
  // carries integer counts a string map cannot hold), so `oneOf` says it exactly.
  aiAssignmentsGetAllAssignments: {
    oneOf: [
      { $ref: "#/components/schemas/AiAssignmentsMap" },
      { $ref: "#/components/schemas/AiAssignmentsExpanded" },
    ],
  },

  // `res.json({ title })` - the engine returns the bare string, the controller wraps it.
  aiThreadsRegenerateTitle: {
    type: "object",
    properties: {
      title: {
        type: "string",
        description: "The regenerated thread title.",
        examples: ["Quarterly report review"],
      },
    },
    required: ["title"],
    additionalProperties: false,
  },

  // `res.json({ groups, errors, system })`: the engine's plain tool map is merged with
  // the registered custom servers, and the system server names are listed separately
  // so a client can tell the two apart.
  aiToolsListSystemTools: {
    type: "object",
    properties: {
      groups: {
        type: "object",
        description:
          "Tools by server name, covering both the host-configured system servers and " +
          "the custom MCP servers registered for this scope.",
        additionalProperties: {
          type: "array",
          items: { $ref: "#/components/schemas/AiMCPItem" },
        },
      },
      errors: {
        type: "object",
        description:
          "Why a registered custom server could not be reached, keyed by server name. " +
          "A server that answered is absent from this map.",
        additionalProperties: { type: "string" },
      },
      system: {
        type: "array",
        description:
          "Names of the host-configured system servers among the keys of `groups`; " +
          "everything else there was registered as a custom server.",
        items: { type: "string" },
      },
    },
    required: ["groups", "errors", "system"],
    additionalProperties: false,
  },

  // `res.json({ tools })` - flattened across servers, with the excluded ones dropped.
  aiEditorToolsList: {
    type: "object",
    properties: {
      tools: {
        type: "array",
        description: "The tools the editor may offer, flattened across every server.",
        items: {
          type: "object",
          properties: {
            name: {
              type: "string",
              description: "Tool name, as it is passed back to the call endpoint.",
              examples: ["docspace_search_files"],
            },
            description: {
              type: "string",
              description: "What the tool does, empty when the server declares nothing.",
            },
            inputSchema: {
              type: "object",
              description: "JSON Schema of the tool arguments.",
              additionalProperties: true,
            },
            requireApproval: {
              type: "boolean",
              description:
                "Whether the editor has to ask the user before running the tool. Read-only " +
                "operations arrive with this off.",
              examples: [true],
            },
          },
          required: ["name", "description", "inputSchema", "requireApproval"],
          additionalProperties: false,
        },
      },
      prompt: {
        type: "string",
        description:
          "The system-prompt fragment the DocSpace tools ship for this catalog - the one the " +
          "DocSpace chat appends to its own system prompt, such as the knowledge search's " +
          "instructions. Empty when the tools have none or it could not be read.",
      },
    },
    required: ["tools", "prompt"],
    additionalProperties: false,
  },

  // `res.json({ accepted: true })`; a round that cannot take the messages answers 409.
  aiQueueMessages: {
    type: "object",
    properties: {
      accepted: {
        type: "boolean",
        const: true,
        description: "The round took the messages; a round that cannot take them answers 409.",
      },
    },
    required: ["accepted"],
    additionalProperties: false,
  },

  // `res.json({ result })` - always a string: a non-string tool result is JSON-encoded
  // before it is sent, because the editor plugin relays it to the model verbatim.
  aiEditorToolsCall: {
    type: "object",
    properties: {
      result: {
        type: "string",
        description:
          "What the tool produced, as text. A structured result is JSON-encoded, and a " +
          "tool that failed reports its error here rather than through a status code.",
      },
    },
    required: ["result"],
    additionalProperties: false,
  },

  // Relayed from the .NET service with `raw: true`, so the DocSpace envelope is passed
  // through untouched. The method behind it returns no value, which is why the envelope
  // carries no `response`.
  aiVectorizationStartTask: {
    type: "object",
    properties: {
      count: {
        type: "integer",
        description: "Envelope field from the internal service; 0 for this operation.",
        examples: [0],
      },
      status: {
        type: "integer",
        description: "Envelope status flag from the internal service.",
        examples: [0],
      },
      statusCode: {
        type: "integer",
        description: "HTTP status the internal service answered with.",
        examples: [200],
      },
    },
    required: ["count", "status", "statusCode"],
    additionalProperties: true,
  },

  // Relayed from the .NET service with `raw: true`: the DocSpace envelope with the settings.
  aiSettingsGetDocumentAgent: DOCUMENT_AGENT_ENVELOPE_SCHEMA,
  aiSettingsSetDocumentAgent: DOCUMENT_AGENT_ENVELOPE_SCHEMA,

  aiOpenaiChatCompletions: PROVIDER_RELAY_SCHEMA,
  aiOpenaiImagesGenerations: PROVIDER_RELAY_SCHEMA,
  aiOpenaiImagesEdits: PROVIDER_RELAY_SCHEMA,
  aiWebSearchPassthroughSearch: PROVIDER_RELAY_SCHEMA,
  aiWebSearchPassthroughContents: PROVIDER_RELAY_SCHEMA,
};

// The OpenAI proxies report failures in OpenAI's own error envelope - including the
// ones this service raises itself, so that a client written against the OpenAI SDK
// can read them. Every other operation answers with `AiErrorResponse`.
const OPENAI_ERROR_SCHEMA: Json = {
  type: "object",
  properties: {
    error: {
      type: "object",
      properties: {
        message: { type: "string", description: "Human-readable description of the failure." },
        type: {
          type: "string",
          description: "OpenAI error class, for example `invalid_request_error`.",
          examples: ["invalid_request_error"],
        },
        code: {
          type: ["string", "null"],
          description: "Machine-readable code, when the provider supplies one.",
        },
        param: {
          type: ["string", "null"],
          description: "The request parameter at fault, when the failure names one.",
        },
      },
      required: ["message", "type"],
      additionalProperties: true,
    },
  },
  required: ["error"],
  additionalProperties: false,
};

// `listProviderModels` names the input at fault so the client can highlight it
// (Bug 83116), but only when it is the one rejecting a missing `providerType` or
// `baseUrl`. `AiErrorResponse` closes itself to extra properties, so that body needs
// a schema of its own.
const FIELD_ERROR_SCHEMA: Json = {
  type: "object",
  properties: {
    error: {
      type: "string",
      description: "The error message, ready to be shown to the caller.",
      examples: ["providerType required"],
    },
    field: {
      type: "string",
      description: "Name of the request field that was missing or rejected.",
      examples: ["providerType"],
    },
  },
  required: ["error", "field"],
  additionalProperties: false,
};

// Only the two missing-input checks name the field. The private-network rejection
// and a key the provider refused both answer with the plain error body, so the 400
// has to admit either shape.
const FIELD_OR_PLAIN_ERROR_SCHEMA: Json = {
  anyOf: [FIELD_ERROR_SCHEMA, ERROR_RESPONSE_REF],
};

// A refused engine mutation answers 4xx with the engine's own result -
// `{ success: false, error }`, the field named and `code` saying why - so a
// client reads a refusal the same way it reads a success. These routes also
// raise plain `AiErrorResponse` refusals of their own before the engine runs
// (a private-network URL, an inaccessible room), so their 4xx admit either.
const PROMPT_REFUSAL_SCHEMA: Json = { $ref: "#/components/schemas/AiPromptMutationResult" };
const FOLDER_REFUSAL_SCHEMA: Json = { $ref: "#/components/schemas/AiFolderMutationResult" };
const IMPORT_REFUSAL_SCHEMA: Json = { $ref: "#/components/schemas/AiImportResult" };
const PROFILE_OR_PLAIN_ERROR_SCHEMA: Json = {
  anyOf: [{ $ref: "#/components/schemas/AiProfileMutationResult" }, ERROR_RESPONSE_REF],
};
// The refusal of a round in an AI project whose model is gone: `code` lets the client tell it
// from any other 409.
const PROJECT_MODEL_ERROR_SCHEMA: Json = {
  type: "object",
  properties: {
    error: {
      type: "string",
      description: "The reason, ready to be shown to the caller.",
      examples: ["The model of this AI project is not available"],
    },
    code: {
      type: "string",
      description: "`projectModelUnavailable` for this refusal.",
      examples: ["projectModelUnavailable"],
    },
  },
  required: ["error"],
  additionalProperties: false,
};
const PROJECT_MODEL_ERRORS: Readonly<Record<string, Json>> = { "409": PROJECT_MODEL_ERROR_SCHEMA };

// A metadata route that could read none of the content says which entries it left out.
const SKIPPED_CONTENT_ERROR_SCHEMA: Json = {
  type: "object",
  properties: {
    error: {
      type: "string",
      description: "The reason, ready to be shown to the caller.",
      examples: ["None of the selected files could be read as text"],
    },
    skipped: {
      type: "array",
      description: "The entries that were left out, each with the reason.",
      items: {
        type: "object",
        properties: {
          id: { type: "string", description: "The id of the entry.", examples: ["42"] },
          title: { type: "string", description: "Its title, when it was read." },
          reason: {
            type: "string",
            description: "`unsupported`, `limit`, `forbidden`, `not_found`, `empty` or `failed`.",
            examples: ["unsupported"],
          },
        },
        required: ["id", "reason"],
        additionalProperties: false,
      },
    },
  },
  required: ["error", "skipped"],
  additionalProperties: false,
};

const WEB_SEARCH_OR_PLAIN_ERROR_SCHEMA: Json = {
  anyOf: [{ $ref: "#/components/schemas/AiWebSearchMutationResult" }, ERROR_RESPONSE_REF],
};

// A metadata route whose model round failed says how: `code` is the chat
// library's stable classification of the provider's answer (the same one the
// chat widget branches on) and `providerMessage` the provider's own words, so a
// client can tell an exhausted balance from a throttled key instead of showing
// "the request failed" for both. `AiErrorResponse` closes itself to extra
// properties, so the body needs a schema of its own.
const MODEL_CALL_ERROR_SCHEMA: Json = {
  type: "object",
  properties: {
    error: {
      type: "string",
      description: "Short reason, ready to be shown to the caller.",
      examples: ["The model provider refused the request for lack of credit"],
    },
    code: {
      type: "string",
      description:
        "Stable classification of the failure: `rate_limit`, `insufficient_funds`, `auth`, `model_not_found`, `timeout`, `network`, `bad_request`, `server`, `unknown`, or a provider-specific code relayed as it came.",
      examples: ["insufficient_funds"],
    },
    providerMessage: {
      type: "string",
      description:
        "The provider's own error message, cut to 500 characters. Absent when the failure never reached the provider, or was a timeout.",
      examples: ["402 Insufficient Balance"],
    },
  },
  required: ["error", "code"],
  additionalProperties: false,
};
// A 502 of these routes is the model call's failure, or the plain relay of a DocSpace service
// that failed before the model was called.
const MODEL_CALL_ERRORS: Readonly<Record<string, Json>> = {
  "402": MODEL_CALL_ERROR_SCHEMA,
  "429": MODEL_CALL_ERROR_SCHEMA,
  "502": { anyOf: [MODEL_CALL_ERROR_SCHEMA, ERROR_RESPONSE_REF] },
  "504": MODEL_CALL_ERROR_SCHEMA,
};
// A 422 names the entries left out when content could not be read, and is a plain refusal when
// there was nothing to work on.
const META_ERRORS: Readonly<Record<string, Json>> = {
  ...MODEL_CALL_ERRORS,
  "422": { anyOf: [SKIPPED_CONTENT_ERROR_SCHEMA, ERROR_RESPONSE_REF] },
};

// A room a template install made, as `skillSets`, `knowledgeBases` and the success answer name it.
const INSTALLED_ROOM_SCHEMA: Json = {
  type: "object",
  description: "A room the installation made.",
  properties: {
    templateId: {
      type: "string",
      description: "The id of the template the room was made from.",
      examples: ["skill-sets/contract-review"],
    },
    id: { type: "string", description: "The ID of the new room.", examples: ["101"] },
    title: { type: "string", description: "The title the room was created with." },
  },
  required: ["templateId", "id", "title"],
  additionalProperties: false,
};

// A template install whose step failed after the first room was made, or whose creation of a
// room (the first included) got an answer that leaves the room unknown, keeps that step's status
// and names the rooms that exist and the one that may (`templatesController.install`); a
// failure before that answers the plain `AiErrorResponse`.
const TEMPLATE_INSTALL_INCOMPLETE_SCHEMA: Json = {
  type: "object",
  properties: {
    error: {
      type: "string",
      description: "The reason phrase of the step that failed, as a plain refusal carries it.",
      examples: ["Internal Server Error"],
    },
    skillSets: {
      type: "array",
      description: "The Instructions rooms made before the failure, for skill sets.",
      items: INSTALLED_ROOM_SCHEMA,
    },
    knowledgeBases: {
      type: "array",
      description: "The Knowledge rooms made before the failure, for knowledge bases.",
      items: INSTALLED_ROOM_SCHEMA,
    },
    agent: {
      ...INSTALLED_ROOM_SCHEMA,
      description: "The agent's room, present when it was made and linking it to its rooms failed.",
    },
    unconfirmed: {
      type: "object",
      description:
        "The room whose creation got an answer that does not say whether it was made (a timeout, a dropped connection, a 5xx, a 2xx that names no room). It may exist in the portal under this title; its id is not known.",
      properties: {
        templateId: { type: "string", description: "The template the room was asked for." },
        title: { type: "string", description: "The title the room was asked with." },
      },
      required: ["templateId", "title"],
      additionalProperties: false,
    },
    warning: {
      type: "string",
      description:
        "`installIncomplete`: the rooms listed exist and were not undone, and the `unconfirmed` room may exist.",
      enum: ["installIncomplete"],
    },
  },
  required: ["error", "skillSets", "knowledgeBases", "warning"],
  additionalProperties: false,
};
const TEMPLATE_INSTALL_ERROR_SCHEMA: Json = {
  anyOf: [TEMPLATE_INSTALL_INCOMPLETE_SCHEMA, ERROR_RESPONSE_REF],
};

// operationId -> status code -> schema, with `*` standing for every code of that
// operation. Anything not listed answers with `AiErrorResponse`.
const OPERATION_ERROR_SCHEMAS: Readonly<Record<string, Readonly<Record<string, Json>>>> = {
  aiOpenaiChatCompletions: { "*": OPENAI_ERROR_SCHEMA },
  aiOpenaiImagesGenerations: { "*": OPENAI_ERROR_SCHEMA },
  aiOpenaiImagesEdits: { "*": OPENAI_ERROR_SCHEMA },
  aiProfilesListProviderModels: { "400": FIELD_OR_PLAIN_ERROR_SCHEMA },
  aiProfilesCreate: { "400": PROFILE_OR_PLAIN_ERROR_SCHEMA },
  aiProfilesUpdate: { "400": PROFILE_OR_PLAIN_ERROR_SCHEMA },
  aiPromptsCreate: {
    "400": PROMPT_REFUSAL_SCHEMA,
    "404": PROMPT_REFUSAL_SCHEMA,
    "409": PROMPT_REFUSAL_SCHEMA,
  },
  aiPromptsUpdate: {
    "400": PROMPT_REFUSAL_SCHEMA,
    "404": PROMPT_REFUSAL_SCHEMA,
    "409": PROMPT_REFUSAL_SCHEMA,
  },
  aiPromptsMove: {
    "400": PROMPT_REFUSAL_SCHEMA,
    "404": PROMPT_REFUSAL_SCHEMA,
    "409": PROMPT_REFUSAL_SCHEMA,
  },
  aiPromptsCreateFolder: {
    "400": FOLDER_REFUSAL_SCHEMA,
    "404": FOLDER_REFUSAL_SCHEMA,
    "409": FOLDER_REFUSAL_SCHEMA,
  },
  aiPromptsRenameFolder: {
    "400": FOLDER_REFUSAL_SCHEMA,
    "404": FOLDER_REFUSAL_SCHEMA,
    "409": FOLDER_REFUSAL_SCHEMA,
  },
  aiPromptsImportBundle: { "400": IMPORT_REFUSAL_SCHEMA, "409": IMPORT_REFUSAL_SCHEMA },
  aiWebSearchConfigure: { "400": WEB_SEARCH_OR_PLAIN_ERROR_SCHEMA },
  aiWebSearchTestConnection: { "400": WEB_SEARCH_OR_PLAIN_ERROR_SCHEMA },
  aiWebSearchSetActiveConfig: { "400": WEB_SEARCH_OR_PLAIN_ERROR_SCHEMA },
  aiMetaGenerate: META_ERRORS,
  aiMetaFill: META_ERRORS,
  aiSkillsGenerate: MODEL_CALL_ERRORS,
  aiSendWithStream: PROJECT_MODEL_ERRORS,
  aiSendWithStreamOpenAI: PROJECT_MODEL_ERRORS,
  aiRegenerateStream: PROJECT_MODEL_ERRORS,
  aiApproveToolCall: PROJECT_MODEL_ERRORS,
  aiDenyToolCall: PROJECT_MODEL_ERRORS,
  aiSend: PROJECT_MODEL_ERRORS,
  aiTemplatesInstall: {
    "400": TEMPLATE_INSTALL_ERROR_SCHEMA,
    "402": TEMPLATE_INSTALL_ERROR_SCHEMA,
    "403": TEMPLATE_INSTALL_ERROR_SCHEMA,
    "404": TEMPLATE_INSTALL_ERROR_SCHEMA,
    "413": TEMPLATE_INSTALL_ERROR_SCHEMA,
    "500": TEMPLATE_INSTALL_ERROR_SCHEMA,
    "502": TEMPLATE_INSTALL_ERROR_SCHEMA,
    "503": TEMPLATE_INSTALL_ERROR_SCHEMA,
  },
  aiWebSearchPassthroughSearch: { "400": FIELD_OR_PLAIN_ERROR_SCHEMA },
  aiWebSearchPassthroughContents: { "400": FIELD_OR_PLAIN_ERROR_SCHEMA },
};

function responseFor(operations: OperationSchemaLookup, operationId: string): Json {
  const declared = OPERATION_RESPONSE_SCHEMAS[operationId];
  const schema = declared ?? operations[operationId]?.response;
  if (operationId === "aiOpenaiImagesEdits") {
    return {
      description: SUCCESS_DESCRIPTIONS[operationId] ?? "Success.",
      content: {
        "application/json": { schema: PROVIDER_RELAY_SCHEMA },
        "text/event-stream": { schema: { type: "string" } },
      },
    };
  }
  const streaming = STREAMING_RESPONSES[operationId];
  if (streaming && schema !== undefined) {
    // The schema types a single streamed item; the media type frames the
    // stream. (A JSON `content` block would misrepresent the wire format.)
    // An NDJSON stream of chat events may end with this service's own error line.
    const item: Json =
      streaming.mediaType === "application/x-ndjson"
        ? {
            anyOf: [
              schema as Json,
              { $ref: `#/components/schemas/${STREAM_ERROR_EVENT_COMPONENT}` },
            ],
          }
        : (schema as Json);
    return {
      description: streaming.description,
      content: { [streaming.mediaType]: { schema: item } },
    };
  }
  const description = SUCCESS_DESCRIPTIONS[operationId] ?? "Success.";
  // No generated schema ⇒ a `void` engine method; every such controller
  // replies `{ success: true }`, so document that rather than a generic object.
  return schema === undefined
    ? jsonResponse(description, SUCCESS_RESPONSE_REF)
    : jsonResponse(description, schema as Json);
}

// The request schema normally comes from the engine method's parameters. These
// operations read the request themselves and expect a different shape, so what the
// controller actually parses is declared here and wins over the generated schema.
const OPERATION_REQUEST_SCHEMAS: Readonly<Record<string, Json>> = {
  aiOpenaiImagesEdits: {
    type: "object",
    required: ["multipartBase64", "contentType"],
    properties: {
      multipartBase64: { type: "string", contentEncoding: "base64", minLength: 4 },
      contentType: {
        type: "string",
        examples: ["multipart/form-data; boundary=editor-upload"],
      },
      model: {
        type: "string",
        description: "Not read by this service: the profile comes from the path.",
      },
      stream: {
        type: "boolean",
        default: false,
        description:
          "Whether a stream is asked for. The `stream` field of the form, when `true`, does it as well.",
      },
    },
  },
  // The controller takes the id as the body itself (a bare string), as its
  // `profileId` field or from the query; the named form is the one documented.
  aiAssignmentsCascadeProfileDelete: {
    type: "object",
    properties: {
      profileId: {
        type: "string",
        description:
          "The profile whose assignments are removed. May be sent as the `profileId` " +
          "query parameter instead of in the body.",
        examples: [EXAMPLE_IDS.profile],
      },
    },
    required: ["profileId"],
    additionalProperties: false,
  },

  // The controller reads `queueId` and `messages` and ignores anything else.
  aiQueueMessages: {
    type: "object",
    properties: {
      queueId: {
        type: "string",
        pattern: "^[A-Za-z0-9_-]{1,64}$",
        description:
          "The `queueId` of the running round's request: `send-with-stream`, " +
          "`approve-tool-call` or `deny-tool-call`.",
      },
      messages: {
        type: "array",
        minItems: 1,
        maxItems: 20,
        description:
          "The messages queued since the round's request left, oldest first. Each is a user " +
          "message with text or an attachment, at most 5 file and 5 image parts.",
        items: {
          type: "object",
          properties: {
            id: {
              type: "string",
              pattern: "^[A-Za-z0-9_-]{1,64}$",
              description:
                "The client id of the message: a message is taken once per id, and its " +
                "`user-message-stored` event carries it as `clientMessageId`.",
            },
            content: {
              description: "The message: a string, or an array of text, file and image parts.",
            },
          },
          required: ["id", "content"],
        },
      },
    },
    required: ["queueId", "messages"],
  },

  // The controller reads exactly these four keys and ignores anything else.
  aiEditorToolsCall: {
    type: "object",
    properties: {
      name: {
        type: "string",
        description:
          "Name of the tool to run, as listed by the tools endpoint. A name that is " +
          "unknown or excluded from the editor is rejected with 400.",
        examples: ["docspace_get_folder"],
      },
      arguments: {
        type: "object",
        description:
          "Arguments for the tool, shaped by that tool's own input schema. Treated as " +
          "empty when it is not an object.",
        additionalProperties: true,
        examples: [{ folderId: "1234" }],
      },
      entityId: {
        type: "string",
        description: "Room the call is scoped to. Left out for a portal-wide call.",
        examples: [EXAMPLE_IDS.room],
      },
      knowledgeRoomIds: {
        type: "array",
        description:
          "Knowledge rooms the editor's chat has connected, the same ones it passed to the " +
          "tools endpoint. They scope the knowledge search: without them that tool is not " +
          "known here and its call is rejected with 400. Values that are not positive " +
          "integer ids are skipped, duplicates count once, and only the first 20 are read.",
        items: { type: ["integer", "string"] },
        examples: [[1234, 1235]],
      },
    },
    required: ["name"],
    additionalProperties: false,
  },

  // The engine method takes the key as a required parameter, but the controller passes
  // an empty string when it is absent, so a caller may leave it out - a provider that
  // needs no key, or one whose key is already stored.
  aiProfilesListProviderModels: {
    type: "object",
    properties: {
      providerType: {
        $ref: "#/components/schemas/AiProviderType",
        description: "Provider whose catalog to list.",
      },
      baseUrl: {
        type: "string",
        description: "Provider API base URL.",
        examples: ["https://api.openai.com/v1"],
      },
      apiKey: {
        type: "string",
        description:
          "Provider API key. Omit it for a provider that needs none; the request is " +
          "then made without one.",
      },
    },
    required: ["providerType", "baseUrl"],
    additionalProperties: false,
  },

  // Relayed to the internal service as-is; that service expects the file identifiers.
  aiVectorizationStartTask: {
    type: "object",
    properties: {
      files: {
        type: "array",
        description: "Identifiers of the files to vectorize.",
        items: { type: "integer" },
        examples: [[1234, 1235]],
      },
    },
    required: ["files"],
    additionalProperties: false,
  },
};

// Request-body schemas promoted to named components, keyed by component name.
type RequestComponents = Record<string, Json>;

// A body with declared fields is published as the `<OperationId>Request`
// component, so the reference and the SDKs name it the way the .NET services
// name theirs (`CreateApiKeyRequestDto`) instead of the generator's
// `aiSend_request`. A bare string, array or free-form object stays inline -
// a component for it would be an empty model class - and only gets the same
// name for its parameter, in place of the generator's `body`/`request_body`.
// A body that already is a `$ref` keeps the referenced type's name, spelled
// out for the parameter too: the generator names it `body` when the type is
// an enum (`AiActionType`), which it treats as a primitive.
function requestBodyFor(
  operations: OperationSchemaLookup,
  operationId: string,
  requestComponents: RequestComponents,
): Json {
  const schema = (OPERATION_REQUEST_SCHEMAS[operationId] ??
    operations[operationId]?.request ??
    JSON_OBJECT_SCHEMA) as Json;
  if (operationId === "aiOpenaiImagesEdits") {
    const envelope = `${capitalize(operationId)}Request`;
    requestComponents[envelope] = schema;
    return {
      required: true,
      description: REQUEST_BODY_DOCS[operationId]?.description ?? "",
      content: {
        "application/json": { schema: { $ref: `#/components/schemas/${envelope}` } },
        "multipart/form-data": { schema: JSON_OBJECT_SCHEMA },
      },
    };
  }
  const body = jsonBody(schema, operationId);
  if (!isObject(schema) || !isObject(body)) {
    return body;
  }
  const ref = schema["$ref"];
  if (typeof ref === "string") {
    return { ...body, "x-codegen-request-body-name": ref.slice(ref.lastIndexOf("/") + 1) };
  }

  const name = `${capitalize(operationId)}Request`;
  const properties = schema["properties"];
  if (!isObject(properties) || Object.keys(properties).length === 0) {
    return { ...body, "x-codegen-request-body-name": name };
  }

  const content = body["content"];
  const media = isObject(content) ? content["application/json"] : undefined;
  const bodySchema = isObject(media) ? media["schema"] : undefined;
  if (bodySchema === undefined) {
    return body;
  }
  requestComponents[name] = bodySchema;
  return {
    ...body,
    content: { "application/json": { schema: { $ref: `#/components/schemas/${name}` } } },
  };
}

// Build the operation object for one engine route. GET routes expose their
// positional `params` as query parameters (matching the library's
// `ApiProvider`, which serializes GET args as `params[i]=value`); non-GET
// routes carry a JSON body.
function engineOperation(
  engine: EngineDoc,
  methodName: string,
  spec: RouteSpec,
  operations: OperationSchemaLookup,
  requestComponents: RequestComponents,
): Json {
  const isGet = spec.method === "GET";
  // lowerCamelCase, `ai`-scoped so it stays unique across engines and
  // does not clash with the .NET services' ids once merged. The `ai` engine
  // already carries the scope, so its ids are `aiSend`, not `aiAiSend`.
  const scope = engine.name === "ai" ? "ai" : `ai${capitalize(engine.name)}`;
  const operationId = `${scope}${capitalize(methodName)}`;
  const operation: Record<string, Json> = {
    tags: [tag(engine.tag)],
    operationId,
    summary: ENGINE_SUMMARIES[operationId] ?? humanize(methodName),
    ...(operationDescription(operationId) as object),
    responses: {
      [OPERATION_SUCCESS_CODES[operationId] ?? "200"]: responseFor(operations, operationId),
      "401": UNAUTHORIZED_RESPONSE,
      ...errorResponses(operationId, !isGet),
    },
  };
  if (isGet && spec.params && spec.params.length > 0) {
    operation["parameters"] = queryParameters(spec.params, operationId);
  }
  if (!isGet) {
    operation["requestBody"] = requestBodyFor(operations, operationId, requestComponents);
  }
  return operation;
}

// Query parameters of a custom route. Engine routes get theirs from
// `RouteSpec.params`, but a custom route has no such list, so a route that reads
// the query says so here. These carry their own types and prose because they are
// richer than the bare-name mechanism above.
const OPERATION_QUERY_PARAMS: Readonly<Record<string, readonly Json[]>> = {
  aiEditorToolsList: [
    {
      name: "entityId",
      in: "query",
      description: "Room the catalogue is scoped to. Left out for a portal-wide catalogue.",
      required: false,
      schema: { type: "string", examples: [EXAMPLE_IDS.room] },
    },
    {
      name: "knowledgeRoomIds",
      in: "query",
      description:
        "Knowledge rooms the editor's chat has connected, one parameter per room. With at " +
        "least one Knowledge room the caller can read, and vectorization set up on the " +
        "portal, the catalogue carries the knowledge search, scoped to those rooms. Values " +
        "that are not positive integer ids are skipped, duplicates count once, and only the " +
        "first 20 are read.",
      required: false,
      style: "form",
      explode: true,
      schema: { type: "array", items: { type: "integer" }, examples: [[1234, 1235]] },
    },
  ],
};

function customOperation(
  route: CustomRouteDoc,
  operations: OperationSchemaLookup,
  requestComponents: RequestComponents,
): Json {
  const operation: Record<string, Json> = {
    tags: [tag(route.tag)],
    operationId: route.operationId,
    summary: route.summary,
    ...(operationDescription(route.operationId) as object),
    responses: {
      [OPERATION_SUCCESS_CODES[route.operationId] ?? "200"]: responseFor(
        operations,
        route.operationId,
      ),
      "401": UNAUTHORIZED_RESPONSE,
      ...errorResponses(route.operationId, route.hasBody === true),
    },
  };
  const params: Json[] = [];
  if (route.pathParams && route.pathParams.length > 0) {
    params.push(...pathParameters(route.pathParams, route.operationId));
  }
  const query = OPERATION_QUERY_PARAMS[route.operationId];
  if (query) {
    params.push(...query);
  }
  if (params.length > 0) {
    operation["parameters"] = params;
  }
  if (route.hasBody) {
    operation["requestBody"] = requestBodyFor(operations, route.operationId, requestComponents);
  }
  return operation;
}

// Add an operation to `paths` under `path`+`method`, merging with any
// operation already registered for that path (different verbs share a
// path item object).
function addOperation(
  paths: Record<string, Json>,
  path: string,
  method: string,
  operation: Json,
): void {
  const item = (paths[path] as Record<string, Json>) ?? {};
  item[method.toLowerCase()] = operation;
  paths[path] = item;
}

/** Build the full OpenAPI 3.0 document for the service. */
export function buildOpenApiDocument(options: OpenApiOptions): OpenApiDocument {
  const { apiPrefix, engines, customRoutes, customTagDescriptions = {}, schemas } = options;
  const operations: OperationSchemaLookup = schemas?.operations ?? {};

  // Path keys are absolute: prefixed with the service's proxy route so both
  // the docs UI and clients show the full `/api/2.0/ai/...` URL.
  const key = (relative: string): string => `${apiPrefix}${relative}`;

  const paths: Record<string, Json> = {};
  const requestComponents: RequestComponents = {};

  for (const engine of engines) {
    for (const [methodName, spec] of Object.entries(engine.routes)) {
      // Engine `RouteSpec.path` is relative and prefix-less (`ai/send`).
      addOperation(
        paths,
        key(`/${spec.path}`),
        spec.method,
        engineOperation(engine, methodName, spec, operations, requestComponents),
      );
    }
  }

  for (const route of customRoutes) {
    addOperation(
      paths,
      key(route.path),
      route.method,
      customOperation(route, operations, requestComponents),
    );
  }

  // A promoted request body must not shadow a generated type of the same name.
  const sharedSchemas = schemas?.components ?? {};
  for (const name of Object.keys(requestComponents)) {
    if (name in sharedSchemas) {
      throw new Error(`Request body component "${name}" collides with a generated schema.`);
    }
  }

  // The `/health` and `/isLife` probes are intentionally left out of the
  // document: they are infrastructure endpoints (registered before the auth
  // gate) and not part of the public API surface. They remain served by the
  // app — this only hides them from the generated docs/SDKs.

  // `name` carries the full `AI / …` value (used by operations, the
  // `x-tagGroups` grouping and the URL slug); `x-displayName` is the short
  // label the docs UI shows in the sidebar (matching the .NET services).
  const tagEntry = (name: string, description: string): Json => ({
    name: tag(name),
    description,
    "x-displayName": name,
  });

  // Declared from the routes themselves rather than a hand-kept list: every
  // tag an operation carries must also appear in the document's global `tags`
  // (`operation-tag-defined`), and a custom route added with a brand-new tag
  // would otherwise silently emit an undeclared one.
  const engineTags = new Set(engines.map((e) => e.tag));
  const customTags = [...new Set(customRoutes.map((r) => r.tag))].filter((t) => !engineTags.has(t));

  // Sorted by name for `openapi-tags-alphabetical`, which compares with `String.localeCompare` -- the same
  // call is used here so the order is the rule's own, not an approximation of it. The locale is pinned:
  // with no second argument `localeCompare` uses the environment's default collation (OS-derived, so it
  // differs between developer machines and CI), which would make the emitted tag order machine-dependent.
  // `en` matches the language the document is written in. Note this puts `AI / AI` before `AI / Assignments`,
  // where a code-unit comparison would not. Sorting here rather than at the two sources keeps engine and
  // custom tags interleaved, and `x-tagGroups` below inherits the order.
  const tags: Json[] = [
    ...engines.map((e) => tagEntry(e.tag, e.description)),
    ...customTags.map((t) => tagEntry(t, customTagDescriptions[t] ?? `${t} operations.`)),
  ].sort((a, b) => (a as { name: string }).name.localeCompare((b as { name: string }).name, "en"));

  // Group every tag under a single "AI" heading in the merged reference
  // (a Redocly/Scalar extension; harmless for the standalone document).
  const tagGroup: Json = {
    name: TAG_GROUP,
    tags: (tags as Array<{ name: string }>).map((t) => t.name),
  };

  // Shared `{baseUrl}` server template (default empty = same origin),
  // matching the .NET service documents. Paths already carry the full
  // `/api/2.0/ai/...` route, so requests resolve to the proxied URL.
  // The description names the environment on purpose (`server-environment-described` in the
  // documentation tool's SDK/.spectral.yaml): `{baseUrl}` resolves to the customer's own portal,
  // so this is the public production surface. Kept identical to the .NET service documents so the
  // joiner sees one server, not two.
  const servers: Json = [
    {
      url: "{baseUrl}",
      description: "The production DocSpace portal, at the customer's own domain.",
      variables: { baseUrl: { default: "", description: "Default URL" } },
    },
  ];

  return {
    openapi: "3.1.1",
    info: {
      title: "ONLYOFFICE DocSpace AI Service API",
      version: "2.0",
      description:
        "HTTP API of the AI service. Requests are authenticated with the " +
        "DocSpace `asc_auth_key` session cookie or an `Authorization` header " +
        "and forwarded to the AI engine and the .NET AI integration service.",
      // Same support contact the .NET service documents declare, so the merged document is consistent.
      contact: {
        name: "API Support",
        email: "support@onlyoffice.com",
        url: "https://helpdesk.onlyoffice.com/hc/en-us",
      },
      // Same licence the .NET service documents declare, so the merged document is consistent.
      // `url` rather than the 3.1-only `identifier`: the two are mutually exclusive and the url is
      // what SDK generators and the api reference render.
      license: {
        name: "AGPL-3.0-only",
        url: "https://www.gnu.org/licenses/agpl-3.0.html",
      },
    },
    servers,
    // Applied to every operation unless overridden (health probes clear it).
    security: [{ cookieAuth: [] }, { bearerAuth: [] }],
    tags,
    "x-tagGroups": [tagGroup],
    paths,
    components: {
      securitySchemes: {
        cookieAuth: {
          type: "apiKey",
          in: "cookie",
          name: "asc_auth_key",
          description: "DocSpace session cookie sent by the browser.",
        },
        bearerAuth: {
          type: "http",
          scheme: "bearer",
          description: "Bearer token or API key for programmatic callers.",
        },
      },
      // Shared named types referenced by the inlined operation schemas, plus
      // the request bodies promoted to `<OperationId>Request`.
      schemas: {
        ...sharedSchemas,
        ...requestComponents,
        [STREAM_ERROR_EVENT_COMPONENT]: STREAM_ERROR_EVENT_SCHEMA,
      } as Json,
    },
  };
}

// Self-contained HTML for the Scalar API reference UI. The DocSpace .NET
// services expose their docs through Scalar too, so this keeps the AI
// service consistent. The script is loaded from the CDN; `specUrl` is the
// same-origin path to the generated document.
export function docsHtml(specUrl: string): string {
  return `<!doctype html>
<html>
  <head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>AI Service API</title>
  </head>
  <body>
    <script id="api-reference" data-url="${specUrl}"></script>
    <script src="https://cdn.jsdelivr.net/npm/@scalar/api-reference"></script>
  </body>
</html>
`;
}
