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

describe("the scope check next to every mark of a provider call", () => {
  it("finds the files that mark a provider call", () => {
    expect(marking.map(({ file }) => file).sort()).toEqual([
      "controllers/aiController.ts",
      "controllers/editorToolsController.ts",
      "controllers/openaiPassthroughController.ts",
      "controllers/threadsController.ts",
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
