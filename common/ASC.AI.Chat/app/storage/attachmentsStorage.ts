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

import { randomUUID } from "node:crypto";

import date from "date-and-time";
import { aiService, AiServiceHttpError, proxyBaseUrl } from "./httpClient.js";
import {
  DocspaceApiHttpError,
  envelopeResponse,
  filesApiDownload,
  filesApiRequest,
  getFolderInfo,
  getMyDocumentsFolderId,
  canTakeUpload,
  resolveAiProjectEntityId,
} from "./docspaceFilesApi.js";
import { getForwardedHeaders, getAnalyzeEntryIds } from "../requestContext.js";
import { getMaxImageSize } from "../../config/index.js";
import { downloadHeaders, readBodyCapped } from "./roomSkills.js";
import { getBoolean, getNumber, getString, isObject, readProp } from "../narrow.js";
import type { JsonObject } from "../narrow.js";
import { getOnlyofficeFileType } from "./onlyofficeFileType.js";
import logger from "../log.js";
import { uploadThreadArtifact } from "./threadFiles.js";
import { copyManyIntoProject } from "./projectAttachments.js";
import type { AttachmentsStorage, Attachment } from "@onlyoffice/ai-chat/core";
import { clientFault } from "../httpErrors.js";
import { listAnswer, mapped, namesNoEntity, UpstreamShapeError } from "./upstreamShape.js";
import { pooled, UPSTREAM_CONCURRENCY } from "./pooled.js";
import { writeWasRefused } from "./writeOutcome.js";
import { blobBytes } from "./blobBytes.js";

const PATH = "/attachments";

// Where an image's pre-signed address is fetched, and whether that is the
// portal. The Files service answers a host-relative path
// (`/storage/files/...`) for a file the portal serves itself: `fetch()` in
// Node refuses relative URLs, so it resolves against the portal root (the
// host the AI service is proxied through), and the storage handler there
// asks for the caller's session next to the signature. For a file in S3 or
// behind a CDN the address is absolute, on the storage's own host, signed in
// its query: the caller's cookie and token have no business there.
function imageTarget(url: string): { href: string; portal: boolean } {
  const root = proxyBaseUrl.endsWith("/") ? proxyBaseUrl : `${proxyBaseUrl}/`;
  const target = new URL(url, root);
  return { href: target.toString(), portal: target.origin === new URL(root).origin };
}

// Quick mime sniff by magic bytes; falls back to the `Content-Type` response
// header. Providers reject `data:application/octet-stream;…` for image_url so
// we want a real image/* mime when possible.
function detectImageMime(bytes: Uint8Array, fallback: string | null): string {
  if (
    bytes.length >= 8 &&
    bytes[0] === 0x89 &&
    bytes[1] === 0x50 &&
    bytes[2] === 0x4e &&
    bytes[3] === 0x47
  ) {
    return "image/png";
  }
  if (bytes.length >= 3 && bytes[0] === 0xff && bytes[1] === 0xd8 && bytes[2] === 0xff) {
    return "image/jpeg";
  }
  if (
    bytes.length >= 4 &&
    bytes[0] === 0x47 &&
    bytes[1] === 0x49 &&
    bytes[2] === 0x46 &&
    bytes[3] === 0x38
  ) {
    return "image/gif";
  }
  if (
    bytes.length >= 12 &&
    bytes[0] === 0x52 &&
    bytes[1] === 0x49 &&
    bytes[2] === 0x46 &&
    bytes[3] === 0x46 &&
    bytes[8] === 0x57 &&
    bytes[9] === 0x45 &&
    bytes[10] === 0x42 &&
    bytes[11] === 0x50
  ) {
    return "image/webp";
  }
  if (fallback && fallback.startsWith("image/")) {
    return fallback;
  }
  return "image/png";
}

// Decode a tool-image payload into raw bytes + mime. The model returns either
// a bare base64 string or a `data:image/*;base64,…` data URL depending on the
// provider; handle both and sniff the mime from magic bytes when absent.
function decodeImagePayload(base64: string): { bytes: Uint8Array; mime: string } {
  const match = /^data:([^;]+);base64,(.*)$/s.exec(base64);
  const data = match ? (match[2] ?? "") : base64;
  const bytes = new Uint8Array(Buffer.from(data, "base64"));
  const mime = match?.[1] ?? detectImageMime(bytes, null);
  return { bytes, mime };
}

function extensionForMime(mime: string): string {
  switch (mime) {
    case "image/jpeg":
      return ".jpg";
    case "image/gif":
      return ".gif";
    case "image/webp":
      return ".webp";
    default:
      return ".png";
  }
}

/** The name a generated image is saved under: the engine passes only the tool's name as a title. */
function generatedImageName(mime: string): string {
  const stamp = date.format(new Date(), "YYYY-MM-DD_HH-mm-ss");
  return `generated_image_${stamp}${extensionForMime(mime)}`;
}

/** The generated image as an artifact of its conversation; `undefined` when the conversation takes none. */
async function insertThreadArtifactImage(
  threadId: string,
  base64: string,
): Promise<string | undefined> {
  const { bytes, mime } = decodeImagePayload(base64);
  const artifact = await uploadThreadArtifact(threadId, generatedImageName(mime), bytes, mime);
  return artifact?.id;
}

// Upload a tool-generated image into the round's folder using the
// public DocSpace Files API (`POST api/2.0/files/{folderId}/insert`), acting on
// behalf of the current user (forwarded auth cookies). Returns the new entry id
// (internal int or thirdparty string, serialized as string).
async function insertGeneratedImage(folderId: string, base64: string): Promise<string> {
  const { bytes, mime } = decodeImagePayload(base64);
  // The engine only ever passes the tool name ("generate_image") as the
  // title, so a timestamp is the most meaningful name we can produce here.
  // `createNewIfExist` still dedupes same-second collisions server-side.
  const fileName = generatedImageName(mime);

  const form = new FormData();
  form.append("title", fileName);
  form.append("createNewIfExist", "true");
  form.append("file", new Blob([blobBytes(bytes)], { type: mime }), fileName);

  const path = `${encodeURIComponent(folderId)}/insert`;
  const url = `${proxyBaseUrl}/api/2.0/files/${path}`;
  const headers = getForwardedHeaders();
  // Diagnostics for a failing generated-image upload: the request as it
  // actually goes out. Header NAMES only (a value would leak the session
  // cookie) — what matters is whether `cookie` / `authorization` is there at
  // all, since a lost request context uploads anonymously and answers 401.
  logger.info(
    `insertGeneratedImage: POST ${url} title=${fileName} mime=${mime} bytes=${bytes.length} ` +
      `auth=[${
        Object.keys(headers)
          .filter((h) => h === "cookie" || h === "authorization")
          .join(",") || "NONE"
      }] ` +
      `forwarded=[${Object.keys(headers).sort().join(",")}]`,
  );
  let json: unknown;
  try {
    json = await filesApiRequest("POST", path, { form });
  } catch (err) {
    if (err instanceof DocspaceApiHttpError) {
      logger.error(`insertGeneratedImage: POST ${url} -> ${err.status} ${err.statusText}`);
    }
    throw err;
  }
  const file = envelopeResponse(json);
  if (!isObject(file)) {
    logger.error(`insertGeneratedImage: POST ${url} -> 200 but its answer carries no file object`);
    throw new UpstreamShapeError("POST files/{folderId}/insert");
  }
  const numId = getNumber(file, "id");
  const id = numId !== undefined ? String(numId) : getString(file, "id");
  if (id === undefined) {
    logger.error(`insertGeneratedImage: POST ${url} -> 200 but the file object carries no id`);
    throw new UpstreamShapeError("POST files/{folderId}/insert");
  }
  logger.info(
    `insertGeneratedImage: POST ${url} -> 200 entryId=${id} title=${getString(file, "title") ?? "?"} ` +
      `folderId=${String(getNumber(file, "folderId") ?? getString(file, "folderId") ?? "?")}`,
  );
  return id;
}

/**
 * Whether a failed write of an attachment record says that no record was stored: the AI service
 * refused it (a 4xx), or answered a list without the file (it drops an entry it cannot resolve,
 * which `createMany` words as a 404 for the caller). A timeout, a dropped connection, a 5xx and a
 * 2xx whose body cannot be read are unknown: the record may be stored.
 */
function recordWasRefused(err: unknown): boolean {
  const status =
    err instanceof AiServiceHttpError || readProp(err, "expose") === true
      ? readProp(err, "status")
      : undefined;
  return typeof status === "number" && status >= 400 && status < 500;
}

/**
 * Removes a generated image whose attachment record was refused, so no file
 * is left in the folder that no message names
 * (`DELETE api/2.0/files/file/{fileId}`, FilesController.DeleteFile; it
 * starts a file operation and answers at once). Only a refusal
 * ({@link recordWasRefused}) removes it: after an answer that leaves the
 * write unknown the file stays, as a record that was stored after all would
 * name a file that is gone. The file was made by this
 * request seconds before, so it skips the trash. `returnSingleOperation`
 * (a query parameter of this route) makes the answer this operation only:
 * without it the portal lists every operation of the user and drops the
 * finished ones from its queue, so the user's own delete or move in the web
 * client would lose its result. Best effort: a failure is logged with the
 * file's id and does not replace the error that caused it.
 */
async function removeOrphanImage(entryId: string): Promise<void> {
  try {
    await filesApiRequest(
      "DELETE",
      `file/${encodeURIComponent(entryId)}?returnSingleOperation=true`,
      {
        json: { deleteAfter: false, immediately: true },
      },
    );
    logger.warn(
      `uploadToolImage: asked to delete file ${entryId} (a file operation), its attachment record was refused`,
    );
  } catch (err) {
    logger.error(
      `uploadToolImage: file ${entryId} is left without an attachment record, its removal failed: ${
        err instanceof Error ? err.message : String(err)
      }`,
    );
  }
}

async function fetchImageAsDataUrl(url: string): Promise<string | null> {
  // Named in the log without its query: the signature there downloads the
  // file until it expires.
  let where = "the image";
  const limit = getMaxImageSize();
  try {
    const target = imageTarget(url);
    where = target.href.split("?", 1)[0] ?? where;
    // Read inside the timeout, and no further than the size a chat takes an
    // image up to: the bytes are held whole and again as base64.
    const image = await filesApiDownload(
      target.href,
      target.portal ? downloadHeaders() : {},
      async (res) => ({
        bytes: await readBodyCapped(res, limit),
        contentType: res.headers.get("content-type"),
      }),
    );
    if (image.bytes === null) {
      logger.warn(`fetchImageAsDataUrl: ${where} is over ${limit} bytes, not inlined`);
      return null;
    }
    const mime = detectImageMime(image.bytes, image.contentType);
    const b64 = Buffer.from(image.bytes).toString("base64");
    return `data:${mime};base64,${b64}`;
  } catch (err) {
    if (err instanceof DocspaceApiHttpError) {
      logger.warn(`fetchImageAsDataUrl: ${where} → ${err.status} ${err.statusText}`);
      return null;
    }
    logger.error(
      `fetchImageAsDataUrl: ${where} failed: ${err instanceof Error ? err.message : String(err)}`,
    );
    return null;
  }
}

// Providers (OpenAI / Anthropic / …) require image_url to be either a public
// URL the model can fetch or a `data:image/*;base64,…` payload. C# returns a
// DocSpace pre-signed URL — fine for previews, useless for the LLM. Inline
// the bytes here so `Attachment.base64` is always a real data URL.
// The AI project a save is made in, read from the folder the client is in.
// That folder is only where the client happens to be: one it may not open
// (403) is no project of the caller's, and when the Files API cannot say
// (5xx, a timeout) the file is attached where it lies, as a file that cannot
// be copied is. The save itself never depended on the folder.
async function projectOf(entityId: string | undefined): Promise<string | undefined> {
  try {
    return await resolveAiProjectEntityId(entityId);
  } catch (err) {
    logger.warn(
      `HttpAttachmentsStorage.createMany: folder ${entityId ?? "-"} not read, ` +
        `attached without a copy: ${err instanceof Error ? err.message : String(err)}`,
    );
    return undefined;
  }
}

async function inlineImagesAsync(attachments: (Attachment | null)[]): Promise<void> {
  const images: { record: Attachment; src: string }[] = [];
  // A record named twice in one read is one object in two places: it is
  // downloaded once.
  const seen = new Set<Attachment>();
  for (const a of attachments) {
    if (!a || a.kind !== "image" || seen.has(a)) {
      continue;
    }
    seen.add(a);
    const src = a.base64;
    if (!src || src.startsWith("data:")) {
      continue;
    }
    images.push({ record: a, src });
  }
  // A few at a time: each download holds an image of up to `getMaxImageSize()` bytes and its
  // base64 copy, so a history of sixty images started at once held sixty of them.
  await pooled(images, UPSTREAM_CONCURRENCY, async ({ record, src }) => {
    const dataUrl = await fetchImageAsDataUrl(src);
    if (dataUrl) {
      record.base64 = dataUrl;
    }
  });
}

// The C# `AttachmentsStorageController` exposes a DocSpace-specific shape
// (`POST /attachments { entryIds: [...] }`) and does not provide
// `update`, `deleteByMessage`, or `deleteByThread`. The fields `threadId`
// and `entityId` aren't carried in `AttachmentDto`.
// Cascade-on-message/thread cleanup is expected to happen server-side.
// Methods missing from the backend are no-ops here with a warning log.

function dtoToAttachment(raw: unknown): Attachment | null {
  if (!isObject(raw)) {
    return null;
  }
  const id = getString(raw, "id");
  const title = getString(raw, "title");
  const kindRaw = getString(raw, "kind");
  const createdAt = getNumber(raw, "createdAt");
  if (id === undefined || title === undefined || kindRaw === undefined) {
    return null;
  }
  const kind = kindRaw.toLowerCase() === "image" ? "image" : "file";
  const result: Attachment = {
    id,
    kind,
    title,
    createdAt: createdAt ?? Date.now(),
  };
  const content = getString(raw, "content");
  if (content !== undefined) {
    result.content = content;
  }
  const base64 = getString(raw, "dataUrl") ?? getString(raw, "base64");
  if (base64 !== undefined) {
    result.base64 = base64;
  }
  // C# echoes the DocSpace entry id (internal int or thirdparty string,
  // both serialized as string) in `entryId`. The chat widget's history
  // chip renders the displayed name via `basename(path)`, so compose the
  // path as `${entryId}/${title}` — keeps the entry id available for
  // openFile/cascade lookups (split on "/") while making basename yield
  // the file title.
  const entryId = getString(raw, "entryId");
  if (entryId !== undefined) {
    result.path = title ? `${entryId}/${title}` : entryId;
  }
  // The message the record is bound to. The engine reads it to tell which
  // files a replaced reply owns before it re-homes them (`handOffReply`).
  const messageId = getString(raw, "messageId");
  if (messageId !== undefined) {
    result.messageId = messageId;
  }
  // `type` is derived from the title here, NOT taken from the DTO: C#
  // added `AttachmentDto.Type` in Bug 83003, but it carries the DocSpace
  // `FileType` category enum (Document = 7, Spreadsheet = 5, ...), while
  // `Attachment.type` is an ONLYOFFICE `c_oAscFileType` code (docx = 65)
  // — the scale the widget's chip resolves its icon from. Trusting the DTO
  // value left every chip on the "unknown format" icon, and the category
  // cannot be widened back into a code anyway, so recompute it from the
  // file name (which is exactly what C# maps its own value from). Fresh
  // attaches still prefer the caller's own code, see `createMany`.
  const type = getOnlyofficeFileType(title);
  if (type !== 0) {
    result.type = type;
  }
  // Origin marker (0.4.132+). C# doesn't echo it today, so it's normally
  // back-filled by the caller (tool uploads); read it forward-compat.
  const source = getString(raw, "source");
  if (source === "user" || source === "tool") {
    result.source = source;
  }
  // Whether the attached form's submissions can be analysed by the form-data tools (C# `AttachmentDto`).
  const canAnalyze = getBoolean(raw, "canAnalyze");
  if (canAnalyze !== undefined) {
    result.canAnalyze = canAnalyze;
  }
  return result;
}

export class HttpAttachmentsStorage implements AttachmentsStorage {
  async create(input: Omit<Attachment, "id" | "createdAt">): Promise<Attachment> {
    const [result] = await this.createMany([input]);
    if (!result) {
      throw new Error("ai service returned no attachment");
    }
    return result;
  }

  async createMany(inputs: Omit<Attachment, "id" | "createdAt">[]): Promise<Attachment[]> {
    if (inputs.length === 0) {
      return [];
    }

    const result: (Attachment | null)[] = new Array(inputs.length).fill(null);

    // One line per create batch: the shape the engine handed us. A
    // `source=tool` row with `entityId=-` is a round sent without a folder
    // (the upload goes to My documents); `source=user` rows carry a DocSpace
    // `path`.
    logger.info(
      `HttpAttachmentsStorage.createMany: ${inputs.length} input(s) ` +
        inputs
          .map(
            (input, i) =>
              `#${i}{kind=${input.kind} source=${input.source ?? "user"} ` +
              `entityId=${input.entityId ?? "-"} path=${input.path ?? "-"} ` +
              `title=${input.title ?? "-"} base64=${input.base64?.length ?? 0}B ` +
              `messageId=${input.messageId ?? "-"} threadId=${input.threadId ?? "-"}}`,
          )
          .join(" "),
    );

    // 0.4.132+: tool-generated images (`generate_image`) arrive as raw base64
    // with `source === "tool"` and no DocSpace entry. Upload the bytes as a
    // real file into the round's folder so they're persisted (and reclaimed
    // by the message/thread cascade), rather than cached in-memory.
    const toolInputs = inputs.flatMap((input, i) => (input.source === "tool" ? [i] : []));
    await pooled(toolInputs, UPSTREAM_CONCURRENCY, async (i) => {
      result[i] = await this.uploadToolImage(inputs[i] as (typeof inputs)[number]);
    });

    // Raw-payload drafts (device upload, dnd — no `input.path`, not a tool
    // upload) are rejected: the C# backend has no endpoint for raw content,
    // and the former in-process cache that held them served one user's
    // payload to any other caller (`readById` hit the shared map before any
    // tenant/user check on the backend). Fail loudly instead of leaking.
    inputs.forEach((input, i) => {
      if (result[i] || input.path || input.source === "tool") return;
      throw new Error(
        "raw-payload attachments (no DocSpace entry id) are not supported by the backend",
      );
    });

    const docspace: Array<{ index: number; input: (typeof inputs)[number] }> = [];
    const sourceIds: string[] = [];
    inputs.forEach((input, i) => {
      if (result[i]) return;
      docspace.push({ index: i, input });
      sourceIds.push(input.path ?? "");
    });

    // In a chat of an AI project a file of the portal is attached as its
    // copy in the project room, which the Files service then keeps with the
    // conversation (see projectAttachments.ts). Anywhere else, and for a file
    // that cannot be copied, the file itself is attached. A file named twice
    // is copied once, and the copies are made a few at a time: each holds
    // its file in memory.
    const projectId = await projectOf(
      inputs.find((input, i) => !result[i] && input.entityId)?.entityId,
    );
    const entryIds =
      projectId === undefined ? sourceIds : await copyManyIntoProject(projectId, sourceIds);

    if (entryIds.length === 0) {
      // No DocSpace-entry inputs — everything was handled above.
      return result.map((rec, i) => {
        if (!rec) {
          throw new Error(`createMany: missing record at index ${i}`);
        }
        return rec;
      });
    }

    // From the request context (the engine's createMany signature can't carry them).
    // The ids to analyze name the files as they were attached: a copied one
    // is analyzed as its copy.
    const copies = new Map(sourceIds.map((id, i) => [id, entryIds[i] ?? id]));
    const analyzeEntryIds = getAnalyzeEntryIds()?.map((id) => copies.get(String(id)) ?? id);
    const raw = await aiService.post(PATH, { entryIds, analyzeEntryIds });
    // The answer is attachment DTOs: `content` is the text read from the user's file and
    // `dataUrl` an address whose signature downloads it. The log names ids and counts only.
    logger.debug(
      `HttpAttachmentsStorage.createMany: POST ${PATH} entryIds=${JSON.stringify(entryIds)} ` +
        `analyzeEntryIds=${JSON.stringify(analyzeEntryIds)} answered ${
          Array.isArray(raw) ? `${raw.length} item(s)` : "no list"
        }`,
    );
    if (!Array.isArray(raw)) {
      logger.error(
        `HttpAttachmentsStorage.createMany: backend returned non-array payload ` +
          `(type=${raw === null ? "null" : typeof raw})`,
      );
      throw new UpstreamShapeError("POST attachments");
    }
    // C# `AttachmentsStorageService` groups output by file kind (internal then
    // thirdparty) and so doesn't preserve input order in mixed-kind batches.
    // `dtoToAttachment` composes `path = "${entryId}/${title}"`; split on the
    // first slash to get the original entry id for the order-aware match.
    const byEntryId = new Map<string, Attachment>();
    let skipped = 0;
    for (const item of raw) {
      const a = dtoToAttachment(item);
      if (!a || !a.path) {
        skipped += 1;
        continue;
      }
      const entryIdKey = a.path.split("/", 1)[0] ?? "";
      byEntryId.set(entryIdKey, a);
    }
    if (skipped > 0) {
      logger.warn(
        `HttpAttachmentsStorage.createMany: ${skipped} of ${raw.length} item(s) skipped ` +
          `(missing id/title/kind/entryId)`,
      );
    }
    docspace.forEach(({ index, input }, docspaceIdx) => {
      const entryId = entryIds[docspaceIdx] ?? "";
      const matched = byEntryId.get(entryId);
      if (!matched) {
        logger.error(
          `HttpAttachmentsStorage.createMany: no match for entryId=${entryId}. ` +
            `requested=${JSON.stringify(entryIds)} ` +
            `backend entryIds=${JSON.stringify([...byEntryId.keys()])}`,
        );
        // The C# side silently drops entry ids it cannot resolve (an id that
        // does not exist, or one the caller cannot read), so a missing match
        // is a client error, not a service fault — answer 404 instead of
        // collapsing to a generic 500 (Bug 82893).
        throw clientFault(404, `attachment entry not found or inaccessible: ${entryId}`);
      }
      // The caller's own `type` wins over the title-derived one from
      // `dtoToAttachment`: it comes from the same `c_oAscFileType` table but
      // is authoritative for the entry being attached (the host knows the
      // extension it resolved), so an unmapped title can still carry a code.
      if (input.type !== undefined) {
        matched.type = input.type;
      }
      result[index] = matched;
    });

    const finalResult = result.map((rec, i) => {
      if (!rec) {
        throw new Error(`createMany: missing record at index ${i}`);
      }
      return rec;
    });
    await inlineImagesAsync(finalResult);
    return finalResult;
  }

  // Persist a tool-generated image (raw base64, `source === "tool"`). The bytes
  // are uploaded as a real DocSpace file into the round's folder via the
  // public Files API; the resulting entry is then recorded as a normal image
  // attachment through the existing entry-based flow, so reads serve a
  // pre-signed URL exactly like a user upload. The lib keeps only the returned
  // attachment `id` as a lightweight ref.
  //
  // `input.entityId` is the folder the engine resolved for the round —
  // `contextEntityId ?? entityId` of the request, i.e. the folder the user is
  // in (or picked as the folder context), the project's folder context inside
  // an AI project, or nothing at all for a chat opened outside the file tree.
  private async uploadToolImage(input: Omit<Attachment, "id" | "createdAt">): Promise<Attachment> {
    if (!input.base64) {
      // Logged here, not only thrown: the throw is OUTSIDE the try below, so
      // the engine catches it into its own console-only logger and the file
      // log would show nothing at all.
      logger.error(
        `uploadToolImage: no base64 payload (entityId=${input.entityId ?? "-"} title=${input.title ?? "-"}) ` +
          "— the generated image cannot be persisted",
      );
      throw new Error("tool image attachment is missing its base64 payload");
    }
    logger.info(
      `uploadToolImage: begin entityId=${input.entityId ?? "-"} title=${input.title ?? "-"} ` +
        `base64=${input.base64.length}B payload=${input.base64.startsWith("data:") ? "data-url" : "bare-base64"}`,
    );

    // The round's folder takes the upload as-is when it can hold one at all:
    // the folder follows the user's location, so it is regularly somewhere no
    // file may be created — the "Rooms" root, an archived room, a room the
    // user only reads. The Files API answers those with `Access denied`
    // (`FileUploader.GetFolderIdAsync`), so such a folder — and a round that
    // names no folder — falls back to the user's own "My documents" instead
    // of losing the image.
    //
    // Every step is logged and `stage` names the one that failed for the catch
    // below: the engine swallows persist failures into its console-only
    // logger, so without this the file log shows nothing when an upload dies,
    // and a 404 from the folder read reads exactly like a 404 from the insert.
    let stage = "thread-artifact";
    // The file once it is stored. A refusal of its attachment record asks the
    // Files API to delete it again (`removeOrphanImage`, best effort: a delete
    // that fails is logged with the file id and the file stays); after an
    // answer that leaves the record unknown the file is kept.
    let stored: string | undefined;
    // Where a file is being created right now, for the catch below: a creation that got no
    // usable answer may have stored a file nobody can name.
    let creating: string | undefined;
    try {
      // A conversation of an AI project keeps what its replies produce in
      // its own folder of artifacts; any other conversation has none, and
      // the image goes to the round's folder as before.
      creating = input.threadId ? `the artifacts of thread ${input.threadId}` : undefined;
      const artifact = input.threadId
        ? await insertThreadArtifactImage(input.threadId, input.base64)
        : undefined;
      creating = undefined;
      if (artifact !== undefined) {
        stage = "attachment-record";
        stored = artifact;
        const [record] = await this.createMany([
          { kind: "image", title: input.title, path: artifact },
        ]);
        if (!record) {
          throw new Error("failed to create attachment for the thread artifact");
        }
        record.source = "tool";
        await this.bindToolImage(record, input.messageId);
        logger.info(
          `uploadToolImage: ok threadId=${input.threadId} artifact entryId=${artifact} ref=${record.id}`,
        );
        return record;
      }

      stage = "folder-info";
      let targetFolderId = input.entityId;
      const folderInfo = input.entityId ? await getFolderInfo(input.entityId) : undefined;
      if (input.entityId) {
        logger.info(
          `uploadToolImage: folder-info entityId=${input.entityId} -> ` +
            (folderInfo
              ? `title=${folderInfo.title ?? "-"} ` +
                `folderType=${folderInfo.folderType ?? "?"} canCreate=${folderInfo.canCreate ?? "?"}`
              : "NOT FOUND (404) — the scope is not a folder this user can read"),
        );
      }
      if (!targetFolderId || !canTakeUpload(folderInfo)) {
        stage = "my-documents";
        const myDocumentsId = await getMyDocumentsFolderId();
        if (!myDocumentsId) {
          throw new Error(
            input.entityId
              ? `the chat scope ${input.entityId} cannot take an upload and "My documents" could not be resolved`
              : 'the round names no folder and "My documents" could not be resolved',
          );
        }
        if (input.entityId) {
          logger.warn(
            `uploadToolImage: scope ${input.entityId} cannot take an upload ` +
              `(folderType=${folderInfo?.folderType ?? "?"} canCreate=${folderInfo?.canCreate ?? "?"}) ` +
              `-> falling back to My documents ${myDocumentsId}`,
          );
        }
        targetFolderId = myDocumentsId;
      }
      logger.info(
        `uploadToolImage: entityId=${input.entityId ?? "-"} -> target folder ${targetFolderId}`,
      );

      stage = "insert";
      let entryId: string;
      try {
        creating = `folder ${targetFolderId}`;
        entryId = await insertGeneratedImage(targetFolderId, input.base64);
      } catch (err) {
        // `FolderDto.Security` is computed for the folder view-model while
        // `FileUploader` re-checks the right server-side, so the preflight
        // above can pass on a target the upload still refuses. Give the image
        // the same second chance a refused scope gets.
        if (!(err instanceof DocspaceApiHttpError) || err.status !== 403) {
          throw err;
        }
        creating = undefined;
        stage = "my-documents";
        const myDocumentsId = await getMyDocumentsFolderId();
        if (!myDocumentsId || myDocumentsId === targetFolderId) {
          throw err;
        }
        logger.warn(
          `uploadToolImage: insert into folder ${targetFolderId} was refused (403) ` +
            `-> retrying into My documents ${myDocumentsId}`,
        );
        stage = "insert-retry";
        creating = `folder ${myDocumentsId}`;
        entryId = await insertGeneratedImage(myDocumentsId, input.base64);
        targetFolderId = myDocumentsId;
      }
      creating = undefined;
      stage = "attachment-record";
      stored = entryId;

      // Reuse the entry-based path: `path` routes this back through the
      // DocSpace branch of `createMany` (no `source`, so it won't recurse
      // here).
      const [attachment] = await this.createMany([
        { kind: "image", title: input.title, path: entryId },
      ]);
      if (!attachment) {
        throw new Error("failed to create attachment for uploaded tool image");
      }
      attachment.source = "tool";
      await this.bindToolImage(attachment, input.messageId);
      // The id logged here is the `ref` the engine splices into the tool
      // result and the widget then resolves through `GET /attachments/{id}`
      // — grep the same id in `readById` below to see whether the ref that
      // reached the browser resolved or 404'd.
      logger.info(
        `uploadToolImage: ok entityId=${input.entityId ?? "-"} folder=${targetFolderId} ` +
          `entryId=${entryId} ref=${attachment.id} ` +
          `title=${attachment.title} hasDataUrl=${attachment.base64 !== undefined}`,
      );
      return attachment;
    } catch (err) {
      if (creating !== undefined && !writeWasRefused(err)) {
        // A timeout, a dropped connection, a 5xx or a 2xx without the file's id: only a
        // refusal says that nothing was stored (ts-ai-failure-paths.md §6).
        logger.error(
          `uploadToolImage: a file may exist in ${creating}, its creation got no usable answer; nothing names it`,
        );
      }
      if (stored !== undefined) {
        if (recordWasRefused(err)) {
          await removeOrphanImage(stored);
        } else {
          logger.error(
            `uploadToolImage: file ${stored} is kept, whether its attachment record was stored is unknown`,
          );
        }
      }
      logger.error(
        `uploadToolImage: entityId=${input.entityId ?? "-"} FAILED at stage=${stage}: ${
          err instanceof Error ? `${err.message}${err.stack ? `\n${err.stack}` : ""}` : String(err)
        }`,
      );
      // Don't rethrow: the engine's fallback would splice the raw base64
      // into the tool result, ballooning the persisted message (and the
      // model context) by megabytes. Return a synthetic record instead —
      // without the payload and without caching it, so nothing leaks: the
      // chat stores a lightweight dangling ref (`readById` returns null,
      // the preview shows as unavailable) and the failure stays visible
      // only in the log above.
      const placeholder: Attachment = {
        id: randomUUID(),
        kind: "image",
        title: input.title,
        createdAt: Date.now(),
        source: "tool",
      };
      logger.error(
        `uploadToolImage: returning an UNRESOLVABLE placeholder ref=${placeholder.id} — ` +
          "no attachment record was confirmed, so the stream carries a ref the chat can never " +
          "hydrate (broken image in the message; whether a file was stored, and whether it was " +
          "kept or asked to be deleted, is in the lines above)",
      );
      return placeholder;
    }
  }

  // The record of a generated image is saved as a draft is, bound to no
  // message, and the AI worker's cleaner (`OrphanAttachmentsCleanerService`)
  // deletes a record without a message once its lifetime is over (two hours
  // by default): the reply then keeps a ref nothing answers. The engine
  // names the reply the image belongs to, and that reply is stored before
  // its tool runs, so the record is bound to it here, as the engine binds a
  // user's drafts after the send. Never throws: the image is stored and
  // shown either way, and a failure is in the log with the ref it costs.
  private async bindToolImage(record: Attachment, messageId: string | undefined): Promise<void> {
    if (!messageId) {
      return;
    }
    try {
      await aiService.put(PATH, { ids: [record.id], messageId });
      record.messageId = messageId;
    } catch (err) {
      logger.error(
        `uploadToolImage: ref=${record.id} is NOT bound to message ${messageId}, ` +
          `the orphan cleaner will delete its record: ${
            err instanceof Error ? err.message : String(err)
          }`,
      );
    }
  }

  async readById(id: string): Promise<Attachment | null> {
    if (namesNoEntity(id)) {
      return null;
    }
    try {
      const raw = await aiService.get(`${PATH}/${encodeURIComponent(id)}`);
      const a = mapped(dtoToAttachment(raw), "GET attachments/{id}");
      await inlineImagesAsync([a]);
      logger.info(
        `HttpAttachmentsStorage.readById(${id}) -> kind=${a.kind} title=${a.title} ` +
          `path=${a.path ?? "-"} hasDataUrl=${a.base64 !== undefined}`,
      );
      return a;
    } catch (err) {
      if (err instanceof AiServiceHttpError && err.status === 404) {
        // The dangling-ref tell: the chat asked for an attachment that was
        // never persisted (see the placeholder log in `uploadToolImage`) or
        // has since been deleted — e.g. reaped by the AI worker's
        // orphan-attachment cleaner, which drops rows with no message id.
        logger.warn(
          `HttpAttachmentsStorage.readById(${id}): 404 — DANGLING REF, the chat cannot hydrate this attachment`,
        );
        return null;
      }
      throw err;
    }
  }

  async readManyByIds(ids: string[]): Promise<(Attachment | null)[]> {
    const result = await this.readRecords(ids);
    await inlineImagesAsync(result);
    return result;
  }

  /**
   * Which of `ids` name no attachment the caller can read. The records
   * alone answer that, so no image is downloaded for it.
   */
  async findMissingIds(ids: string[]): Promise<string[]> {
    const records = await this.readRecords(ids);
    return ids.filter((_, i) => !records[i]);
  }

  // The records as the backend holds them: an image carries its address,
  // not its bytes.
  private async readRecords(ids: string[]): Promise<(Attachment | null)[]> {
    if (ids.length === 0) {
      return [];
    }

    const byId = new Map<string, Attachment>();
    const raw = await aiService.post(`${PATH}/read`, { ids });
    const list = listAnswer(raw, "POST attachments/read");
    for (const item of list) {
      const a = dtoToAttachment(item);
      if (a) {
        byId.set(a.id, a);
      }
    }

    const result = ids.map((id) => byId.get(id) ?? null);
    const missing = ids.filter((id) => !byId.has(id));
    if (missing.length > 0) {
      logger.warn(
        `HttpAttachmentsStorage.readManyByIds: ${missing.length}/${ids.length} DANGLING REF(s) ` +
          `not returned by the backend: ${missing.join(", ")}`,
      );
    }
    return result;
  }

  async update(id: string, patch: Partial<Attachment>): Promise<void> {
    await this.updateManyByIds([id], patch);
  }

  async updateManyByIds(ids: string[], patch: Partial<Attachment>): Promise<void> {
    if (ids.length === 0) {
      return;
    }
    // The C# side only supports message-binding via `PUT /attachments`
    // — `{ids, messageId}`. Other patches (threadId, entityId, content, etc.)
    // are not actionable on the backend and are silently skipped.
    if (patch.messageId === undefined) {
      logger.debug(
        `HttpAttachmentsStorage.updateManyByIds skipped: no messageId in patch; count=${ids.length}`,
      );
      return;
    }
    await aiService.put(PATH, { ids, messageId: patch.messageId });
  }

  async delete(id: string): Promise<void> {
    try {
      await aiService.delete(`${PATH}/${encodeURIComponent(id)}`);
    } catch (err) {
      if (err instanceof AiServiceHttpError && err.status === 404) {
        return;
      }
      throw err;
    }
  }

  async deleteMany(ids: string[]): Promise<void> {
    if (ids.length === 0) {
      return;
    }
    await aiService.delete(PATH, { body: { ids } });
  }

  async deleteByMessage(messageId: string): Promise<void> {
    // Cascade on message delete is handled server-side; no client-side action.
    logger.debug(
      `HttpAttachmentsStorage.deleteByMessage is a no-op (cascade is server-side); messageId=${messageId}`,
    );
  }

  async deleteByThread(threadId: string): Promise<void> {
    // Cascade on thread delete is handled server-side; no client-side action.
    logger.debug(
      `HttpAttachmentsStorage.deleteByThread is a no-op (cascade is server-side); threadId=${threadId}`,
    );
  }
}
