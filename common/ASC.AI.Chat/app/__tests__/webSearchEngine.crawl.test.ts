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

import { WebSearchEngine } from "@onlyoffice/ai-chat/core";
import type { StorageAdapter } from "@onlyoffice/ai-chat/core";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { engineMock } from "./helpers/engine.js";

// How `WebSearchEngine.crawl` of the installed library calls the fetch it is given
// (dependency-behaviour.md §1). The page read (webSearchController.crawlPage) keeps the engine's
// timeout of a request and its second try, and reads the answer inside that fetch because the
// timeout ends with it.

const REQUEST_TIMEOUT_MS = 15_000;
const RETRY_PAUSE_MS = 250;

const storage = engineMock<StorageAdapter>();
const page = ["https://example.test/page"];

function crawlWith(answer: (signal: AbortSignal) => Promise<Response>): {
  signals: AbortSignal[];
  result: Promise<unknown>;
} {
  const signals: AbortSignal[] = [];
  const engine = new WebSearchEngine({
    storage,
    fetch: (_input, init) => {
      const signal = init?.signal as AbortSignal;
      signals.push(signal);
      return answer(signal);
    },
  });
  return { signals, result: engine.crawl(page) };
}

const untilAborted = (signal: AbortSignal): Promise<Response> =>
  new Promise((_resolve, reject) => {
    signal.addEventListener("abort", () => reject(new Error("aborted")));
  });

const after = (ms: number): Promise<unknown> => vi.advanceTimersByTimeAsync(ms);

beforeEach(() => {
  storage.webSearch.read.mockResolvedValue({ provider: "exa", key: "k" });
  vi.useFakeTimers({ toFake: ["setTimeout", "clearTimeout"] });
  vi.spyOn(console, "error").mockImplementation(() => undefined);
});

afterEach(() => {
  vi.useRealTimers();
});

describe("WebSearchEngine.crawl of the library", () => {
  it("aborts a request after 15 s, tries it once more 250 ms later and then answers the error", async () => {
    const { signals, result } = crawlWith(untilAborted);

    await after(REQUEST_TIMEOUT_MS - 1);
    expect(signals.map((signal) => signal.aborted)).toEqual([false]);
    await after(1);
    expect(signals.map((signal) => signal.aborted)).toEqual([true]);

    await after(RETRY_PAUSE_MS - 1);
    expect(signals).toHaveLength(1);
    await after(1);
    expect(signals.map((signal) => signal.aborted)).toEqual([true, false]);

    await after(REQUEST_TIMEOUT_MS);
    expect(signals.map((signal) => signal.aborted)).toEqual([true, true]);
    expect(await result).toEqual({ error: "aborted" });
    await after(REQUEST_TIMEOUT_MS + RETRY_PAUSE_MS);
    expect(signals).toHaveLength(2);
  });

  it("tries once more a request that threw without being aborted", async () => {
    const { signals, result } = crawlWith(() =>
      Promise.reject(new Error("the answer is too large")),
    );

    await after(RETRY_PAUSE_MS);

    expect(await result).toEqual({ error: "the answer is too large" });
    expect(signals.map((signal) => signal.aborted)).toEqual([false, false]);
    await after(REQUEST_TIMEOUT_MS + RETRY_PAUSE_MS);
    expect(signals).toHaveLength(2);
  });

  it("does not try again when the provider answered a refusal", async () => {
    const { signals, result } = crawlWith(() =>
      Promise.resolve(new Response("busy", { status: 503 })),
    );

    expect(await result).toEqual({ error: 503, message: "Network error: 503" });
    await after(RETRY_PAUSE_MS);
    expect(signals).toHaveLength(1);
  });

  it("does not end the reading of an answer the fetch has already returned", async () => {
    let settled = false;
    const { signals, result } = crawlWith(() =>
      Promise.resolve(new Response(new ReadableStream())),
    );
    void result.then(() => {
      settled = true;
    });

    await after(2 * REQUEST_TIMEOUT_MS + RETRY_PAUSE_MS);

    expect(signals.map((signal) => signal.aborted)).toEqual([false]);
    expect(settled).toBe(false);
  });
});
