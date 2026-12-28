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

import { failureForLog } from "./errorBody.js";
import { providerFetch, readBodyCapped, withTimeout } from "./httpClient.js";

// The largest answer of a search provider that is read. A page of results with their texts is far
// below it; the provider is another party's server, so its answer is not read without a bound.
const MAX_ANSWER_BYTES = 10 * 1024 * 1024;

/** Why a search provider gave no answer. Its message is written for the log. */
export class SearchProviderError extends Error {}

/** The provider answered, and its answer is over `MAX_ANSWER_BYTES`: asking again brings the same. */
export class SearchAnswerTooLargeError extends SearchProviderError {}

/**
 * One request to a search provider, its answer read whole. One upstream timeout bounds the call
 * and the reading; `caller`, the signal of the caller of the route, and the signal of `init` end
 * both earlier. Answers the provider's response, a non-2xx included, and rejects with a
 * {@link SearchProviderError} when there is none, when it breaks off or when it is over
 * `MAX_ANSWER_BYTES`.
 */
export async function searchProviderFetch(
  url: string | URL,
  init: RequestInit,
  caller: AbortSignal,
): Promise<Response> {
  const { signal, cancel } = withTimeout(
    init.signal ? AbortSignal.any([caller, init.signal]) : caller,
  );
  const kindOf = (err: unknown): string =>
    signal.aborted && !caller.aborted ? "upstream timeout" : failureForLog(err);
  try {
    let response: Response;
    try {
      response = await providerFetch(url, { ...init, signal }, "none");
    } catch (err) {
      throw new SearchProviderError(`upstream fetch failed: ${kindOf(err)}`);
    }
    let body: Uint8Array | null;
    try {
      body = await readBodyCapped(response, MAX_ANSWER_BYTES);
    } catch (err) {
      throw new SearchProviderError(`reading the answer failed: ${kindOf(err)}`);
    }
    if (body === null) {
      throw new SearchAnswerTooLargeError(`the answer is over ${MAX_ANSWER_BYTES} bytes`);
    }
    return new Response(body.byteLength > 0 ? Buffer.from(body) : null, {
      status: response.status,
      headers: response.headers,
    });
  } finally {
    cancel();
  }
}
