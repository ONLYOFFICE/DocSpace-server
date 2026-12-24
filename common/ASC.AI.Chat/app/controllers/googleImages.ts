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

import { createProvider, extractErrorMessage, getErrorStatus } from "@onlyoffice/ai-chat/core";
import type { ImageGenerationArgs } from "@onlyoffice/ai-chat/core";
import logger from "../log.js";
import { isObject } from "../narrow.js";
import { providerFetch } from "../storage/httpClient.js";

// Google serves no OpenAI-style `/images/*` under the base URL of a `genai` profile, so the
// request of the editor's plugin forwarded as it came is answered with a 404. The two image
// operations are translated here instead: the picture is asked for the way the chat asks for it,
// through the library's own provider, and handed back in the OpenAI shape the plugin reads.

type GoogleImageProfile = {
  baseUrl?: string;
  key?: string;
  headers?: Record<string, string>;
  modelId?: string;
};

const IMAGE_SIZE = /^(\d+)x(\d+)$/;

const errorResponse = (status: number, message: string) =>
  Response.json(
    {
      error: {
        message,
        type: status >= 500 ? "server_error" : "invalid_request_error",
        code: null,
        param: null,
      },
    },
    { status },
  );

const text = (value: unknown): string | undefined =>
  typeof value === "string" && value.length > 0 ? value : undefined;

function sizeOf(size: string | undefined): Pick<ImageGenerationArgs, "width" | "height"> {
  const match = IMAGE_SIZE.exec(size ?? "");
  return match ? { width: Number(match[1]), height: Number(match[2]) } : {};
}

function generationArgs(body: Buffer, modelId: string): ImageGenerationArgs | undefined {
  const parsed: unknown = JSON.parse(body.toString("utf8"));
  const prompt = isObject(parsed) ? text(parsed["prompt"]) : undefined;
  if (!isObject(parsed) || !prompt) {
    return undefined;
  }
  return {
    model: text(parsed["model"]) ?? modelId,
    prompt,
    ...sizeOf(text(parsed["size"])),
  };
}

async function editArgs(
  body: Buffer,
  contentType: string | undefined,
  modelId: string,
): Promise<ImageGenerationArgs | undefined> {
  const form = await new Response(new Uint8Array(body), {
    headers: { "Content-Type": contentType ?? "" },
  }).formData();
  const prompt = text(form.get("prompt"));
  const images: string[] = [];
  for (const file of [...form.getAll("image"), ...form.getAll("image[]")]) {
    if (typeof file !== "string") {
      const bytes = Buffer.from(await file.arrayBuffer());
      images.push(`data:${file.type || "image/png"};base64,${bytes.toString("base64")}`);
    }
  }
  if (!prompt || images.length === 0) {
    return undefined;
  }
  return { model: text(form.get("model")) ?? modelId, prompt, images };
}

/**
 * Answer an OpenAI `images/generations` or `images/edits` request with a Google model. Resolves
 * with what an OpenAI-compatible provider would have answered, a refusal of Google included, and
 * rejects only when no answer arrived (a refused connection, an abort).
 */
export async function googleImageResponse(
  profile: GoogleImageProfile,
  request: { edit: boolean; body: Buffer; contentType: string | undefined; signal: AbortSignal },
): Promise<Response> {
  const { edit, body, contentType, signal } = request;
  const modelId = profile.modelId ?? "";
  let args: ImageGenerationArgs | undefined;
  try {
    args = edit ? await editArgs(body, contentType, modelId) : generationArgs(body, modelId);
  } catch (err) {
    logger.warn(`google images: the request could not be read: ${String(err)}`);
  }
  if (!args) {
    return errorResponse(
      400,
      edit ? "prompt and at least one image are required" : "prompt is required",
    );
  }

  const provider = await createProvider("genai", {
    baseUrl: profile.baseUrl ?? "",
    apiKey: profile.key ?? "",
    fetch: (url, init) => {
      const headers = new Headers(init?.headers);
      for (const [name, value] of Object.entries(profile.headers ?? {})) {
        headers.set(name, value);
      }
      return providerFetch(
        url instanceof Request ? url.url : url,
        { ...init, headers, signal },
        "none",
      );
    },
  });
  if (!provider?.imageGeneration) {
    throw new Error("The Google provider is not available");
  }

  let picture: string;
  try {
    picture = await provider.imageGeneration({ ...args, signal });
  } catch (err) {
    const status = getErrorStatus(err);
    if (status === undefined) {
      throw err;
    }
    return errorResponse(status, extractErrorMessage(err) ?? "The image request failed");
  }
  // The provider answers an abort with an empty picture.
  signal.throwIfAborted();
  if (!picture) {
    return errorResponse(422, "The model returned no image");
  }
  return Response.json({ created: Math.floor(Date.now() / 1000), data: [{ b64_json: picture }] });
}
