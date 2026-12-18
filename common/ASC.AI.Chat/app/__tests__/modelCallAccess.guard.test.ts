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

import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";

// `markForwardHeadersToProvider()` is the line that precedes a call to a model or search
// provider. Every source file that writes it also asks the scope check of such a call
// (`assertModelCallAccess`, storage/modelCallAccess.ts) once per mark, so that a token or an API
// key without the write scope is refused before the provider is called, whatever the route
// stores afterwards. A file that marks without asking is listed here with its reason.
//
// A provider is also called without a mark, by the engine methods that probe a profile or a
// search configuration or list a provider's models. The second part finds each such call and
// has it either ask before the call, inside its own handler, or stand in the list with the
// reason it does not.

const APP = join(import.meta.dirname, "..");

const MARKS_WITHOUT_ASKING: Readonly<Record<string, string>> = {
  // The definition.
  "requestContext.ts": "declares the function",
  // Both routes read the tool catalogue before anything runs, and the catalogue is a POST
  // (`internal/ai/tools/list`, ToolsController): a write for the AI service's route map.
  "controllers/editorToolsController.ts": "both routes list the tools with a POST first",
  // Tools of a chat round: the round's route has asked before the engine runs them.
  "tools/formAnalysisSubAgent.ts": "runs inside a chat round",
  "pluginAgent/pluginAgentTools.ts": "runs inside a chat round",
  // `open-or-create` marks for every call and asks only when it creates a thread: opening one
  // that exists generates no title (threadsController.routes.test.ts pins both).
  "controllers/threadsController.ts": "open-or-create asks only when it creates",
};

// The engine methods that send a request to a provider outside a chat round. `create` and
// `update` carry these names in every engine and dial only in the profiles one, where they
// probe the model of the body.
const DIALS = [
  "testConnection",
  "listModels",
  "listProviderModels",
  "configure",
  "search",
  "crawl",
];
const DIALS_IN: Readonly<Record<string, readonly string[]>> = {
  "controllers/profilesController.ts": ["create", "update"],
};

const ASKS = "asks";
const KEY_OF_THE_REQUEST = "the key is the one the request carries, not one the portal keeps";

const ENGINE_CALLS: Readonly<Record<string, string>> = {
  "controllers/profilesController.ts engine.testConnection": ASKS,
  // A read by decision: a caller with the read scope may see which models a profile offers.
  "controllers/profilesController.ts engine.listModels":
    "lists the models of a stored profile, a read (ai-agents, the scope of a provider call)",
  "controllers/profilesController.ts engine.listProviderModels": KEY_OF_THE_REQUEST,
  "controllers/profilesController.ts engine.create": KEY_OF_THE_REQUEST,
  "controllers/profilesController.ts engine.update": KEY_OF_THE_REQUEST,
  "controllers/webSearchController.ts engine.testConnection": KEY_OF_THE_REQUEST,
  "controllers/webSearchController.ts engine.configure": KEY_OF_THE_REQUEST,
  "controllers/webSearchController.ts engine.crawl": ASKS,
};

function sources(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) {
      return entry.name === "__tests__" || entry.name === "generated" ? [] : sources(path);
    }
    return entry.name.endsWith(".ts") ? [path] : [];
  });
}

const count = (text: string, call: string): number => text.split(call).length - 1;

const marking = sources(APP)
  .map((path) => ({ file: relative(APP, path), text: readFileSync(path, "utf8") }))
  .filter(({ text }) => text.includes("markForwardHeadersToProvider()"));

const engineCalls = sources(APP)
  .map((path) => ({ file: relative(APP, path), text: readFileSync(path, "utf8") }))
  .flatMap(({ file, text }) =>
    [...DIALS, ...(DIALS_IN[file] ?? [])].flatMap((method) =>
      [...text.matchAll(new RegExp(`\\bengine\\.${method}\\(`, "g"))].map((found) => ({
        call: `${file} engine.${method}`,
        // From the start of the handler the call stands in to the call itself.
        before: text.slice(text.lastIndexOf("asyncHandler", found.index), found.index),
      })),
    ),
  );

describe("the scope check before an engine call that dials a provider without a mark", () => {
  it("has a decision for every such call, and no decision for a call that is gone", () => {
    expect(engineCalls.map(({ call }) => call).sort()).toEqual(Object.keys(ENGINE_CALLS).sort());
  });

  it.each(engineCalls.filter(({ call }) => ENGINE_CALLS[call] === ASKS))(
    "$call asks inside its handler, before the call",
    ({ before }) => {
      expect(before).toContain("await assertModelCallAccess()");
    },
  );

  it.each(engineCalls.filter(({ call }) => ENGINE_CALLS[call] !== ASKS))(
    "$call does not ask: a listed exception that asked would be a stale line",
    ({ before }) => {
      expect(before).not.toContain("await assertModelCallAccess()");
    },
  );
});

describe("the scope check next to every mark of a provider call", () => {
  it("finds the files that mark a provider call", () => {
    expect(marking.map(({ file }) => file).sort()).toEqual([
      "controllers/aiController.ts",
      "controllers/editorToolsController.ts",
      "controllers/openaiPassthroughController.ts",
      "controllers/threadsController.ts",
      "controllers/webSearchController.ts",
      "controllers/webSearchPassthroughController.ts",
      "forms/suggestedQuestions.ts",
      "meta/fillMeta.ts",
      "meta/generateMeta.ts",
      "pluginAgent/pluginAgentTools.ts",
      "requestContext.ts",
      "skills/generateSkill.ts",
      "tools/formAnalysisSubAgent.ts",
    ]);
  });

  it.each(marking.filter(({ file }) => !(file in MARKS_WITHOUT_ASKING)))(
    "$file asks once for each mark",
    ({ text }) => {
      expect(count(text, "await assertModelCallAccess()")).toBe(
        count(text, "markForwardHeadersToProvider()"),
      );
    },
  );

  it("threadsController asks in both routes that reach the provider", () => {
    const text =
      marking.find(({ file }) => file === "controllers/threadsController.ts")?.text ?? "";

    expect(count(text, "markForwardHeadersToProvider()")).toBe(2);
    expect(count(text, "await assertModelCallAccess()")).toBe(2);
  });

  it("lists no exception that marks nothing", () => {
    const files = new Set(marking.map(({ file }) => file));

    expect(Object.keys(MARKS_WITHOUT_ASKING).filter((file) => !files.has(file))).toEqual([]);
  });
});
