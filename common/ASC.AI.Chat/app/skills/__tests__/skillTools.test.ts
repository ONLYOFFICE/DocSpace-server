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

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import { fileDto, folderDto } from "../../__tests__/fixtures/filesApi.js";
import { inRequestContext } from "../../__tests__/helpers/http.js";
import { afterUpstreamTimeout } from "../../__tests__/helpers/time.js";
import {
  docspaceError,
  http,
  HttpResponse,
  stalled,
  useUpstream,
} from "../../__tests__/helpers/upstream.js";
import logger from "../../log.js";
import { MAX_INSTRUCTIONS_CHARS, skillTools } from "../skillTools.js";

// The Files API is stubbed at the network: the round's folder and the upload of the skill.

const upstream = useUpstream();

// GET api/2.0/files/folder/{folderId} (FoldersController.GetFolderInfo): the round's folder.
const FOLDER = "*/api/2.0/files/folder/30";
// POST api/2.0/files/{folderId}/insert (UploadController.InsertFile).
const INSERT = "*/api/2.0/files/:folderId/insert";

/** An Instructions room: `FolderType.InstructionsRoom` and `RoomType.InstructionsRoom`. */
const skillSet = (overrides: Record<string, unknown> = {}) =>
  folderDto({ type: 38, roomType: 10, ...overrides });

/** What the Files API was asked to store. */
interface Insert {
  folder: string;
  title: string;
  type: string;
  text: string;
}
let inserts: Insert[];

const SKILL = {
  title: "Sales report",
  description: "Drafts the weekly sales report. Use when asked for a sales summary.",
  instructions: "# Sales report\n\n1. Collect the numbers.\n2. Write the summary.",
};

const offered = (entity: string | undefined = "30") =>
  inRequestContext({ authorization: "Bearer user" }, () => skillTools.getTools(entity));

const call = (
  args: unknown = SKILL,
  entity: string | undefined = "30",
  tool = "create_skill",
): Promise<unknown> =>
  inRequestContext({ authorization: "Bearer user" }, () =>
    skillTools.callTool(tool, args as Record<string, unknown>, entity),
  );

const reads = (): number =>
  upstream.seen.filter((request) => request.path.includes("/files/folder/")).length;

beforeEach(() => {
  inserts = [];
  vi.spyOn(logger, "info").mockImplementation(() => logger);
  upstream.use(
    http.get(FOLDER, () => HttpResponse.json(skillSet())),
    http.post(INSERT, async ({ request, params }) => {
      const form = await request.formData();
      const file = form.get("file") as File;
      const title = String(form.get("title"));
      inserts.push({
        folder: String(params["folderId"]),
        title,
        type: file.type,
        text: await file.text(),
      });
      return HttpResponse.json(fileDto({ id: 101, title }));
    }),
  );
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe("who is offered create_skill", () => {
  it("offers it in an Instructions room the caller may create files in", async () => {
    const groups = await offered();

    expect(Object.keys(groups)).toEqual(["skills"]);
    expect(groups["skills"]?.map((tool) => tool.name)).toEqual(["create_skill"]);
    expect(groups["skills"]?.[0]).toMatchObject({
      serverType: "skills",
      requireApproval: true,
      enabled: true,
      inputSchema: { required: ["title", "description", "instructions"] },
    });
  });

  it("knows the room by either of its two types", async () => {
    upstream.use(http.get(FOLDER, () => HttpResponse.json(skillSet({ roomType: undefined }))));
    expect(Object.keys(await offered())).toEqual(["skills"]);

    upstream.use(http.get(FOLDER, () => HttpResponse.json(skillSet({ type: undefined }))));
    expect(Object.keys(await offered())).toEqual(["skills"]);
  });

  it.each([
    ["a room of another type", () => HttpResponse.json(folderDto())],
    ["a knowledge base", () => HttpResponse.json(folderDto({ type: 39, roomType: 11 }))],
    ["a folder inside a set of skills", () => HttpResponse.json(folderDto({ type: 0 }))],
    [
      "an Instructions room the caller cannot create in",
      () => HttpResponse.json(skillSet({ security: { Read: true, Create: false } })),
    ],
    ["a folder that does not exist", () => docspaceError(404)],
  ])("offers nothing in %s", async (_name, answer) => {
    upstream.use(http.get(FOLDER, answer));

    expect(await offered()).toEqual({});
  });

  it("offers nothing outside a folder, and asks the portal for nothing", async () => {
    expect(await skillTools.getTools()).toEqual({});
    expect(upstream.seen).toEqual([]);
  });

  it.each([
    ["a portal that answers 500", () => docspaceError(500)],
    ["a portal that does not answer", () => stalled()],
  ])("leaves the tool out of a round with %s, which goes on", async (_name, answer) => {
    const warn = vi.spyOn(logger, "warn").mockImplementation(() => logger);
    upstream.use(http.get(FOLDER, answer));

    expect(await afterUpstreamTimeout(() => offered())).toEqual({ value: {} });
    expect(warn).toHaveBeenCalledTimes(1);
  });
});

describe("create_skill", () => {
  it("saves the skill into the round's room as <title>.md, with the frontmatter written here", async () => {
    const answer = await call();

    expect(JSON.parse(answer as string)).toEqual({
      created: true,
      fileId: "101",
      title: "Sales report.md",
      name: "sales-report",
    });
    expect(inserts).toEqual([
      {
        folder: "30",
        title: "Sales report.md",
        type: "text/markdown",
        text:
          '---\nname: "sales-report"\ndescription: "Drafts the weekly sales report. Use when asked for a sales summary."\n---\n\n' +
          "# Sales report\n\n1. Collect the numbers.\n2. Write the summary.\n",
      },
    ]);
  });

  it("drops a frontmatter the model wrote into the instructions, and cleans the title and the description", async () => {
    await call({
      title: ' "Sales: report".md ',
      description: "Drafts <b>the</b> report.\nUse when asked.",
      instructions: '---\nname: other\ndescription: other\n---\n\n# Sales report\n\nRules.',
    });

    expect(inserts[0]?.title).toBe("Sales report.md");
    expect(inserts[0]?.text).toBe(
      '---\nname: "sales-report"\ndescription: "Drafts the report. Use when asked."\n---\n\n# Sales report\n\nRules.\n',
    );
  });

  it.each([
    ["no arguments", null, "requires 'title', 'description' and 'instructions'"],
    ["arguments that are not an object", "skill", "requires 'title', 'description'"],
    ["a title that is not a string", { ...SKILL, title: 7 }, "requires 'title', 'description'"],
    ["a description that is not a string", { ...SKILL, description: null }, "requires 'title'"],
    ["instructions that are not a string", { ...SKILL, instructions: ["a"] }, "requires 'title'"],
    ["a title without a letter or a digit", { ...SKILL, title: "!!! ---" }, "'title' must"],
    ["a description of tags only", { ...SKILL, description: "<b></b>" }, "'description' must"],
    [
      "instructions over the limit",
      { ...SKILL, instructions: "a".repeat(MAX_INSTRUCTIONS_CHARS + 1) },
      `over ${MAX_INSTRUCTIONS_CHARS} characters`,
    ],
    ["blank instructions", { ...SKILL, instructions: " \n " }, "'instructions' is empty"],
    [
      "instructions of a frontmatter only",
      { ...SKILL, instructions: "---\nname: a\ndescription: b\n---\n" },
      "'instructions' is empty",
    ],
  ])("refuses %s before the portal is asked", async (_name, args, said) => {
    const answer = await call(args);

    expect(answer).toContain(said);
    expect(answer).toContain("Nothing was created.");
    expect(upstream.seen).toEqual([]);
  });

  it.each([
    ["a room of another type", () => HttpResponse.json(folderDto())],
    ["a knowledge base", () => HttpResponse.json(folderDto({ type: 39, roomType: 11 }))],
    ["a folder inside a set of skills", () => HttpResponse.json(folderDto({ type: 0 }))],
    [
      "a room the caller cannot create in",
      () => HttpResponse.json(skillSet({ security: { Read: true, Create: false } })),
    ],
    ["a folder that does not exist", () => docspaceError(404)],
  ])("writes nothing into %s", async (_name, answer) => {
    upstream.use(http.get(FOLDER, answer));

    expect(await call()).toBe(
      "The room is not a set of skills the user can create files in. Nothing was created.",
    );
    expect(inserts).toEqual([]);
  });

  it("writes nothing outside a folder, and asks the portal for nothing", async () => {
    expect(await call(SKILL, "")).toBe(
      "Skills are created in a set of skills, and this conversation is in no room. Nothing was created.",
    );
    expect(upstream.seen).toEqual([]);
  });

  it("answers for another tool's name without doing anything", async () => {
    expect(await call(SKILL, "30", "install_plugin")).toBe('Unknown tool "install_plugin"');
    expect(upstream.seen).toEqual([]);
  });

  it("reads the room again for the call, whatever a round offered", async () => {
    await offered();
    await call();

    expect(reads()).toBe(2);
  });

  it.each([
    ["500", () => docspaceError(500), "it answered 500"],
    ["no answer", () => stalled(), "an internal error"],
  ])("says that nothing was created when the room's read gets %s", async (_name, answer, said) => {
    vi.spyOn(logger, "warn").mockImplementation(() => logger);
    upstream.use(http.get(FOLDER, answer));

    const { value } = (await afterUpstreamTimeout(() => call())) as { value: string };

    expect(value).toContain(said);
    expect(value).toContain("Nothing was created.");
    expect(inserts).toEqual([]);
  });

  it("names the status of a save the portal refused", async () => {
    vi.spyOn(logger, "warn").mockImplementation(() => logger);
    upstream.use(http.post(INSERT, () => docspaceError(403, "The room holds 50 skills")));

    const answer = await call();

    expect(answer).toBe(
      "The workspace refused to save the skill: it answered 403. Nothing was created.",
    );
    expect(answer).not.toContain("50 skills");
  });

  it.each([
    ["a 500", () => docspaceError(500)],
    ["no answer", () => stalled()],
    ["an answer that names no file", () => HttpResponse.json({ response: {} })],
  ])("says the skill may exist when the save gets %s", async (_name, answer) => {
    vi.spyOn(logger, "warn").mockImplementation(() => logger);
    upstream.use(http.post(INSERT, answer));

    const { value } = (await afterUpstreamTimeout(() => call())) as { value: string };

    expect(value).toContain("the skill may or may not have been created");
    expect(value).not.toContain("Nothing was created");
  });
});
