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

import { describe, expect, it, vi } from "vitest";
import { getUpstreamTimeoutMs } from "../../../config/index.js";
import { ioTurn, until } from "../../__tests__/helpers/rawHttp.js";
import { http, HttpResponse, useUpstream } from "../../__tests__/helpers/upstream.js";
import {
  SearchAnswerTooLargeError,
  SearchProviderError,
  searchProviderFetch,
} from "../searchProvider.js";

// The one request to a search provider the page read and the passthrough share, over msw.

const upstream = useUpstream();
const URL_OF_PROVIDER = "https://search.test/contents";
const LIMIT = 10 * 1024 * 1024;

const call = (init: RequestInit = {}, caller = new AbortController().signal) =>
  searchProviderFetch(URL_OF_PROVIDER, { method: "POST", ...init }, caller);

// An answer whose headers and first bytes arrive and whose rest does not: msw does not end a body
// when the request is aborted, so the body follows the signal here.
function answersAndStalls(): AbortSignal[] {
  const signals: AbortSignal[] = [];
  upstream.use(
    http.post(URL_OF_PROVIDER, ({ request }) => {
      signals.push(request.signal);
      return new HttpResponse(
        new ReadableStream<Uint8Array>({
          start(controller) {
            controller.enqueue(new TextEncoder().encode('{"results":['));
            request.signal.addEventListener("abort", () => {
              controller.error(request.signal.reason);
            });
          },
        }),
      );
    }),
  );
  return signals;
}

describe("searchProviderFetch", () => {
  it.each([[200], [429], [500]])("answers a %i with its headers and body", async (status) => {
    upstream.use(http.post(URL_OF_PROVIDER, () => HttpResponse.json({ results: [] }, { status })));

    const res = await call();

    expect(res.status).toBe(status);
    expect(res.headers.get("content-type")).toBe("application/json");
    expect(await res.json()).toEqual({ results: [] });
  });

  it("answers a 204, which has no body", async () => {
    upstream.use(http.post(URL_OF_PROVIDER, () => new HttpResponse(null, { status: 204 })));

    const res = await call();

    expect(res.status).toBe(204);
    expect(await res.text()).toBe("");
  });

  it("ends at the upstream timeout when the provider stalls after its headers", async () => {
    const signals = answersAndStalls();
    vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
    try {
      let outcome: unknown;
      const pending = call().catch((err: unknown) => {
        outcome = err;
      });
      await until(() => signals.length === 1);
      for (let i = 0; i < 30; i += 1) {
        await ioTurn();
      }

      await vi.advanceTimersByTimeAsync(getUpstreamTimeoutMs() - 1);
      expect(outcome).toBeUndefined();

      await vi.advanceTimersByTimeAsync(1);
      await pending;
      expect(outcome).toBeInstanceOf(SearchProviderError);
      expect(String(outcome)).toMatch(/failed: upstream timeout$/);
      expect(signals[0]?.aborted).toBe(true);
    } finally {
      vi.useRealTimers();
    }
  });

  it("reads an answer of 10 MiB and refuses one a byte longer", async () => {
    let chunks = [new Uint8Array(LIMIT)];
    upstream.use(
      http.post(URL_OF_PROVIDER, () => {
        const left = [...chunks];
        return new HttpResponse(
          new ReadableStream<Uint8Array>({
            pull(controller) {
              const chunk = left.shift();
              if (chunk) {
                controller.enqueue(chunk);
              } else {
                controller.close();
              }
            },
          }),
        );
      }),
    );

    expect((await (await call()).arrayBuffer()).byteLength).toBe(LIMIT);

    chunks = [new Uint8Array(LIMIT), new Uint8Array(1)];
    const refusal = await call().catch((err: unknown) => err);
    expect(refusal).toEqual(new SearchAnswerTooLargeError("the answer is over 10485760 bytes"));
    // The passthrough takes it as any other failure of the request.
    expect(refusal).toBeInstanceOf(SearchProviderError);
  });

  it("ends when the signal of the request is aborted, as a timeout", async () => {
    const signals = answersAndStalls();
    const own = new AbortController();

    const pending = call({ signal: own.signal }).catch((err: unknown) => err);
    await until(() => signals.length === 1);
    own.abort();

    expect(String(await pending)).toMatch(/failed: upstream timeout$/);
    expect(signals[0]?.aborted).toBe(true);
  });

  it("ends when the caller goes away", async () => {
    const signals = answersAndStalls();
    const caller = new AbortController();

    const pending = call({}, caller.signal).catch((err: unknown) => err);
    await until(() => signals.length === 1);
    caller.abort();

    expect(String(await pending)).toMatch(/failed: AbortError$/);
    expect(signals[0]?.aborted).toBe(true);
  });

  it("names a refused connection without the text of its error", async () => {
    upstream.use(http.post(URL_OF_PROVIDER, () => HttpResponse.error()));

    await expect(call()).rejects.toEqual(
      new SearchProviderError("upstream fetch failed: TypeError"),
    );
  });
});
