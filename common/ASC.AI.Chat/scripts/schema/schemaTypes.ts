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

/// <reference path="./shims.d.ts" />

// OpenAPI request/response type source. Each `Req_<operationId>` /
// `Res_<operationId>` alias names the concrete TypeScript type of an
// operation's JSON request body / response, derived from the
// `@onlyoffice/ai-chat` engine method signatures. The build-time emitter
// (`scripts/generate-openapi.ts`) runs `ts-json-schema-generator` over this
// file to turn these into JSON Schemas (with JSDoc descriptions) that back
// the OpenAPI document — replacing the generic `object` fallback.
//
// Conventions, mirroring the runtime controllers:
//   • Request body of a single-argument engine method is that argument's
//     type directly (see `unpackPositional`); a multi-argument method's body
//     is an object keyed by the engine parameter names.
//   • Responses unwrap the method's `Promise`; streaming methods
//     (`AsyncGenerator`) are typed by the streamed event.
//   • Some library key maps (`Partial<Record<ActionType, string>>`) are
//     simplified to `Record<string, ...>` — the generator does not expand
//     enum-keyed records, and the wire shape is a plain string-keyed object.
//   • `void`-returning methods declare no `Res_` alias.

import type {
  Profile,
  Thread,
  Prompt,
  PromptFolder,
  Model,
  Attachment,
  McpServerConfig,
  WebSearchConfig,
  ActionType,
  TMCPItem,
  ChatEvent,
  OpenAIStreamChunk,
  ProviderType,
  CreateProfileInput,
  ProfileMutationResult,
  CreatePromptInput,
  PromptMutationResult,
  FolderMutationResult,
  PromptBundle,
  ImportResult,
  ImportMode,
  OpenOrCreateResult,
  AssignmentMutationResult,
  BulkAssignmentResult,
  ResolvedAssignment,
  ToolsMutationResult,
  ToolsBulkResult,
  WebSearchMutationResult,
  ContextFolder,
  ContextRoomRef,
  KnowledgeRoomRef,
  FolderContextRef,
  RoomSkill,
} from "@onlyoffice/ai-chat/core";
import type { ThreadMessageLike } from "@assistant-ui/react";
import type { ByokKey, ByokKeyInput, ByokProvider } from "../../app/storage/byokKeysStorage.js";
import type { DocspaceProfile } from "../../app/storage/profilesStorage.js";

/* ------------------------------ Common --------------------------------- */

// Shared response envelopes, referenced by `openapi.ts` in place of the
// opaque generic-object fallback. Every mutating endpoint with no richer
// payload replies `{ success: true }` (see the controllers); every error
// (401 without a session, and the generic error handler) replies
// `{ error: <message> }`.

/** Generic success acknowledgement for mutations that return no data. */
export type SuccessResponse = {
  /** Always true — the mutation completed. */
  success: boolean;
};

/** Error body — a single human-readable message. */
export type ErrorResponse = {
  /** The error message, ready to be shown to the caller. */
  error: string;
};

/* ------------------------------- AI ------------------------------------ */

// The AI engine's own request inputs (`SendInput`, `SendStreamInput`, …)
// carry two non-serializable fields — `actionArgs.signal` (`AbortSignal`) and
// `actionArgs.fetch` (a provider `fetch` hook typed against DOM
// `RequestInfo`/`Response`) — that neither JSON Schema nor the generator can
// represent, and that never travel on the wire: the server injects the abort
// signal and provider fetch itself. Rather than import those library inputs
// directly (which collapse to `{}` under `skipTypeCheck`), the bodies below
// mirror their serializable wire subset. Streaming responses are typed by the
// streamed event (`ChatEvent` / `OpenAIStreamChunk`); the stream media type
// (ndjson / SSE) is applied per-operation in `openapi.ts`.

/**
 * Wire-serializable subset of the engine's `ActionArgs` — drops the
 * engine-injected `signal`/`fetch`; `profile`/`messages` are owned by the
 * engine and never sent by the caller.
 */
/** Provider-neutral extended-thinking depth. `off` disables thinking where the model allows it. */
export type AiReasoningLevel = "off" | "low" | "medium" | "high" | "max";

/** How a tool call the model makes is approved: ask every time, auto-approve opted-out tools, or allow all. */
export type AiChatToolPermissionMode = "ask" | "auto" | "allow";
/**
 * Which disabled tool list a read or write addresses: the caller's own
 * (`user`, what an absent value means) or the one an administrator keeps for
 * everyone (`tenant`), which every user's reads fold in.
 */
export type AiChatToolPrefsScope = "user" | "tenant";

export type AiActionArgs = {
  /** Extra tools offered to the model for this request. */
  tools?: TMCPItem[];
  /** Legacy extended-thinking switch; stands for `medium`. `reasoningLevel` wins when both are set. */
  isReasoning?: boolean;
  /** Depth of extended thinking for the round; providers clamp it to what the model accepts. */
  reasoningLevel?: AiReasoningLevel;
  /** Override the action's baked-in system prompt (replace or append). */
  prompt?: { mode: "replace" | "append"; text: string };
  /**
   * Usage notes of the MCP servers the caller holds the connection to, keyed by
   * server type; folded into the system prompt as advisory text.
   */
  toolInstructions?: Record<string, string>;
  /**
   * Instructions rooms connected to the chat as context, each with the
   * skills the round may use.
   */
  contextRooms?: ContextRoomRef[];
  /**
   * Knowledge rooms connected to the chat; the knowledge search tool of
   * the round is limited to them. Each `id` has to be a DocSpace room id.
   * The first 20 distinct ids are used and any further entry is ignored.
   */
  knowledgeRooms?: KnowledgeRoomRef[];
  /**
   * A single knowledge room, as an older client sends it. Read only when
   * `knowledgeRooms` is absent; send `knowledgeRooms` instead.
   *
   * @deprecated
   */
  knowledgeRoom?: KnowledgeRoomRef;
  /**
   * The folders and rooms connected to the chat as the round's data sources.
   * Each is read again under the caller's credentials, so only its `id` is
   * trusted; one that is gone or that the caller cannot read is left out.
   * The first 20 distinct ids are used and any further entry is ignored.
   */
  folderContexts?: FolderContextRef[];
  /**
   * A single data source, as an older client sends it. Read as a list of one
   * when `folderContexts` is absent; send `folderContexts` instead.
   *
   * @deprecated
   */
  folderContext?: FolderContextRef;
  /**
   * The entry the round is attributed to. A hint, resolved against the
   * caller's own access.
   */
  entityId?: string;
};

export type Req_aiSend = {
  /** Which AI action to run — selects the assignment slot and action. */
  actionType: ActionType;
  /** The user turn to send. */
  userMessage: ThreadMessageLike;
  /** Per-request options of the round: extra tools, reasoning, a prompt override and the connected context. */
  actionArgs?: AiActionArgs;
  /** Optional entity (room) scope for profile resolution. */
  entityId?: string;
  /**
   * The folder or room the user is in. Tools run against it and the model is
   * told it is the user's location; falls back to `entityId` when omitted.
   */
  contextEntityId?: string;
};
export type Res_aiSend = ThreadMessageLike;

export type Req_aiSendCustom = {
  /** Stream the reply (ndjson) when true, else return a single message. */
  isStream: boolean;
  /** Caller-supplied system prompt for this one-turn call. */
  systemPrompt: string;
  userMessage: ThreadMessageLike;
  /** Per-request options of the round: extra tools, reasoning, a prompt override and the connected context. */
  actionArgs?: AiActionArgs;
  /**
   * Profile to run this call on. When omitted, or when no profile has this
   * id, the `Default` assignment is used.
   */
  profileId?: string;
};
/**
 * One-shot mode (`isStream: false`) returns the assistant message shown here;
 * streaming mode instead emits a newline-delimited `ChatEvent` stream.
 */
export type Res_aiSendCustom = ThreadMessageLike;

/**
 * Shared body of the two streaming send endpoints (`sendWithStream` and its
 * OpenAI-framed twin) — the `Chat` action is implied, so there is no
 * `actionType`.
 */
export type AiSendStreamBody = {
  /** Target thread; a new one is created (with an auto title) when omitted. */
  threadId?: string;
  /** The user turn to send. */
  userMessage: ThreadMessageLike;
  /** Per-request options of the round: extra tools, reasoning, a prompt override and the connected context. */
  actionArgs?: AiActionArgs;
  /** Optional entity (room) scope for profile resolution. */
  entityId?: string;
  /**
   * The folder or room the user is in. Tools run against it and the model is
   * told it is the user's location; falls back to `entityId` when omitted.
   */
  contextEntityId?: string;
  /** Session-level profile override for this request only. */
  profileId?: string;
  /**
   * The messages the user queued while a reply ran, as they stood when this
   * request left, oldest first. Each is a user message with a client `id` of 1
   * to 64 letters, digits, `-` or `_`, and text or an attachment within the
   * limit. The round stores them right after its user message; a bare round, or
   * one with a `seedCall`, reads none.
   *
   * @maxItems 20
   */
  queuedMessages?: ThreadMessageLike[];
  /**
   * Names the round for `POST api/2.0/ai/ai/queue-messages`, which hands it the
   * messages the user queues while it runs. Opens no queue in a bare round, nor
   * on `send-with-stream-openai`, whose stream reports no stored user message.
   *
   * @pattern ^[A-Za-z0-9_-]{1,64}$
   */
  queueId?: string;
};

export type Req_aiSendWithStream = AiSendStreamBody;
export type Res_aiSendWithStream = ChatEvent;

export type Req_aiSendWithStreamOpenAI = AiSendStreamBody;
export type Res_aiSendWithStreamOpenAI = OpenAIStreamChunk;

export type Req_aiRegenerateStream = {
  /** Target thread (must already exist). */
  threadId: string;
  /**
   * The user message to re-roll from: everything stored after it is deleted.
   * When omitted, or no longer in the thread, the last user message is used.
   */
  messageId?: string;
  /**
   * How many messages from the start of the thread to keep, used when
   * `messageId` does not resolve. The message at `keepCount - 1` has to be a
   * user message; otherwise the value is ignored.
   *
   * @asType integer
   */
  keepCount?: number;
  /**
   * The thread length the caller saw when it computed `keepCount`. When it
   * differs from the stored length, `keepCount` is discarded and the last
   * user message is used instead.
   *
   * @asType integer
   */
  expectedLength?: number;
  /** Per-request options of the round: extra tools, reasoning, a prompt override and the connected context. */
  actionArgs?: AiActionArgs;
  /** Optional entity (room) scope for profile resolution. */
  entityId?: string;
  /**
   * The folder or room the user is in. Tools run against it and the model is
   * told it is the user's location; falls back to `entityId` when omitted.
   */
  contextEntityId?: string;
  /** Session-level profile override for this request only. */
  profileId?: string;
};
export type Res_aiRegenerateStream = ChatEvent;

/**
 * Identifies a pending tool call to resume — mirrors the library
 * `ToolCallData` (its serializable fields).
 */
export type AiToolCallData = {
  /** Thread the assistant message belongs to. */
  threadId: string;
  /** Storage id of the assistant message holding the tool call. */
  messageId: string;
  /** Index of the tool-call content part inside `message.content`. */
  idx: number;
  /**
   * A copy of the assistant message as it was when the tool call surfaced.
   * Optional and ignored: the round resumes from the stored message. Leave it
   * out - a long conversation's copy can push the body past the size limit.
   */
  message?: ThreadMessageLike;
  /** Per-request options of the round: extra tools, reasoning, a prompt override and the connected context. */
  actionArgs?: AiActionArgs;
  /** Optional entity (room) scope for profile resolution. */
  entityId?: string;
  /**
   * The folder or room the user is in. Tools run against it and the model is
   * told it is the user's location; falls back to `entityId` when omitted.
   */
  contextEntityId?: string;
  /** Session-level profile override for this request only. */
  profileId?: string;
  /**
   * The messages the user queued while the reply ran, as they stood when this
   * request left, oldest first. Each is a user message with a client `id` of 1
   * to 64 letters, digits, `-` or `_`, and text or an attachment within the
   * limit. The round stores them once every tool call of the answer has its
   * result; an approve resumed with `bare` set reads none (a deny has no bare
   * round).
   *
   * @maxItems 20
   */
  queuedMessages?: ThreadMessageLike[];
  /**
   * Names the round for `POST api/2.0/ai/ai/queue-messages`, which hands it the
   * messages the user queues while it runs. Opens no queue in an approve
   * resumed with `bare` set.
   *
   * @pattern ^[A-Za-z0-9_-]{1,64}$
   */
  queueId?: string;
};

export type Req_aiApproveToolCall = AiToolCallData & {
  /** Final result of the tool call, as the model should see it. */
  result: unknown;
  /** Persist auto-approve for this tool's name. */
  allowAlways?: boolean;
};
export type Res_aiApproveToolCall = ChatEvent;

export type Req_aiDenyToolCall = AiToolCallData;
export type Res_aiDenyToolCall = ChatEvent;

/* --------------------------- Assignments ------------------------------- */

export type Res_aiAssignmentsResolveForAction = ResolvedAssignment;
export type Res_aiAssignmentsTryResolveForAction = ResolvedAssignment | null;
export type Req_aiAssignmentsAssign = {
  /** Action the assignment applies to. */
  actionType: ActionType;
  /** Profile id to bind. */
  profileId: string;
};
export type Res_aiAssignmentsAssign = AssignmentMutationResult;
export type Req_aiAssignmentsUnassign = ActionType;
export type Req_aiAssignmentsBulkAssign = Record<string, string>;
export type Res_aiAssignmentsBulkAssign = BulkAssignmentResult;
export type Res_aiAssignmentsGetAssignment = string | null;
/**
 * Every action-to-profile binding of the scope: the action type is the key, the
 * bound profile's id the value. An action with no binding is absent.
 */
export type AiAssignmentsMap = Record<string, string>;
/**
 * The bindings with `expand=profile`: the bound profiles themselves, plus how
 * many profiles the portal has, so a chat can start on this one read.
 */
export type AiAssignmentsExpanded = {
  /**
   * The bound profiles keyed by action type, as `GET api/2.0/ai/profiles/list`
   * describes them. A binding whose profile no longer exists is left out.
   */
  assignments: Record<string, DocspaceProfile>;
  /**
   * How many profiles the portal has.
   *
   * @asType integer
   */
  profilesTotal: number;
  /**
   * How many of those profiles can chat; a profile without declared
   * capabilities counts as one that can.
   *
   * @asType integer
   */
  chatProfilesTotal: number;
};
export type Res_aiAssignmentsGetAllAssignments = AiAssignmentsMap | AiAssignmentsExpanded;
export type Req_aiAssignmentsCascadeProfileDelete = string;

/* ---------------------------- Attachments ------------------------------ */

/** A file attachment draft to persist. */
type SaveFileInput = {
  /** Storage path/key of the file. */
  path: string;
  /** File contents. */
  content: string;
  /** File type discriminator. */
  type: number;
  /** Optional display title. */
  title?: string;
};
export type Req_aiAttachmentsSaveFile = {
  input: SaveFileInput;
  /** Optional entity (room) scope. */
  entityId?: string;
};
export type Res_aiAttachmentsSaveFile = Attachment;
export type Req_aiAttachmentsSaveFilesMany = {
  inputs: SaveFileInput[];
  entityId?: string;
};
export type Res_aiAttachmentsSaveFilesMany = Attachment[];
export type Req_aiAttachmentsGet = string;
export type Res_aiAttachmentsGet = Attachment | null;
export type Req_aiAttachmentsGetMany = string[];
export type Res_aiAttachmentsGetMany = (Attachment | null)[];
export type Req_aiAttachmentsDelete = string;
export type Req_aiAttachmentsDeleteMany = string[];
export type Req_aiAttachmentsGetSuggestedQuestions = string;
/** A starter question proposed for an attached form. */
export type AiSuggestedQuestion = {
  /** The question as it is shown to the user. */
  question: string;
  /** The prompt sent to the chat when the user picks the question. */
  prompt: string;
};
/** The starter questions of an attached form, and whether they are ready. */
export type AiSuggestedQuestionsResult = {
  /**
   * `ready` - the questions are there; `pending` - they are being generated
   * and arrive over the socket, ask again later; `unavailable` - the
   * attachment is not a form that can have any.
   */
  status: "ready" | "pending" | "unavailable";
  /** The questions; empty unless `status` is `ready`. */
  questions: AiSuggestedQuestion[];
};
export type Res_aiAttachmentsGetSuggestedQuestions = AiSuggestedQuestionsResult;

export type Req_aiAttachmentsLinkToMessage = {
  /** Attachment ids to bind. */
  ids: string[];
  /** Owning message id. */
  messageId: string;
  /** Owning thread id. */
  threadId: string;
};

/* ------------------------------ Context -------------------------------- */

export type Res_aiContextGetContextFolders = ContextFolder[];
export type Res_aiContextGetKnowledgeFolders = ContextFolder[];
export type Res_aiContextGetRoomSkills = RoomSkill[];
/** The skill's whole Markdown file. */
export type Res_aiContextGetRoomSkill = string;

/* ---------------------------- Preferences ------------------------------ */

export type Res_aiPreferencesGetDeepMode = boolean;
export type Req_aiPreferencesSetDeepMode = {
  /** New deep-mode value. */
  value: boolean;
  entityId?: string;
};
export type Req_aiPreferencesClearDeepMode = string;
export type Res_aiPreferencesIsDeepModeSet = boolean;
export type Res_aiPreferencesGetReasoningLevel = AiReasoningLevel;
export type Req_aiPreferencesSetReasoningLevel = {
  /** New extended-thinking depth; `off` turns deep mode off. */
  value: AiReasoningLevel;
  entityId?: string;
};
export type Res_aiPreferencesGetToolPermissionMode = AiChatToolPermissionMode;
export type Req_aiPreferencesSetToolPermissionMode = {
  /** New tool permission mode. */
  value: AiChatToolPermissionMode;
  entityId?: string;
};

/* ------------------------------ Profiles ------------------------------- */

export type Req_aiProfilesCreate = CreateProfileInput;
export type Res_aiProfilesCreate = ProfileMutationResult;
export type Req_aiProfilesUpdate = Profile;
export type Res_aiProfilesUpdate = ProfileMutationResult;
export type Req_aiProfilesDelete = string;
export type Res_aiProfilesListModels = Model[];
export type Req_aiProfilesListProviderModels = {
  /** Provider whose catalog to list. */
  providerType: ProviderType;
  /** Provider API base URL. */
  baseUrl: string;
  /** Provider API key. */
  apiKey: string;
};
export type Res_aiProfilesListProviderModels = Model[];
export type Req_aiProfilesTestConnection = string;
export type Res_aiProfilesTestConnection =
  | true
  | {
      /** The field of the profile the provider refused, when the engine can tell. */
      field?: string;
      /** Why the test failed. */
      message?: string;
    };
// `key` and `headers` are stripped from the HTTP response (Bug 82821) —
// see profilesController.getById.
export type Res_aiProfilesGetById = Omit<DocspaceProfile, "key" | "headers">;
export type Res_aiProfilesList = DocspaceProfile[];

/* -------------------------------- BYOK --------------------------------- */

export type Res_aiByokKeysList = ByokKey[];
export type Res_aiByokProviders = ByokProvider[];
export type Req_aiByokKeysSet = ByokKeyInput;
export type Res_aiByokKeysSet = ByokKey;

/* ------------------------------- Prompts ------------------------------- */

export type Req_aiPromptsCreate = CreatePromptInput;
export type Res_aiPromptsCreate = PromptMutationResult;
export type Req_aiPromptsUpdate = {
  /** Prompt id to update. */
  id: string;
  /** Fields to change. */
  updates: {
    name?: string;
    text?: string;
    folderId?: string | null;
  };
};
export type Res_aiPromptsUpdate = PromptMutationResult;
export type Req_aiPromptsMove = {
  /** Prompt id to move. */
  id: string;
  /** Target folder id, or `null` for root. */
  folderId: string | null;
};
export type Res_aiPromptsMove = PromptMutationResult;
export type Req_aiPromptsDelete = string;
export type Res_aiPromptsList = Prompt[];
export type Req_aiPromptsCreateFolder = string;
export type Res_aiPromptsCreateFolder = FolderMutationResult;
export type Req_aiPromptsRenameFolder = {
  /** Folder id to rename. */
  id: string;
  /** New folder name. */
  name: string;
};
export type Res_aiPromptsRenameFolder = FolderMutationResult;
export type Req_aiPromptsDeleteFolder = string;
export type Res_aiPromptsListFolders = PromptFolder[];
export type Res_aiPromptsExport = PromptBundle;
export type Req_aiPromptsImportBundle = {
  /** Bundle to restore. */
  bundle: PromptBundle;
  /** Import options. */
  options?: { mode?: ImportMode };
};
export type Res_aiPromptsImportBundle = ImportResult;
export type Res_aiPromptsGetById = Prompt | null;
export type Res_aiPromptsGetFolderById = PromptFolder | null;

/* ------------------------------- Threads ------------------------------- */

export type Req_aiThreadsCreate = {
  /** Thread title. */
  title: string;
  /** Optional profile to bind. */
  profileId?: string;
  /** Optional entity (room) scope. */
  entityId?: string;
};
export type Res_aiThreadsCreate = Thread;
// Mirrored by hand instead of aliasing the lib's OpenOrCreateInput: its
// `entityMeta` is Pick<ActionArgs, ...>, and resolving ActionArgs drags the
// DOM-typed ProviderFetch function type into the schema graph, which
// ts-json-schema-generator cannot parse. Field set must track the lib type.
export type Req_aiThreadsOpenOrCreate = {
  threadId?: string;
  /** Profile the title generation runs on. */
  profile: Profile;
  profileId: string;
  /** First user message a fresh thread derives its title from. */
  firstMessage: ThreadMessageLike;
  /** Opaque scope token persisted on a freshly created thread. */
  entityId?: string;
  /**
   * Optional entity hint (lib 0.5.64): only `entityId` is read; the source
   * (`source_id` / `source_type` / `source_title`) is re-resolved server-side
   * before reaching the provider as metadata.
   */
  entityMeta?: { entityId?: string; entityTitle?: string };
};
export type Res_aiThreadsOpenOrCreate = OpenOrCreateResult;
export type Req_aiThreadsAppendUserMessage = {
  threadId: string;
  /** Message to persist (id/createdAt are storage-assigned). */
  message: ThreadMessageLike;
  profileId?: string;
};
export type Res_aiThreadsAppendUserMessage = {
  /**
   * The stored message itself - with its storage-assigned `id` and
   * `createdAt` - despite the field name, which is kept for the clients that
   * already read it. The message ID is `messageId.id`.
   */
  messageId: ThreadMessageLike;
};
export type Req_aiThreadsTouch = {
  threadId: string;
  profileId?: string;
};
export type Req_aiThreadsRename = {
  threadId: string;
  /** New thread title. */
  title: string;
};
export type Req_aiThreadsDelete = string;
export type Req_aiThreadsClearMessages = string;
export type Req_aiThreadsRegenerateTitle = {
  threadId: string;
  /** Profile used to regenerate the title. */
  profile: Profile;
  /**
   * Optional entity hint (lib 0.5.64): only `entityId` is read; the source
   * (`source_id` / `source_type` / `source_title`) is re-resolved server-side
   * before reaching the provider as metadata.
   */
  entityMeta?: { entityId?: string; entityTitle?: string };
};
export type Res_aiThreadsRegenerateTitle = string;
export type Res_aiThreadsList = Thread[];
export type Res_aiThreadsReadMessages = ThreadMessageLike[];
export type Res_aiThreadsGetById = Thread | null;
export type Res_aiThreadsGetMessageById = ThreadMessageLike | null;
export type Req_aiThreadsUpdateMessage = {
  messageId: string;
  /** Replacement message content. */
  message: ThreadMessageLike;
};
export type Req_aiThreadsDeleteMessage = string;

/* -------------------------------- Tools -------------------------------- */

export type Req_aiToolsAddCustomServer = {
  /** Server name (unique within scope). */
  name: string;
  /** Server transport configuration. */
  config: McpServerConfig;
  entityId?: string;
};
export type Res_aiToolsAddCustomServer = ToolsMutationResult;
export type Req_aiToolsUpdateCustomServer = {
  name: string;
  config: McpServerConfig;
  entityId?: string;
};
export type Res_aiToolsUpdateCustomServer = ToolsMutationResult;
export type Req_aiToolsRemoveCustomServer = {
  name: string;
  entityId?: string;
};
export type Res_aiToolsGetCustomServer = McpServerConfig | null;
export type Res_aiToolsListCustomServers = Record<string, McpServerConfig>;
export type Res_aiToolsListSystemTools = Record<string, TMCPItem[]>;
export type Req_aiToolsReplaceAllCustomServers = {
  /** Full replacement set, keyed by server name. */
  map: Record<string, McpServerConfig>;
  entityId?: string;
};
export type Res_aiToolsReplaceAllCustomServers = ToolsBulkResult;
export type Req_aiToolsSetDisabled = {
  serverType: string;
  /** Tool names to disable. */
  toolNames: string[];
  entityId?: string;
  /** The list the write lands in; omitted means the caller's own. */
  scope?: AiChatToolPrefsScope;
};
export type Res_aiToolsGetDisabled = Record<string, string[]>;
export type Res_aiToolsIsToolDisabled = boolean;
export type Req_aiToolsSetAllowAlways = {
  serverType: string;
  toolName: string;
  /** Whether the tool is always allowed. */
  value: boolean;
  entityId?: string;
};
export type Res_aiToolsGetAllowAlways = string[];
export type Res_aiToolsIsAllowAlways = boolean;

/* ----------------------------- Web search ------------------------------ */

export type Res_aiWebSearchGetActiveConfig = WebSearchConfig | null;
export type Res_aiWebSearchIsConfigured = boolean;
export type Req_aiWebSearchTestConnection = WebSearchConfig;
export type Res_aiWebSearchTestConnection =
  | true
  | {
      /** The field of the configuration the provider refused, when the engine can tell. */
      field?: string;
      /** Why the test failed. */
      message?: string;
    };
export type Req_aiWebSearchConfigure = {
  config: WebSearchConfig;
  entityId?: string;
};
export type Res_aiWebSearchConfigure = WebSearchMutationResult;
export type Req_aiWebSearchSetActiveConfig = {
  config: WebSearchConfig;
  entityId?: string;
};
export type Req_aiWebSearchClear = string;

/* --------------------- Custom routes (export) ------------------------- */

export type Req_aiExportTextToDocx = {
  /** Document title (also the file name). */
  title: string;
  /** Markdown content to convert. */
  content: string;
  /** Target folder id (int or string). */
  folderId: string | number;
  /**
   * Output format: `Docx` (the default when omitted), `Pdf`, or `Md`, which
   * stores the markdown verbatim instead of converting it.
   */
  format?: "Docx" | "Pdf" | "Md";
};
/** Accepted-for-processing acknowledgement (conversion is asynchronous). */
export type Res_aiExportTextToDocx = { success: boolean };

export type Req_aiMetaGenerate = {
  /** The entry's table. Only `file` for now: a folder or a room answers 400. */
  kind: "file";
  /** The entry's integer id. */
  id: string | number;
  /** What kind of metadata fields the caller is interested in; a hint for the model. */
  prompt?: string;
};
export type Res_aiMetaGenerate = {
  /** The proposed custom metadata fields with the values the text supports. */
  fields: {
    /** Field name, at most 255 characters. */
    name: string;
    /** The value found in the documents, or null when the text does not state one. */
    value: string | null;
  }[];
  /** The documents the proposal was read from. */
  sources: {
    id: string;
    title: string;
    /** Whether the document was cut to fit the model's budget. */
    truncated: boolean;
  }[];
  /** The entries that were left out, with the reason for each. */
  skipped: {
    id: string;
    title?: string;
    reason: "unsupported" | "limit" | "forbidden" | "not_found" | "empty" | "failed";
  }[];
};

/* --------------------- Custom routes (skills) ------------------------- */

export type Req_aiSkillsGenerate = {
  /** The integer id of the Instructions room the skill is written for. */
  destId: string | number;
  /**
   * The skill's title, at most 64 characters; its kebab-case form is the
   * skill's name. Optional: the model titles the skill when it is absent
   * or empty.
   */
  title?: string;
  /** What the skill should do, at most 2000 characters; a specification for the model. */
  description: string;
};
export type Res_aiSkillsGenerate = {
  /** The skill's title: the one given, or the one the model chose. */
  title: string;
  /** The skill's name as written in the frontmatter; the file is saved as `<name>.md`. */
  name: string;
  /** The whole Markdown file, frontmatter included. Nothing is saved. */
  content: string;
};

export type Req_aiSkillsCreate = {
  /** The integer id of the Instructions room the skill is created in. */
  destId: string | number;
  /** The file's title without the extension, at most 165 characters, with a letter or a digit. */
  title: string;
};
export type Res_aiSkillsCreate = {
  /** The ID of the new skill file. */
  id: string;
  /** The title the file was saved under, extension included. */
  title: string;
};

/** A skill set or a knowledge base of the catalog. */
type TemplateSource = {
  /** The template's id: its path in the catalog. */
  id: string;
  kind: "skillSet" | "knowledgeBase";
  name: string;
  description: string;
  /** The category the template is listed under. */
  category: string;
  /** The colour the room is drawn in, six hexadecimal digits without `#`, as `POST api/2.0/files/rooms` takes it. */
  color?: string;
  /** The id of the built-in room cover drawn on the room, one of `GET api/2.0/files/rooms/covers`. */
  cover?: string;
  /** The names of the files the template holds, in the order they are uploaded. */
  files: string[];
};
/** An agent of the catalog. */
type TemplateAgent = {
  /** The template's id: its path in the catalog. */
  id: string;
  kind: "agent";
  name: string;
  description: string;
  /** The category the template is listed under. */
  category: string;
  /** The colour the room is drawn in, six hexadecimal digits without `#`, as `POST api/2.0/files/rooms` takes it. */
  color?: string;
  /** The id of the built-in room cover drawn on the room, one of `GET api/2.0/files/rooms/covers`. */
  cover?: string;
  /** The agent's instructions to the chat. */
  instructions: string;
  /** The ids of the skill set templates the agent is linked to. */
  skills: string[];
  /** The ids of the knowledge base templates the agent is linked to. */
  knowledges: string[];
};
/** A room an installation made. */
type TemplateRoom = {
  /** The id of the template the room was made from. */
  templateId: string;
  /** The ID of the new room. */
  id: string;
  /** The title the room was created with. */
  title: string;
};
export type Res_aiSettingsGetPluginAgent = {
  /** Whether the chat offers the caller its plugin tools. */
  available: boolean;
};
export type Res_aiTemplatesList = {
  agents: TemplateAgent[];
  skillSets: TemplateSource[];
  knowledgeBases: TemplateSource[];
};
export type Req_aiTemplatesInstall = {
  /** The id of the template to install, as the catalog lists it. */
  id: string;
};
export type Res_aiTemplatesInstall = TemplateRoom & {
  kind: "agent" | "skillSet" | "knowledgeBase";
  /** The Instructions rooms made for an agent's skill sets; empty for the other kinds. */
  skillSets: TemplateRoom[];
  /** The Knowledge rooms made for an agent's knowledge bases; empty for the other kinds. */
  knowledgeBases: TemplateRoom[];
  /** What was skipped: `modelNotSaved` when the agent could not be given the portal's chat model, `modelUnconfirmed` when the write of that model got no usable answer (a timeout, a dropped connection, a 5xx) and the model may be stored, `instructionsNotSaved` for every agent, as its instructions are not installed yet. */
  warnings: string[];
};

export type Req_aiMetaFill = {
  /** The entry's table. Only `file` for now: a folder or a room answers 400. */
  kind: "file";
  /** The entry's integer id. */
  id: string | number;
  /** What to pay attention to; a hint for the model. */
  prompt?: string;
  /** Also replace the fields that already carry a value. Default false. */
  overwrite?: boolean;
  /** Resolve the values but write nothing; the caller writes what the user confirms. Default true: a write needs an explicit false. */
  dryRun?: boolean;
};
/** A metadata value: exactly one member, by the field's type. */
export type AiMetadataValue = {
  stringValue?: string;
  numberValue?: number;
  /** ISO 8601 date-time, UTC midnight of the date. */
  dateValue?: string;
  optionIds?: string[];
};
export type AiEntryMetadataField = {
  id: number;
  name: string;
  /** `MetadataFieldType`: 0 String, 1 Date, 2 Number, 3 SingleChoice, 4 MultiChoice. */
  type: number;
  options: { id: string; value: string }[];
  value?: AiMetadataValue;
};
export type AiEntryMetadata = {
  templates: { id: number; name: string; visible: boolean; fields: AiEntryMetadataField[] }[];
  customFields: { name: string; value: string }[];
};
export type Res_aiMetaFill = {
  /** Whether the values were only proposed (`true`) or written as well. */
  dryRun: boolean;
  /** The entry's metadata after the write (or as it stands, with `dryRun`), as `GET api/2.0/files/metadata/{kind}/{id}` returns it. */
  metadata: AiEntryMetadata;
  /** The values written, or proposed with `dryRun`: a typed value for a template field, a string for a custom field. */
  filled: {
    /** Absent for a custom field. */
    fieldId?: number;
    name: string;
    value: AiMetadataValue | string;
  }[];
  /** The fields left as they were, with the reason for each. */
  unresolved: {
    fieldId?: number;
    name: string;
    reason: "already_set" | "not_found" | "invalid_value" | "unknown_option" | "write_failed";
  }[];
  /** The documents the values were read from. */
  sources: { id: string; title: string; truncated: boolean }[];
  /** The entries that were left out, with the reason for each. */
  skipped: {
    id: string;
    title?: string;
    reason: "unsupported" | "limit" | "forbidden" | "not_found" | "empty" | "failed";
  }[];
};
