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

import { Readable, Transform } from "node:stream";
import { pipeline } from "node:stream/promises";
import type { Response } from "express";

import logger from "../log.js";
import { markForwardHeadersToProvider } from "../requestContext.js";
import { storage } from "../storage/index.js";
import { safeResolveSource } from "../storage/docspaceFilesApi.js";
import type { SourceMeta } from "../storage/docspaceFilesApi.js";
import { sourceMetadataFields } from "@onlyoffice/ai-chat/core";
import {
  asyncHandler,
  clientError,
  ENTITY_ID_PARAM,
  ENTITY_KIND_PARAM,
  sourceKindOf,
  startStreamHeartbeat,
} from "./_helpers.js";
import { hasCacheBreakpoints, markCacheBreakpoints } from "./cacheBreakpoints.js";
import { googleImageResponse } from "./googleImages.js";
import { isObject } from "../narrow.js";
import {
  cancelReader,
  errorBodyText,
  readTextCapped,
  refusalForLog,
} from "../storage/errorBody.js";
import { assertModelCallAccess } from "../storage/modelCallAccess.js";
import { providerFetch } from "../storage/httpClient.js";

// OpenAI-compatible passthrough for the document editor's AI plugin.
//
// In the editor the plugin runs with `providerType: "external"` profiles:
// its bundled OpenAI SDK builds ordinary provider requests, and the host
// (DocSpace doceditor) relays them here via the `ai_onExternalFetch`
// connector bridge with `[external]` rewritten to
// `/api/2.0/ai/openai/{profileId}/v1`. This controller resolves the
// profile server-side and forwards the request body to the provider
// verbatim — the wire format is owned by the plugin's SDK on one end and
// the provider on the other, so no translation happens here. The one exception
// is the images of a Google profile (`googleImages.ts`).
//
// `app/createApp.ts` leaves the body to this controller so it can forward
// raw payloads, including multipart image edits decoded from the editor bridge.

// Only the endpoints the plugin actually reaches through the connector.
// `models` / `embeddings` / `responses` never travel this way: model
// listing bypasses `externalFetch` in the plugin, `useResponsesApi` is
// dropped for external profiles, and embeddings have no call site.
// Query parameters the plugin uses to describe the round: the DocSpace entry
// it runs for (`entityId`, plus `entityKind` = `folder` | `file` saying which
// table the id lives in — file and folder ids are independent and may
// collide; `folder` when absent), and the conversation the round belongs to.
// All are consumed here and never forwarded — the rest of the query string is
// relayed to the provider verbatim, and an unknown parameter is at best
// ignored and at worst a 400.
const SESSION_ID_PARAM = "sessionId";

// The conversation-correlation header the ONLYOFFICE route reads, mirroring
// `OnlyOfficeProvider` in `@onlyoffice/ai-chat`.
const SESSION_HEADER = "x-session-id";

// Ceiling for parsing the body. Above it the request is still forwarded and
// still carries `metadata` (spliced without parsing), but the cache
// breakpoints are skipped and logged — a vision/OCR payload of that size is a
// one-off image round, where an ephemeral cache write costs more than the
// reuse it would ever earn.
const MAX_PARSE_BYTES = 2 * 1024 * 1024;

// Attach the round's session id as `x-session-id`, mirroring
// `OnlyOfficeProvider`'s constructor. A header configured on the profile
// itself still wins, as it does in the library. What can NOT reach this point
// is the caller's own `x-session-id`: it is dropped from the forwarded set in
// `requestContext` precisely so a client cannot pick the upstream session, so
// the only source here is the query parameter this route consumes explicitly.
function withSessionHeader(
  headers: Record<string, string>,
  sessionId: string | undefined,
): Record<string, string> {
  if (!sessionId) {
    return headers;
  }
  if (Object.keys(headers).some((name) => name.toLowerCase() === SESSION_HEADER)) {
    return headers;
  }
  return { ...headers, [SESSION_HEADER]: sessionId };
}

// Splice a `metadata` object into a JSON request body without parsing it.
//
// The body is deliberately never deserialized on this path (vision/OCR data
// URLs reach megabytes, and the wire format is owned by the plugin's SDK on
// one end and the provider on the other), so the object is inserted right
// after the opening brace and every other byte survives untouched. Inserting
// first also means a `metadata` the plugin sent itself parses last and wins,
// on every JSON parser that takes the last duplicate key (Node, System.Text.Json).
//
// Returns the body unchanged when it is not a JSON object — an empty body, a
// top-level array, anything non-JSON — so a malformed request still reaches
// the provider as-is and fails there, not here.
function spliceMetadata(
  body: Buffer,
  contentType: string | undefined,
  source: SourceMeta | undefined,
): Buffer {
  if (!contentType || !contentType.toLowerCase().includes("json")) {
    return body;
  }
  const metadata = sourceMetadataFields(source);
  if (!metadata) {
    return body;
  }
  const text = body.toString("utf8");
  const open = text.indexOf("{");
  // Only leading whitespace may precede the brace; anything else means this
  // is not a JSON object body.
  if (open === -1 || text.slice(0, open).trim().length > 0) {
    return body;
  }
  const rest = text.slice(open + 1);
  // `{}` — an object with no members takes no separator.
  const separator = rest.trimStart().startsWith("}") ? "" : ",";
  const field = `"metadata":${JSON.stringify(metadata)}${separator}`;
  return Buffer.from(`${text.slice(0, open + 1)}${field}${rest}`, "utf8");
}

// The headers of a part are a line or two. A longer block is not read.
const MAX_PART_HEADER_BYTES = 8 * 1024;

// A form is scanned in one go, and every part costs the scan: a body made of
// nothing but delimiters would hold the process for seconds. An edit has a few
// images and about a dozen fields.
const MAX_FORM_PARTS = 100;

// The longest boundary of a multipart body (RFC 2046, section 5.1.1).
const MAX_BOUNDARY_LENGTH = 70;

function multipartDelimiter(contentType: string | undefined): string | undefined {
  const boundary = /boundary[ \t]*=[ \t]*(?:"([^"]+)"|([^;\s]+))/i.exec(contentType ?? "");
  return boundary?.[1] ?? boundary?.[2];
}

// The `name` of a part, read parameter by parameter: a quoted `filename` may
// hold any text, `name="metadata"` included.
function partName(headers: string): string | undefined {
  const disposition = /^content-disposition:(.*)$/im.exec(headers)?.[1] ?? "";
  for (const match of disposition.matchAll(
    /;[ \t]*([^=;\s"]+)[ \t]*=[ \t]*(?:"((?:[^"\\]|\\.)*)"|([^;\s]*))/g,
  )) {
    if (match[1]?.toLowerCase() === "name") {
      return match[2] ?? match[3];
    }
  }
  return undefined;
}

type EditForm = { delimiter: string; stream: boolean | undefined; hasMetadata: boolean };

// What the service has to know of the form of an edit: whether its `stream`
// field asks the provider for a stream, and whether it has a `metadata` field.
// Only the headers of the parts are looked at: a prompt or a file may hold the
// same text.
function readEditForm(
  body: Buffer,
  contentType: string | undefined,
): EditForm | "tooManyParts" | undefined {
  const delimiter = multipartDelimiter(contentType);
  if (!delimiter || delimiter.length > MAX_BOUNDARY_LENGTH || body.length === 0) {
    return undefined;
  }
  const form: EditForm = { delimiter, stream: undefined, hasMetadata: false };
  const opening = `--${delimiter}`;
  const separator = `\r\n${opening}`;
  let start = opening.length;
  if (body.subarray(0, start).toString("utf8") !== opening) {
    const first = body.indexOf(separator);
    if (first === -1) {
      return form;
    }
    start = first + separator.length;
  }
  for (let parts = 0; ; parts += 1) {
    const end = body.indexOf(separator, start);
    if (end === -1) {
      return form;
    }
    if (parts === MAX_FORM_PARTS) {
      return "tooManyParts";
    }
    const part = body.subarray(start, end);
    const headerEnd = part.subarray(0, MAX_PART_HEADER_BYTES).indexOf("\r\n\r\n");
    const name = headerEnd === -1 ? undefined : partName(part.toString("utf8", 0, headerEnd));
    if (name === "metadata") {
      form.hasMetadata = true;
    } else if (name === "stream" && form.stream === undefined) {
      const value = part.subarray(headerEnd + 4);
      form.stream = value.length <= 16 && value.toString("utf8").trim() === "true";
    }
    start = end + separator.length;
  }
}

// A multipart request has no JSON object to put `metadata` into: it goes in
// as one more text field of the form, a JSON string, placed ahead of the
// closing delimiter so the bytes of the files stay as they came. Returned
// unchanged when there is no source, no closing delimiter, or the form
// already has a `metadata` field of its own.
function spliceMultipartMetadata(
  body: Buffer,
  { delimiter, hasMetadata }: EditForm,
  source: SourceMeta | undefined,
): Buffer {
  const metadata = sourceMetadataFields(source);
  if (!metadata || hasMetadata) {
    return body;
  }
  const closing = body.lastIndexOf(`--${delimiter}--`);
  // The delimiter starts a line: what precedes it ends in CRLF.
  if (closing < 2 || body[closing - 2] !== 0x0d || body[closing - 1] !== 0x0a) {
    return body;
  }
  const field = Buffer.from(
    `--${delimiter}\r\nContent-Disposition: form-data; name="metadata"\r\n\r\n${JSON.stringify(metadata)}\r\n`,
    "utf8",
  );
  return Buffer.concat([body.subarray(0, closing), field, body.subarray(closing)]);
}

// Add everything the ONLYOFFICE route expects on top of the plugin's own
// request: the `metadata` object describing the source, and (streaming chat
// only) the prompt-caching breakpoints. Parsing is the accurate path — it can
// place breakpoints inside the message list — but the body on this route is
// occasionally megabytes of vision data, so above `MAX_PARSE_BYTES` we fall
// back to splicing `metadata` in and say in the log what was dropped.
//
// `stream: true` gates the host's breakpoints: a one-shot round has no
// follow-up turn to reuse its history, so a write of it would be pure cost.
// (The library marks the shared system prompt of its own one-shot calls; such
// a marker, when present, is forwarded as sent.) A body that is not a JSON
// object, or that fails to parse, is forwarded untouched and fails at the
// provider, exactly as it did before.
function withOnlyofficeExtras(
  body: Buffer,
  contentType: string | undefined,
  source: SourceMeta | undefined,
  cacheBreakpoints: boolean,
  route: string,
): Buffer {
  if (!contentType || !contentType.toLowerCase().includes("json")) {
    return body;
  }
  if (!cacheBreakpoints) {
    return spliceMetadata(body, contentType, source);
  }
  if (body.length > MAX_PARSE_BYTES) {
    logger.info(
      `${route}: body ${body.length}B over ${MAX_PARSE_BYTES}B — prompt-cache breakpoints skipped, metadata still sent`,
    );
    return spliceMetadata(body, contentType, source);
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(body.toString("utf8"));
  } catch {
    return body;
  }
  if (!isObject(parsed)) {
    return body;
  }
  const next: Record<string, unknown> = { ...parsed };
  if (
    parsed["stream"] === true &&
    Array.isArray(parsed["messages"]) &&
    !hasCacheBreakpoints(parsed["messages"])
  ) {
    next["messages"] = markCacheBreakpoints(parsed["messages"]);
  }
  return spliceMetadata(Buffer.from(JSON.stringify(next), "utf8"), contentType, source);
}

// The plugin's round-trip runs browser → CDN/reverse proxy → nginx → here, and
// a proxy in front of the portal drops a request that has produced no response
// bytes yet (Cloudflare on SaaS: 30s). A single chat round can legitimately
// stay silent that long — a whole document in the prompt, a provider queue, an
// extended-thinking block before the first token — and the plugin's SDK then
// sees a truncated stream instead of the answer it is waiting for. So the
// response is kept warm until the provider speaks: SSE comment frames on a
// streaming round, the same keep-alive the engine routes already emit
// (`streamOpenAiSse`). Two windows need it: the wait for the provider's
// headers (nothing is committed yet) and any gap between the chunks being
// relayed.
//
// A one-shot round has no frame to hide a keep-alive in, and image generation
// routinely runs past 30s — so `images/generations` is padded instead: JSON
// tolerates leading whitespace, and the SDK's `response.json()` parses the
// reply exactly as before (the reply was already chunked, since no upstream
// `Content-Length` is forwarded, so the framing does not change either). The
// cost is the status line, spent on the 200 that the padding commits, so a
// provider error arriving after the window reaches the SDK as its envelope in
// a 200 body instead of an `APIError`.
//
// Image generation always uses JSON padding. An image edit uses it unless it
// is streamed: the bridge envelope says so in `stream`, a raw multipart edit
// in the `stream` field of the form or, without one, in its `Accept` header. The chat route
// leaves a one-shot response uncommitted until the provider answers.

// How long the provider may stay silent before the response is committed and
// the keep-alive takes over. Counted from the moment the request reached this
// handler, not from when its body finished uploading: the proxy's clock starts
// at the request, so a megabyte vision body must not eat into the window. A
// third of the tightest known limit (Cloudflare, 30s) leaves room for the
// upload and the profile resolve, and for the first beat after it.
const UPSTREAM_HEADERS_GRACE_MS = 10_000;

// The padded path waits longer: a ping frame costs nothing, but padding spends
// the status line, so it is deferred until the proxy limit is genuinely near.
// Most provider errors (a rejected prompt, a bad size) answer well inside this
// and keep their status. Counted from the request's arrival as well: a
// generation's body is a prompt, but an edit's upload spends part of it.
const JSON_PAD_GRACE_MS = 20_000;
const SSE_PING = ": ping\n\n";

// Keep-alive byte for a padded JSON reply: valid leading whitespace, ignored
// by every JSON parser. It may only go out BEFORE the body starts — a pad byte
// spliced into the JSON itself would break the parse — so the heartbeat is
// always stopped before the first relayed chunk.
const JSON_PAD = " ";

// A relayed stream that ends in a blank line is between two events. The end of
// a line alone is not enough: an image stream names its event on a line of its
// own (`event: ...`) ahead of `data:`, and the blank line of a ping put between
// the two ends an event that has no data yet.
const SSE_EVENT_END = /(?:\n\r?\n|\r\r)$/;

// A streaming round, decided without parsing: the plugin's SDK serializes its
// bodies with `JSON.stringify` (and so does the re-serialization above), so a
// byte match on the flag is exact — and the body on this route can be
// megabytes of vision data that must not be parsed twice.
function expectsSse(body: Buffer, accept: string | undefined): boolean {
  return (
    body.includes('"stream":true') || (accept ?? "").toLowerCase().includes("text/event-stream")
  );
}

function commitSseHeaders(res: Response): void {
  res.status(200);
  res.setHeader("Content-Type", "text/event-stream; charset=utf-8");
  res.setHeader("Cache-Control", "no-cache, no-transform");
  res.setHeader("Connection", "keep-alive");
  res.setHeader("X-Accel-Buffering", "no");
  res.flushHeaders?.();
}

function commitJsonHeaders(res: Response): void {
  res.status(200);
  res.setHeader("Content-Type", "application/json; charset=utf-8");
  res.setHeader("Cache-Control", "no-cache, no-transform");
  res.setHeader("X-Accel-Buffering", "no");
  res.flushHeaders?.();
}

// Undefined when the text is not JSON.
function parsedJson(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return undefined;
  }
}

// The provider's own OpenAI-shaped error, when the parsed answer is one.
function providerErrorEnvelope(answer: unknown): Record<string, unknown> | undefined {
  return isObject(answer) && isObject(answer["error"]) ? answer : undefined;
}

// Whether a text starts with a line of an event stream: a field or a comment.
const SSE_START = /^\s*(?:event|data|id|retry)?:/;

// Report a failure that happened after the keep-alive already committed a 200:
// the status line is spent, so the SDK has to read the error from inside the
// stream. The provider's own OpenAI-shaped envelope is forwarded when it sent
// one (compacted to a single line — an SSE frame cannot contain a raw
// newline); anything else becomes a generic envelope, with the detail left in
// the server log where it cannot leak the provider URL.
function writeSseError(res: Response, answer: unknown, status: number): void {
  // A 5xx envelope is never the provider's own OpenAI-shaped one worth
  // relaying: the AI service's carries a stack trace, the gateway's its
  // internals. Those stay in the log the caller already wrote.
  const envelope = (status < 500 ? providerErrorEnvelope(answer) : undefined) ?? {
    error: {
      message: `Upstream request failed with status ${status}`,
      type: "server_error",
      code: null,
      param: null,
    },
  };
  res.write(`data: ${JSON.stringify(envelope)}\n\n`);
}

// A provider may answer a streamed edit with plain JSON. The finished and paid
// pictures go out as the events the client waits for. Undefined when the answer
// holds no picture.
function completedEditEvents(answer: unknown): string | undefined {
  const images: unknown = isObject(answer) ? answer["data"] : undefined;
  if (!isObject(answer) || !Array.isArray(images)) {
    return undefined;
  }
  const { created, background, output_format, quality, size, usage } = answer;
  const type = "image_edit.completed";
  const events: string[] = [];
  for (const image of images) {
    const picture = isObject(image) ? image["b64_json"] : undefined;
    if (typeof picture === "string" && picture.length > 0) {
      const event = {
        type,
        b64_json: picture,
        created_at: created,
        background,
        output_format,
        quality,
        size,
        usage,
      };
      events.push(`event: ${type}\ndata: ${JSON.stringify(event)}\n\n`);
    }
  }
  return events.length > 0 ? events.join("") : undefined;
}

const errorEnvelope = (message: string, type: string) => ({
  error: { message, type, code: null, param: null },
});

const openAiError = (res: Response, status: number, message: string, type: string) =>
  res.status(status).json(errorEnvelope(message, type));

// What a failed profile read (a 403 of the AI service for a guest or a portal with AI switched
// off, its 5xx, its timeout, an answer of the wrong shape) tells the caller: the status and the
// text of the application's error boundary (`clientError`), in the OpenAI envelope these
// operations publish for every status, since the plugin's SDK reads `error.message` out of it.
// The upstream error's own message holds the internal URL and stays in the log.
function answerFailure(res: Response, route: string, err: unknown): void {
  const { status, message } = clientError(err);
  if (status >= 500) {
    logger.error(`${route} failed: ${String(err)}`);
  }
  openAiError(res, status, message, status >= 500 ? "server_error" : "invalid_request_error");
}

// The plugin never sends `Authorization` for external profiles (their key
// is empty on the client by design); credentials are attached here from
// the server-side profile, mirroring the ai-chat client factory: profile
// headers win, the key becomes a Bearer token only when no explicit auth
// header is configured.
function providerHeaders(
  contentType: string | undefined,
  profile: { key?: string; headers?: Record<string, string> },
  sessionId?: string,
): Record<string, string> {
  const headers: Record<string, string> = withSessionHeader(
    {
      "Content-Type": contentType ?? "application/json",
      ...(profile.headers ?? {}),
    },
    sessionId,
  );
  const hasAuthHeader = Object.keys(headers).some((name) => name.toLowerCase() === "authorization");
  if (profile.key && !hasAuthHeader) {
    headers["Authorization"] = `Bearer ${profile.key}`;
  }
  return headers;
}

// A client disconnect must cancel the provider call: the plugin's abort
// path closes its fetch, the doceditor bridge aborts its request to us,
// and this signal propagates the cancellation upstream. `writableEnded`
// filters out the normal-completion close.
function upstreamAbortSignal(res: Response): AbortSignal {
  const controller = new AbortController();
  res.on("close", () => {
    if (!res.writableEnded && !controller.signal.aborted) {
      controller.abort();
    }
  });
  return controller.signal;
}

// Hard cap on the buffered body, enforced both up front (declared
// Content-Length) and while reading — legitimate vision/OCR data URLs stay
// well below. A third-party provider is called directly and keeps the
// generous ceiling. The ONLYOFFICE provider is reached through the AI
// service, which runs on Kestrel's default 30,000,000-byte request cap and
// answers a bigger body with an unmapped 500 carrying its stack trace, so
// for it the 413 has to fire here first (Bug 84415).
const MAX_BODY_BYTES = 100 * 1024 * 1024;
const MAX_ONLYOFFICE_BODY_BYTES = 28 * 1024 * 1024;

function maxBodyBytes(providerType: string | undefined): number {
  return providerType === "onlyoffice" ? MAX_ONLYOFFICE_BODY_BYTES : MAX_BODY_BYTES;
}

class BodyTooLargeError extends Error {}

type UpstreamOutcome = { response: globalThis.Response } | { error: unknown };

// Read the raw request body into a single buffer, rejecting anything over
// `limit` as it arrives (the declared-length check upstream only catches
// honest clients).
async function readRequestBody(req: Readable, limit: number): Promise<Buffer> {
  const chunks: Buffer[] = [];
  let total = 0;
  for await (const chunk of req) {
    const piece: Buffer | string = chunk;
    const buf = Buffer.isBuffer(piece) ? piece : Buffer.from(piece);
    total += buf.length;
    if (total > limit) {
      throw new BodyTooLargeError();
    }
    chunks.push(buf);
  }
  return Buffer.concat(chunks);
}

type ShapedBody = { body: Buffer } | { error: string } | { tooLarge: true };

function isJsonContentType(contentType: string | undefined): boolean {
  return (contentType ?? "").toLowerCase().includes("json");
}

// What a chat or generation body is parsed for (only JSON, only up to
// `MAX_PARSE_BYTES`; a body of another content type is forwarded untouched,
// and so is a bigger chat body). An edit does not come here: its bridge
// envelope is read by `parseImageEditEnvelope`, whatever its size.
//
// - `images/generations`: check the documented OpenAI fields, so a body the
//   provider would answer with a 500 is refused here with a 400 (Bug 84414).
//   Only those fields — the route is a passthrough by contract and a provider
//   may accept extras of its own. A JSON body over `MAX_PARSE_BYTES` is
//   refused as too large instead of forwarded unchecked: the request carries
//   a prompt and a few options, no image, so the checks cannot be skipped by
//   padding the body. The route takes JSON only, so the checks run whatever
//   Content-Type the body is sent with: an empty or garbage body labelled
//   otherwise used to reach the provider and come back as a 502.
// - `chat/completions`: fill in `model` from the profile when the body
//   names none, which is what this route has always documented (Bug 84416).
//   A `model` the body carries wins, so the plugin's own choice stands.
function shapeBody(
  body: Buffer,
  contentType: string | undefined,
  subPath: string,
  modelId: string | undefined,
): ShapedBody {
  if (!isJsonContentType(contentType) && subPath !== "images/generations") {
    return { body };
  }
  if (body.length > MAX_PARSE_BYTES) {
    return subPath === "images/generations" ? { tooLarge: true } : { body };
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(body.toString("utf8"));
  } catch {
    parsed = undefined;
  }
  if (!isObject(parsed)) {
    // The image route checks its documented fields before forwarding (Bug 84414), and a JSON
    // body of up to `MAX_PARSE_BYTES` that is no JSON object has none of them, so it is refused
    // the same way. A chat body is the provider's to judge, as before.
    return subPath === "images/generations"
      ? { error: "The request body must be a JSON object" }
      : { body };
  }
  if (subPath === "images/generations") {
    const error = imageRequestError(parsed);
    return error ? { error } : { body };
  }
  if (subPath === "chat/completions" && parsed["model"] === undefined && modelId) {
    return { body: Buffer.from(JSON.stringify({ model: modelId, ...parsed }), "utf8") };
  }
  return { body };
}

function imageRequestError(body: Record<string, unknown>): string | undefined {
  const prompt = body["prompt"];
  if (typeof prompt !== "string" || prompt.trim().length === 0) {
    return "prompt is required and must be a non-empty string";
  }
  const n = body["n"];
  if (n !== undefined && n !== null && (typeof n !== "number" || !Number.isInteger(n) || n < 1)) {
    return "n must be a positive integer";
  }
  for (const field of ["model", "size", "quality", "style", "response_format"]) {
    const value = body[field];
    if (value !== undefined && value !== null && typeof value !== "string") {
      return `${field} must be a string`;
    }
  }
  return undefined;
}

// Everything the provider or the hop in front of it answers with a 5xx is
// kept out of the reply: the AI service's error envelope carries the
// exception's stack trace and the gateway's host, and the gateway's own 500
// names its Go types. The log names the status and the size of that body,
// not the body (it can quote the request and its key); the client gets a fixed
// 502 envelope (Bugs 84414, 84415, 84433, 84434). 4xx answers keep passing
// through — the plugin's SDK raises them as APIErrors with the provider's
// own message.
async function logUpstreamFailure(route: string, upstream: globalThis.Response): Promise<void> {
  logger.error(`${route}: upstream answered ${await refusalForLog(upstream)}`);
}

// Multipart boundaries with MIME separators must be quoted in the header.
const MULTIPART_CONTENT_TYPE =
  /^multipart\/form-data;[ \t]*boundary[ \t]*=[ \t]*(?:[a-zA-Z0-9'+_.-]{1,70}|"[a-zA-Z0-9'()+_,.\/:=? -]{0,69}[a-zA-Z0-9'()+_,.\/:=?-]")$/i;

type ImageEditEnvelope = { form: Buffer; contentType: string; stream: boolean };

// How many bytes the base64 text stands for, by its length and its padding.
function decodedLength(encoded: string): number {
  const padding = encoded.endsWith("==") ? 2 : encoded.endsWith("=") ? 1 : 0;
  return (encoded.length / 4) * 3 - padding;
}

function parseImageEditEnvelope(
  body: Buffer,
  formLimit: number,
): ImageEditEnvelope | "tooLarge" | undefined {
  let envelope: unknown;
  try {
    envelope = JSON.parse(body.toString("utf8"));
  } catch {
    return;
  }
  if (!isObject(envelope)) {
    return;
  }
  const { multipartBase64, contentType, stream } = envelope;
  if (
    typeof contentType !== "string" ||
    !MULTIPART_CONTENT_TYPE.test(contentType) ||
    typeof multipartBase64 !== "string" ||
    multipartBase64.length === 0 ||
    multipartBase64.length % 4 !== 0 ||
    (stream !== undefined && typeof stream !== "boolean")
  ) {
    return;
  }
  const length = decodedLength(multipartBase64);
  if (length > formLimit) {
    return "tooLarge";
  }
  // The decoder skips a character that is not base64 (it reads the URL-safe
  // alphabet too) and stops at a `=` in the middle, so a text that holds either
  // decodes to fewer bytes. A pattern over the whole text costs several times
  // the decoding, and every other request waits meanwhile.
  const form = Buffer.from(multipartBase64, "base64");
  return form.length === length ? { form, contentType, stream: stream === true } : undefined;
}

function passthrough(subPath: string, cacheBreakpoints = false, alwaysJson = false) {
  return asyncHandler(async (req, res) => {
    const startedAt = Date.now();
    // Before the first wait: a client that leaves during any of them is seen.
    const clientGone = upstreamAbortSignal(res);

    // Forwarded auth headers must be marked before the profile resolve so
    // `onlyoffice`-provider profiles get the caller's credentials merged
    // in (same contract as every aiController method).
    markForwardHeadersToProvider();

    const profileId = req.params["profileId"] ?? "";
    let profile: Awaited<ReturnType<typeof storage.profiles.readById>>;
    try {
      // First, before the profile is read: a caller whose token or API key lacks
      // the write scope is refused whatever provider the profile names.
      await assertModelCallAccess();
      profile = await storage.profiles.readById(profileId);
    } catch (err) {
      answerFailure(res, `openai passthrough ${subPath}`, err);
      return;
    }
    if (!profile || !profile.baseUrl) {
      openAiError(res, 404, "Profile not found", "invalid_request_error");
      return;
    }

    const base = profile.baseUrl.endsWith("/") ? profile.baseUrl.slice(0, -1) : profile.baseUrl;
    const queryIndex = req.originalUrl.indexOf("?");
    const params = new URLSearchParams(
      queryIndex >= 0 ? req.originalUrl.slice(queryIndex + 1) : "",
    );
    const entityIdParam = params.get(ENTITY_ID_PARAM) ?? undefined;
    const entityKind = sourceKindOf(params.get(ENTITY_KIND_PARAM));
    const sessionIdParam = params.get(SESSION_ID_PARAM) ?? undefined;
    params.delete(ENTITY_ID_PARAM);
    params.delete(ENTITY_KIND_PARAM);
    params.delete(SESSION_ID_PARAM);
    const remaining = params.toString();
    const search = remaining.length > 0 ? `?${remaining}` : "";
    const target = `${base}/${subPath}${search}`;

    const imageEdit = subPath === "images/edits";
    let requestContentType = req.headers["content-type"];
    const mediaType = requestContentType?.split(";", 1)[0]?.trim().toLowerCase();
    const bridgeEdit = imageEdit && mediaType === "application/json";
    const upstreamBodyLimit = maxBodyBytes(profile.providerType);
    // The editor bridge carries binary multipart as base64 JSON.
    const bodyLimit = bridgeEdit ? Math.ceil(upstreamBodyLimit / 3) * 4 + 4096 : upstreamBodyLimit;
    const declaredLength = Number(req.headers["content-length"]);
    if (Number.isFinite(declaredLength) && declaredLength > bodyLimit) {
      openAiError(res, 413, "Request body too large", "invalid_request_error");
      return;
    }

    // Buffer the body and send it whole, exactly like the OpenAI SDK does.
    // A stream body is not an option here: fetch() strips `Content-Length`
    // for streams (a forbidden header per the spec) and uploads chunked,
    // and the internal gateway proxy (AiGatewayProxyController) attaches
    // the body only when `Request.ContentLength is > 0` — a chunked upload
    // arrives at the provider empty ("unexpected end of JSON input").
    // A buffer body gets an automatic `Content-Length`, matching the SDK's
    // serialized-JSON requests byte for byte.
    let body: Buffer;
    try {
      body = await readRequestBody(req, bodyLimit);
    } catch (err) {
      if (err instanceof BodyTooLargeError) {
        openAiError(res, 413, "Request body too large", "invalid_request_error");
        return;
      }
      // Client disconnected mid-upload; nothing to answer.
      logger.warn(`openai passthrough: reading request body failed: ${err}`);
      return;
    }

    let editStreaming = false;
    let editForm: EditForm | undefined;
    if (bridgeEdit) {
      const envelope = parseImageEditEnvelope(body, upstreamBodyLimit);
      if (!envelope) {
        openAiError(res, 400, "Invalid image edit request", "invalid_request_error");
        return;
      }
      if (envelope === "tooLarge") {
        openAiError(res, 413, "Request body too large", "invalid_request_error");
        return;
      }
      body = envelope.form;
      requestContentType = envelope.contentType;
      editStreaming = envelope.stream;
    } else if (imageEdit && mediaType !== "multipart/form-data") {
      openAiError(
        res,
        400,
        "Expected a multipart image edit or a JSON bridge envelope",
        "invalid_request_error",
      );
      return;
    }
    if (imageEdit) {
      const form = readEditForm(body, requestContentType);
      if (!form || form === "tooManyParts") {
        openAiError(
          res,
          400,
          form
            ? `The form has more than ${MAX_FORM_PARTS} parts`
            : `Expected a multipart form with a boundary of 1 to ${MAX_BOUNDARY_LENGTH} characters`,
          "invalid_request_error",
        );
        return;
      }
      editForm = form;
      if (!bridgeEdit) {
        editStreaming =
          form.stream ?? (req.headers["accept"] ?? "").toLowerCase().includes("text/event-stream");
      }
    }

    const shaped = imageEdit
      ? { body }
      : shapeBody(body, requestContentType, subPath, profile.modelId);
    if ("tooLarge" in shaped) {
      openAiError(res, 413, "Request body too large", "invalid_request_error");
      return;
    }
    if ("error" in shaped) {
      openAiError(res, 400, shaped.error, "invalid_request_error");
      return;
    }
    body = shaped.body;

    // Everything the ONLYOFFICE provider adds on the engine paths, added here
    // by the host instead — the engine is not involved on this route. Only for
    // the ONLYOFFICE provider: a third-party OpenAI-compatible backend has no
    // use for these fields and may reject an unknown one. The source type and
    // title are resolved server-side from the Files API under the caller's
    // credentials, so the plugin can only name an entry, never describe one it
    // cannot see; an unresolvable entry yields no metadata.
    if (!imageEdit && profile.providerType === "onlyoffice") {
      const source = await safeResolveSource(entityIdParam, entityKind);
      body = withOnlyofficeExtras(
        body,
        requestContentType,
        source,
        cacheBreakpoints,
        `openai passthrough ${subPath}`,
      );
    }

    // An image edit is billed to the same entry as the rest, through the
    // same field of the ONLYOFFICE route, carried as a form field.
    if (editForm && profile.providerType === "onlyoffice") {
      const source = await safeResolveSource(entityIdParam, entityKind);
      body = spliceMultipartMetadata(body, editForm, source);
    }

    const streaming = imageEdit ? editStreaming : expectsSse(body, req.headers["accept"]);

    // A keep-alive frame may only go out between two events: the bytes here
    // are the provider's, and a frame spliced into a half-written event would
    // corrupt it. A client that reads slowly leaves relayed bytes waiting in the
    // relay; a frame written meanwhile would overtake them.
    let atFrameBoundary = true;
    let relayedTail = "";
    let waitingBytes = () => 0;
    const canPing = () => atFrameBoundary && waitingBytes() === 0;

    // Settled, not awaited: the grace window below races this promise, and a
    // rejection reaching the race unhandled would take the process down. No
    // timeout of the client's own: the reply is relayed as a stream that may
    // run for minutes, and ends when the client hangs up.
    // Google has no OpenAI-style image routes: those two are translated.
    const answered =
      profile.providerType === "genai" && subPath.startsWith("images/")
        ? googleImageResponse(profile, {
            edit: imageEdit,
            body,
            contentType: requestContentType,
            signal: clientGone,
          })
        : providerFetch(
            target,
            {
              method: "POST",
              headers: providerHeaders(requestContentType, profile, sessionIdParam),
              body,
              signal: clientGone,
            },
            "none",
          );
    const upstreamResult = answered.then(
      (response): UpstreamOutcome => ({ response }),
      (error: unknown): UpstreamOutcome => ({ error }),
    );

    // Keep-alive started before the provider answered. Once it exists the
    // response is committed as a 200 — SSE or padded JSON, per `earlyKind` —
    // so every outcome below has to be reported in the body instead of on the
    // status line.
    let earlyHeartbeat: { touch: () => void; stop: () => void } | null = null;
    let earlyKind: "sse" | "json" | null = null;

    // What this round could be kept alive with, if anything: whitespace on a
    // route whose answer is always a JSON body and on an edit that is not
    // streamed, an SSE comment on a streaming round, nothing otherwise.
    // `alwaysJson` wins over the request's own flag: on such a route a stream
    // cannot come back, so a `stream` flag that only looks set must not commit
    // an SSE content type over a JSON reply.
    const keepAlive = alwaysJson || (imageEdit && !streaming) ? "json" : streaming ? "sse" : null;

    if (keepAlive) {
      let graceTimer: ReturnType<typeof setTimeout> | undefined;
      const graceMs = keepAlive === "sse" ? UPSTREAM_HEADERS_GRACE_MS : JSON_PAD_GRACE_MS;
      const grace = new Promise<"grace">((resolve) => {
        graceTimer = setTimeout(
          () => resolve("grace"),
          Math.max(0, graceMs - (Date.now() - startedAt)),
        );
      });
      const first = await Promise.race([upstreamResult.then(() => "upstream" as const), grace]);
      if (graceTimer) {
        clearTimeout(graceTimer);
      }

      if (first === "grace" && !res.headersSent && !res.destroyed) {
        logger.info(
          `openai passthrough ${subPath}: no provider headers after ${Date.now() - startedAt}ms — keeping the response alive (${keepAlive})`,
        );
        if (keepAlive === "sse") {
          commitSseHeaders(res);
          res.write(SSE_PING);
          earlyHeartbeat = startStreamHeartbeat(res, SSE_PING, canPing);
        } else {
          commitJsonHeaders(res);
          res.write(JSON_PAD);
          earlyHeartbeat = startStreamHeartbeat(res, JSON_PAD);
        }
        earlyKind = keepAlive;
      }
    }

    const settled = await upstreamResult;

    if ("error" in settled) {
      const err = settled.error;
      if ((err instanceof Error && err.name === "AbortError") || res.destroyed) {
        // Client is gone; nothing to answer.
        earlyHeartbeat?.stop();
        return;
      }
      // Detail stays in the log — the error can carry the provider URL.
      logger.error(`openai passthrough: upstream fetch failed: ${err}`);
      if (earlyHeartbeat) {
        earlyHeartbeat.stop();
        if (earlyKind === "sse") {
          writeSseError(res, undefined, 502);
        } else {
          res.write(JSON.stringify(errorEnvelope("Upstream request failed", "server_error")));
        }
        res.end();
        return;
      }
      openAiError(res, 502, "Upstream request failed", "server_error");
      return;
    }

    const upstream = settled.response;
    const contentType = upstream.headers.get("content-type");
    const upstreamIsSse = (contentType ?? "").toLowerCase().includes("text/event-stream");

    if (earlyKind === "json") {
      // The padding has to stop before the body starts: a pad byte spliced
      // into the JSON would break the parse.
      earlyHeartbeat?.stop();
      if (upstream.status >= 500) {
        // The 200 is on the wire, so the failure is reported inside the body
        // — with the generic envelope, never the upstream's own, whatever its
        // content type.
        await logUpstreamFailure(`openai passthrough ${subPath}`, upstream);
        res.end(JSON.stringify(errorEnvelope("Upstream request failed", "server_error")));
        return;
      }
      // An answer without a content type is taken for the JSON it should be.
      if (imageEdit && !isJsonContentType(contentType ?? "application/json")) {
        logger.warn(
          `openai passthrough ${subPath}: expected JSON after the keep-alive, received ${upstream.status} ${contentType}`,
        );
        if (upstream.body) {
          void cancelReader(upstream.body);
        }
        res.end(JSON.stringify(errorEnvelope("Upstream request failed", "server_error")));
        return;
      }
      if (upstreamIsSse) {
        // Unreachable on the routes that enable padding, and unrecoverable if
        // it ever happens: the JSON content type is already on the wire.
        logger.error(
          `openai passthrough ${subPath}: padded reply met a text/event-stream body — the round cannot be relayed`,
        );
      } else if (!upstream.ok || !isJsonContentType(contentType ?? "application/json")) {
        // The 200 and the JSON content type are on the wire already, so the
        // reply is relayed as-is and the SDK reads the provider's own error
        // envelope out of the body.
        logger.warn(
          `openai passthrough ${subPath}: provider answered ${upstream.status} ${
            contentType ?? "no content-type"
          } after the keep-alive was committed — status downgraded to 200`,
        );
      }
    }

    if (
      imageEdit &&
      streaming &&
      upstream.ok &&
      !upstreamIsSse &&
      (earlyHeartbeat || isJsonContentType(contentType ?? "application/json"))
    ) {
      // The finished picture of a streamed edit is no failure: it goes out as
      // the event that carries one, whether or not the keep-alive has started.
      // Before it, an answer that names another type is relayed as it came. One
      // that names none is JSON or an event stream, which its text tells.
      if (!earlyHeartbeat) {
        commitSseHeaders(res);
        earlyHeartbeat = startStreamHeartbeat(res, SSE_PING, canPing);
      }
      let text = "";
      try {
        // The comments go on until the picture, which may be megabytes, is here.
        text = await readTextCapped(upstream, MAX_BODY_BYTES);
      } catch (err) {
        logger.warn(`openai passthrough ${subPath}: reading the answer failed: ${String(err)}`);
      }
      earlyHeartbeat.stop();
      const answer = parsedJson(text);
      const events = !contentType && SSE_START.test(text) ? text : completedEditEvents(answer);
      logger.warn(
        `openai passthrough ${subPath}: provider answered ${upstream.status} ${
          contentType ?? "no content-type"
        }, ${text.length} characters, to a streamed edit — ${
          events ? "sent as events" : "no picture in it"
        }`,
      );
      if (events) {
        res.end(events);
        return;
      }
      // An error the provider reports inside its 200 is the provider's own to tell.
      writeSseError(res, answer, providerErrorEnvelope(answer) ? upstream.status : 502);
      res.end();
      return;
    }

    if (earlyKind === "sse" && !(upstream.ok && upstreamIsSse)) {
      // The 200 is already on the wire, so neither a provider error nor a
      // non-stream answer can be relayed as-is: both are re-framed as a
      // single SSE event the plugin's SDK can raise.
      earlyHeartbeat?.stop();
      const detail = await errorBodyText(upstream);
      logger.warn(
        `openai passthrough ${subPath}: provider answered ${upstream.status} ${
          contentType ?? "no content-type"
        }, ${detail.length} characters, after the keep-alive was committed`,
      );
      writeSseError(res, parsedJson(detail), upstream.status);
      res.end();
      return;
    }

    if (!earlyHeartbeat && upstream.status >= 500) {
      await logUpstreamFailure(`openai passthrough ${subPath}`, upstream);
      openAiError(res, 502, "Upstream request failed", "server_error");
      return;
    }

    if (!earlyHeartbeat) {
      // Provider errors (4xx) pass through with their status and body so
      // the plugin's SDK raises a proper APIError instead of a generic one.
      res.status(upstream.status);
      if (contentType) {
        res.setHeader("Content-Type", contentType);
      }
      res.setHeader("Cache-Control", "no-cache, no-transform");
      res.setHeader("X-Accel-Buffering", "no");
      res.flushHeaders?.();
    }

    // Only an SSE body has a frame the client's parser will ignore, so only
    // that one keeps a heartbeat running while it is relayed — a padded JSON
    // reply must receive nothing more until its body is out.
    const heartbeat =
      earlyKind === "json"
        ? null
        : (earlyHeartbeat ?? (upstreamIsSse ? startStreamHeartbeat(res, SSE_PING, canPing) : null));

    if (!upstream.body) {
      heartbeat?.stop();
      res.end();
      return;
    }

    // The bytes are relayed by `pipeline` exactly as before — it owns
    // backpressure and teardown on a client disconnect — with the keep-alive
    // reading the traffic off a transparent transform on the way through.
    const relay = new Transform({
      transform(chunk: Buffer | string, _encoding, callback) {
        const buf: Buffer = Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk);
        heartbeat?.touch();
        relayedTail = (relayedTail + buf.subarray(-3).toString("latin1")).slice(-3);
        atFrameBoundary = relayedTail === "" || SSE_EVENT_END.test(relayedTail);
        callback(null, buf);
      },
    });

    waitingBytes = () => relay.readableLength;

    try {
      await pipeline(Readable.fromWeb(upstream.body), relay, res);
    } catch (err) {
      // Aborted mid-stream (client disconnect) or upstream drop; headers
      // are already sent, so just terminate the response.
      logger.warn(`openai passthrough: stream ended early: ${err}`);
      res.end();
    } finally {
      heartbeat?.stop();
    }
  });
}

export const openaiPassthroughController = {
  // Prompt-cache breakpoints are chat-only: image generation carries no
  // message list, and the library marks them in `getStream` alone.
  chatCompletions: passthrough("chat/completions", true),
  // Image edits choose their keep-alive by whether they are streamed.
  // Image generation always answers with JSON.
  imagesGenerations: passthrough("images/generations", false, true),
  imagesEdits: passthrough("images/edits"),
};
