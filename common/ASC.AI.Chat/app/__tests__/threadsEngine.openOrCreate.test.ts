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

import { ThreadsEngine } from "@onlyoffice/ai-chat/core";
import type { OpenOrCreateInput, StorageAdapter } from "@onlyoffice/ai-chat/core";
import { describe, expect, it, vi } from "vitest";
import { completion, PROVIDER, useProvider } from "./fixtures/providers.js";
import { HttpResponse, useUpstream } from "./helpers/upstream.js";

// The library's own `ThreadsEngine`, not a stand-in: `open-or-create` asks for the scope of a
// model call only when it creates a thread (controllers/threadsController.ts), which rests on what the
// engine does with a thread id. The storage is the only thing replaced; a request to the
// provider would show in `upstream.seen`.

const upstream = useUpstream();

const stored = { id: "m1", role: "user", content: [{ type: "text", text: "Earlier question" }] };
const firstMessage = { role: "user", content: [{ type: "text", text: "Summarise the report" }] };
const profile = {
  id: "8d6a4c1e-2f0b-4d8e-9c37-5a1f0e2b7c44",
  name: "Provider",
  providerType: "openai",
  baseUrl: PROVIDER,
  key: "sk-profile-secret",
  modelId: "gpt-4o",
};

function engineOver(messages: unknown[]) {
  const readByThread = vi.fn(async () => messages);
  const create = vi.fn(async () => ({ threadId: "t-new" }));
  const storage = {
    messages: { readByThread },
    threads: { create },
    attachments: {},
  } as unknown as StorageAdapter;
  return { engine: new ThreadsEngine({ storage }), readByThread, create };
}

const input = (threadId?: string): OpenOrCreateInput =>
  ({
    ...(threadId === undefined ? {} : { threadId }),
    profile,
    profileId: profile.id,
    firstMessage,
  }) as unknown as OpenOrCreateInput;

describe("ThreadsEngine.openOrCreate and the provider", () => {
  it.each([
    ["a thread that has messages", [stored]],
    ["a thread the storage has no messages of", []],
  ])(
    "reads %s and sends the provider nothing, although a first message is sent",
    async (_what, messages) => {
      const { engine, readByThread, create } = engineOver(messages);

      const result = await engine.openOrCreate(input("t1"));

      expect(result).toEqual({ threadId: "t1", title: "", priorMessages: messages });
      expect(readByThread).toHaveBeenCalledWith("t1");
      expect(create).not.toHaveBeenCalled();
      expect(upstream.seen).toEqual([]);
    },
  );

  it("asks the provider for the title when no thread id is sent", async () => {
    const calls = useProvider(upstream, `${PROVIDER}/chat/completions`, () =>
      HttpResponse.json(completion),
    );
    const { engine, readByThread, create } = engineOver([]);

    const result = await engine.openOrCreate(input());

    expect(calls).toHaveLength(1);
    expect(calls[0]?.body).toContain("Summarise the report");
    expect(readByThread).not.toHaveBeenCalled();
    expect(create).toHaveBeenCalledWith("Hi", profile.id, undefined);
    expect(result).toEqual({ threadId: "t-new", title: "Hi", priorMessages: [] });
  });
});
