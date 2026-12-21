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

import { SKILLS_TYPE as ENGINE_SKILLS_TYPE } from "@onlyoffice/ai-chat/core";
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
import { markAiProjectRound } from "../../requestContext.js";
import { MAX_DESCRIPTION_LENGTH } from "../generateSkill.js";
import { MAX_INSTRUCTIONS_CHARS, skillTools } from "../skillTools.js";

// The Files API is stubbed at the network: the round's folder and the upload of the skill.

const upstream = useUpstream();

// GET api/2.0/files/folder/{folderId} (FoldersController.GetFolderInfo): the round's folder.
const FOLDER = "*/api/2.0/files/folder/30";
// POST api/2.0/files/{folderId}/insert (UploadController.InsertFile).
const INSERT = "*/api/2.0/files/:folderId/insert";
// GET api/2.0/files/rooms/skills (AiHubController.GetRoomsSkills): the skills the room holds.
const CATALOG = "*/api/2.0/files/rooms/skills";

/** The catalog's answer for the round's room with the given skills. */
const catalogOf = (skills: unknown[] = []) =>
  HttpResponse.json({ response: { rooms: [{ id: 30, title: "Set", skills }] } });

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
    http.get(CATALOG, () => catalogOf()),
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

    expect(Object.keys(groups)).toEqual(["skill-create"]);
    expect(groups["skill-create"]?.map((tool) => tool.name)).toEqual(["create_skill"]);
    expect(groups["skill-create"]?.[0]).toMatchObject({
      serverType: "skill-create",
      requireApproval: true,
      enabled: true,
      inputSchema: { required: ["title", "description", "instructions"] },
    });
  });

  it("offers it under a group of its own, not the engine's group of read_skill", async () => {
    expect(Object.keys(await offered())).not.toContain(ENGINE_SKILLS_TYPE);
  });

  it("knows the room by either of its two types", async () => {
    upstream.use(http.get(FOLDER, () => HttpResponse.json(skillSet({ roomType: undefined }))));
    expect(Object.keys(await offered())).toEqual(["skill-create"]);

    upstream.use(http.get(FOLDER, () => HttpResponse.json(skillSet({ type: undefined }))));
    expect(Object.keys(await offered())).toEqual(["skill-create"]);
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
    ["a folder the caller may not read", () => docspaceError(403)],
  ])("offers nothing in %s, and logs no failure", async (_name, answer) => {
    const warn = vi.spyOn(logger, "warn").mockImplementation(() => logger);
    upstream.use(http.get(FOLDER, answer));

    expect(await offered()).toEqual({});
    expect(warn).not.toHaveBeenCalled();
  });

  it("offers nothing outside a folder, and asks the portal for nothing", async () => {
    expect(await skillTools.getTools()).toEqual({});
    expect(upstream.seen).toEqual([]);
  });

  it.each([
    ["a portal that answers 500", () => docspaceError(500)],
    ["a portal that does not answer", () => stalled()],
    ["a portal whose answer cannot be read", () => HttpResponse.text("<html>")],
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
      description: SKILL.description,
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
      "a description over the limit",
      { ...SKILL, description: "a".repeat(MAX_DESCRIPTION_LENGTH + 1) },
      `'description' is over ${MAX_DESCRIPTION_LENGTH} characters`,
    ],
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

  it("saves a description of the longest length whole, and answers with it", async () => {
    const description = "a".repeat(MAX_DESCRIPTION_LENGTH);

    const answer = JSON.parse((await call({ ...SKILL, description })) as string) as {
      description: string;
    };

    expect(answer.description).toBe(description);
    expect(inserts[0]?.text).toContain(`description: "${description}"`);
  });

  it.each([
    ["open with a rule", "---\n# Sales report\nIntro.\n---\n1. Collect the numbers."],
    ["are one fenced block of another language", "```text\nDear {name},\n```"],
    ["start and end with a fenced block", "```md\nA\n```\n\nThen:\n\n```md\nB\n```"],
    [
      "are one block of another language that opens like a frontmatter",
      "```yaml\n---\nname: example\n---\nkey: value\n```",
    ],
    [
      "start and end with a fenced block, the first opening like a frontmatter",
      "```md\n---\nname: a\n---\nX\n```\n\nThen:\n\n```md\nB\n```",
    ],
    [
      "start and end with a block, the last without a language",
      "```md\nA\n```\n\nThen:\n\n```\nB\n```",
    ],
    ["are wrapped in a fence left open inside", "```markdown\n# T\n\n```text\nDear\n```"],
  ])("saves instructions that %s as they came", async (_name, instructions) => {
    await call({ ...SKILL, instructions });

    expect(inserts[0]?.text.endsWith(`---\n\n${instructions}\n`)).toBe(true);
  });

  it.each([
    ["a markdown fence", "```markdown\n# Sales report\n\nRules.\n```"],
    ["an md fence", "```md\n# Sales report\n\nRules.\n```"],
    ["a fence without a language", "```\n# Sales report\n\nRules.\n```"],
    [
      "a markdown fence around a frontmatter",
      "```markdown\n---\nname: other\ndescription: other\n---\n# Sales report\n\nRules.\n```",
    ],
    ["a fence that ends in spaces", "```Markdown \n# Sales report\n\nRules.\n``` "],
    ["a markdown fence with CRLF line ends", "```markdown\r\n# Sales report\r\n\r\nRules.\r\n```"],
  ])("saves instructions wrapped whole in %s without it", async (_name, instructions) => {
    await call({ ...SKILL, instructions });

    expect(inserts[0]?.text.endsWith("---\n\n# Sales report\n\nRules.\n")).toBe(true);
  });

  const TEMPLATE = "# T\n\nTemplate:\n\n```text\nDear {name}\n```\n\nEnd.";

  it.each([
    ["with a block of its own", `\`\`\`markdown\n${TEMPLATE}\n\`\`\``],
    [
      "with a frontmatter and a block of its own",
      `\`\`\`markdown\n---\nname: o\ndescription: o\n---\n${TEMPLATE}\n\`\`\``,
    ],
  ])("unwraps a skill %s, keeping the block", async (_name, instructions) => {
    await call({ ...SKILL, instructions });

    expect(inserts[0]?.text.endsWith(`"\n---\n\n${TEMPLATE}\n`)).toBe(true);
  });

  it("unwraps a skill whose own block closes with a fence that ends in spaces", async () => {
    const skill = "# T\n\n```text\nDear\n``` \n\nEnd.";

    await call({ ...SKILL, instructions: `\`\`\`markdown\n${skill}\n\`\`\`` });

    expect(inserts[0]?.text.endsWith(`"\n---\n\n${skill}\n`)).toBe(true);
  });

  it("refuses a fence with nothing in it", async () => {
    const answer = await call({ ...SKILL, instructions: "```markdown\n```" });

    expect(answer).toContain("'instructions' is empty");
    expect(upstream.seen).toEqual([]);
  });

  it.each([
    ["names the skill only", "---\nname: other\n---\n\n# Sales report\n\nRules."],
    ["describes the skill only", "---\ndescription: other\n---\n\n# Sales report\n\nRules."],
  ])("drops a leading block that %s", async (_name, instructions) => {
    await call({ ...SKILL, instructions });

    expect(inserts[0]?.text.endsWith('"\n---\n\n# Sales report\n\nRules.\n')).toBe(true);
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
    ["a room the caller may no longer read", () => docspaceError(403)],
  ])("writes nothing into %s", async (_name, answer) => {
    upstream.use(http.get(FOLDER, answer));

    expect(await call()).toBe(
      "The room is not a set of skills the user can create files in. Nothing was created.",
    );
    expect(inserts).toEqual([]);
  });

  it("refuses a skill whose name the set of skills already holds", async () => {
    upstream.use(
      http.get(CATALOG, () =>
        catalogOf([{ id: 7, name: "sales-report", description: "The first one." }]),
      ),
    );

    expect(await call()).toBe(
      'A skill named "sales-report" already exists in this set of skills. Nothing was created. Give the new skill another title, or tell the user to edit the existing one in the room.',
    );
    expect(inserts).toEqual([]);
  });

  it("saves a skill beside skills of other names", async () => {
    upstream.use(
      http.get(CATALOG, () => catalogOf([{ id: 7, name: "sales-plan", description: "Another." }])),
    );

    expect(JSON.parse(String(await call()))).toMatchObject({ created: true, name: "sales-report" });
    expect(inserts).toHaveLength(1);
  });

  it.each([
    ["answers 500", () => docspaceError(500), "the workspace answered 500"],
    ["names no rooms", () => HttpResponse.json({ response: {} }), "could not be read"],
    ["leaves the room out", () => HttpResponse.json({ response: { rooms: [] } }), "answered 404"],
  ])("writes nothing while the catalog of skills %s", async (_name, answer, said) => {
    vi.spyOn(logger, "warn").mockImplementation(() => logger);
    upstream.use(http.get(CATALOG, answer));

    const value = String(await call());

    expect(value).toContain(said);
    expect(value).toContain("Nothing was created.");
    expect(inserts).toEqual([]);
  });

  // The folder of a project round is a context folder picked in the project, not a room the
  // user has open: an Instructions room there gets no skill.
  it("is not offered and writes nothing in a round of an AI project, asking the portal for nothing", async () => {
    const [groups, answer] = await inRequestContext({ authorization: "Bearer user" }, async () => {
      markAiProjectRound();
      return [
        await skillTools.getTools("30"),
        await skillTools.callTool("create_skill", SKILL, "30"),
      ];
    });

    expect(groups).toEqual({});
    expect(answer).toBe(
      "Skills are created in a set of skills the user has open, and this conversation is in an AI project. Nothing was created.",
    );
    expect(upstream.seen).toEqual([]);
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

  it("checks the room in the request that runs the call, whatever another request offered", async () => {
    await offered();
    await call();

    expect(reads()).toBe(2);
    expect(inserts).toHaveLength(1);
  });

  it("shares one read of the room between the offer and the call of one request", async () => {
    await inRequestContext({ authorization: "Bearer user" }, async () => {
      await skillTools.getTools("30");
      await skillTools.callTool("create_skill", SKILL, "30");
    });

    expect(reads()).toBe(1);
    expect(inserts).toHaveLength(1);
  });

  it.each([
    ["500", () => docspaceError(500), "the workspace answered 500"],
    ["no answer", () => stalled(), "an internal error"],
    ["an answer that cannot be read", () => HttpResponse.text("<html>"), "could not be read"],
  ])("says that nothing was created when the room's read gets %s", async (_name, answer, said) => {
    vi.spyOn(logger, "warn").mockImplementation(() => logger);
    upstream.use(http.get(FOLDER, answer));

    const { value } = (await afterUpstreamTimeout(() => call())) as { value: string };

    expect(value).toContain(said);
    expect(value).toContain("Nothing was created.");
    expect(inserts).toEqual([]);
  });

  // A room at its limit of skills: `FileDao.EnsureSkillsLimitAsync` throws an `ArgumentException`
  // with `ErrorMessage_InstructionsRoomSkillsLimit`, which `UnhandledExceptionMiddleware` answers
  // as a 400.
  it("names the status of a save the portal refused", async () => {
    vi.spyOn(logger, "warn").mockImplementation(() => logger);
    upstream.use(
      http.post(INSERT, () =>
        docspaceError(400, "An instructions room can contain at most 100 skills"),
      ),
    );

    const answer = await call();

    expect(answer).toBe(
      "The workspace refused to save the skill: it answered 400. Nothing was created.",
    );
    expect(answer).not.toContain("100 skills");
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
