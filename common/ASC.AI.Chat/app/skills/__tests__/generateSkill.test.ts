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

import { beforeEach, describe, expect, it, vi } from "vitest";

// The scope check before a provider call (storage/modelCallAccess.ts) asks the AI service with
// `POST internal/ai/modelCalls`; a stand-in that answers lets the code under test go on.
vi.mock("../../storage/modelCallAccess.js", () => ({
  assertModelCallAccess: vi.fn(() => Promise.resolve()),
}));
vi.mock("../../requestContext.js", () => ({ markForwardHeadersToProvider: vi.fn() }));
vi.mock("../../storage/index.js", () => ({
  storage: { assignments: { readByType: vi.fn() }, profiles: { readById: vi.fn() } },
}));
vi.mock("../../storage/docspaceFilesApi.js", () => ({ getFolderInfo: vi.fn() }));
vi.mock("../../forms/suggestedQuestions.js", () => ({
  extractText: (message: { content: string }) => message.content,
}));
const customSync = vi.fn();
vi.mock("@onlyoffice/ai-chat/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  customSync,
}));

const { storage } = await import("../../storage/index.js");
const { getFolderInfo } = await import("../../storage/docspaceFilesApi.js");
const {
  buildSkillFile,
  cleanDescription,
  cleanTitle,
  generateSkill,
  NoSkillProfileError,
  parseSkill,
  toSkillName,
} = await import("../generateSkill.js");

const PROFILE = { id: "p1", name: "GPT", modelId: "gpt-x" };
const INSTRUCTIONS_ROOM = { folderType: 38, roomType: 10, canCreate: true };

describe("toSkillName", () => {
  it("lower-cases the title and folds everything else into single hyphens", () => {
    expect(toSkillName("  Sales Report: Q3 (draft)!  ")).toBe("sales-report-q3-draft");
    expect(toSkillName("Отчёт по продажам")).toBe("отчёт-по-продажам");
    expect(toSkillName("snake_case__name")).toBe("snake-case-name");
  });

  it("is empty when nothing is left and stays within 64 characters", () => {
    expect(toSkillName("!!! ---")).toBe("");
    const long = toSkillName(`${"a".repeat(63)} b`);
    expect(long).toBe("a".repeat(63));
  });
});

describe("cleanDescription", () => {
  it("flattens the text and drops tags and angle brackets", () => {
    expect(cleanDescription("Drafts <b>reports</b>.\n  Use when a > b.")).toBe(
      "Drafts reports. Use when a b.",
    );
  });

  it("cuts a long text at a word boundary within the limit", () => {
    const cut = cleanDescription("word ".repeat(400));
    expect(cut.length).toBeLessThanOrEqual(1024);
    expect(cut.endsWith("word...")).toBe(true);
  });
});

describe("parseSkill", () => {
  it("splits the frontmatter description from the body", () => {
    expect(
      parseSkill('---\nname: x\ndescription: "Does things. Use when asked."\n---\n\n# X\n\nBody'),
    ).toEqual({
      name: "x",
      description: "Does things. Use when asked.",
      body: "# X\n\nBody",
    });
  });

  it("reads a block scalar and unwraps a code fence", () => {
    expect(
      parseSkill(
        "```markdown\n---\nname: x\ndescription: >\n  Line one\n  line two\n---\n# X\n```",
      ),
    ).toEqual({
      name: "x",
      description: "Line one line two",
      body: "# X",
    });
  });

  it("takes an answer without frontmatter as the body", () => {
    expect(parseSkill("# X\n\nBody")).toEqual({ body: "# X\n\nBody" });
  });
});

describe("cleanTitle", () => {
  it("keeps a plain title and drops what a file title cannot hold", () => {
    expect(cleanTitle("Sales report")).toBe("Sales report");
    expect(cleanTitle('  "Sales: report?".md ')).toBe("Sales report");
  });

  it("is empty without a letter or a digit and stays within 64 characters", () => {
    expect(cleanTitle("--- !!!")).toBe("");
    const cut = cleanTitle("word ".repeat(30));
    expect(cut.length).toBeLessThanOrEqual(64);
    expect(cut.endsWith("word")).toBe(true);
  });
});

describe("buildSkillFile", () => {
  it("quotes both scalars", () => {
    expect(buildSkillFile("true", 'Says "hi"', "# X")).toBe(
      '---\nname: "true"\ndescription: "Says \\"hi\\""\n---\n\n# X\n',
    );
  });
});

describe("generateSkill", () => {
  const input = { destId: "42", title: "Sales Report", description: "Write weekly sales reports" };

  beforeEach(() => {
    vi.mocked(getFolderInfo).mockResolvedValue(INSTRUCTIONS_ROOM);
    vi.mocked(storage.assignments.readByType).mockImplementation(async (type) =>
      type === "Default" ? "p1" : null,
    );
    vi.mocked(storage.profiles.readById).mockResolvedValue(PROFILE as never);
  });

  it("writes the frontmatter itself and returns the file without saving it", async () => {
    customSync.mockResolvedValue({
      content:
        "---\nname: other\ndescription: Writes <i>weekly</i> sales reports.\n---\n# Sales report\n\n1. Do it.",
    });

    await expect(generateSkill(input)).resolves.toEqual({
      title: "Sales Report",
      name: "sales-report",
      content:
        '---\nname: "sales-report"\ndescription: "Writes weekly sales reports."\n---\n\n# Sales report\n\n1. Do it.\n',
    });
  });

  it("takes the title the model wrote when none was given", async () => {
    customSync.mockResolvedValue({
      content:
        '---\nname: "Weekly Sales Report"\ndescription: Writes weekly sales reports.\n---\n# Report\n\nBody',
    });
    const { title: _title, ...untitled } = input;

    await expect(generateSkill(untitled)).resolves.toEqual({
      title: "Weekly Sales Report",
      name: "weekly-sales-report",
      content:
        '---\nname: "weekly-sales-report"\ndescription: "Writes weekly sales reports."\n---\n\n# Report\n\nBody\n',
    });
    const [request] = customSync.mock.calls.at(-1)!;
    expect(JSON.stringify(request)).not.toContain("Skill name:");
  });

  it("names an untitled skill after its heading when the model wrote no name", async () => {
    customSync.mockResolvedValue({ content: "# Invoice check\n\nBody" });
    const result = await generateSkill({ ...input, title: "  " });
    expect(result).toMatchObject({ title: "Invoice check", name: "invoice-check" });
  });

  it("answers 502 when an untitled skill comes back without a name", async () => {
    customSync.mockResolvedValue({ content: "Just a body" });
    await expect(generateSkill({ ...input, title: undefined })).rejects.toMatchObject({
      status: 502,
    });
  });

  it("refuses a given title without a letter or a digit", async () => {
    customSync.mockClear();
    await expect(generateSkill({ ...input, title: "!!!" })).rejects.toMatchObject({ status: 400 });
    expect(customSync).not.toHaveBeenCalled();
  });

  it("falls back to the user's words when the model wrote no description", async () => {
    customSync.mockResolvedValue({ content: "# Sales report\n\nBody" });
    const { content } = await generateSkill(input);
    expect(content).toContain('description: "Write weekly sales reports"');
  });

  it("passes the description to the model as written, angle brackets included", async () => {
    customSync.mockResolvedValue({ content: "# Invoices\n\nBody" });
    await generateSkill({
      ...input,
      description: "Flag invoices where the total < 100 EUR.\nThen check List<String> fields.",
    });
    const [request] = customSync.mock.calls.at(-1)!;
    expect(JSON.stringify(request)).toContain(
      "Flag invoices where the total < 100 EUR.\\nThen check List<String> fields.",
    );
  });

  it("refuses a description of control characters only before calling the model", async () => {
    customSync.mockClear();
    await expect(
      generateSkill({ ...input, description: "\u0000\u0007\u001f" }),
    ).rejects.toMatchObject({ status: 400 });
    expect(customSync).not.toHaveBeenCalled();
  });

  it("refuses a folder that is not an Instructions room before calling the model", async () => {
    vi.mocked(getFolderInfo).mockResolvedValue({ folderType: 6, roomType: 2 });
    await expect(generateSkill(input)).rejects.toMatchObject({ status: 400 });
    expect(customSync).not.toHaveBeenCalled();
  });

  it("answers 503 without a profile", async () => {
    vi.mocked(storage.assignments.readByType).mockResolvedValue(null);
    await expect(generateSkill(input)).rejects.toBeInstanceOf(NoSkillProfileError);
  });
});

// `POST internal/ai/modelCalls` (ModelCallController), asked by storage/modelCallAccess.ts before
// the provider is called: the AI service refuses it to a token or an API key without the write
// scope, which these calls would otherwise never be asked for.
describe("generateSkill and the scope check of a model call", () => {
  it("rejects with the refusal of the AI service, before the profile is read or the model called", async () => {
    const { assertModelCallAccess } = await import("../../storage/modelCallAccess.js");
    const refusal = Object.assign(new Error("Forbidden"), { status: 403 });
    vi.mocked(assertModelCallAccess).mockRejectedValueOnce(refusal);
    vi.mocked(getFolderInfo).mockResolvedValue(INSTRUCTIONS_ROOM);
    vi.mocked(storage.profiles.readById).mockClear();
    customSync.mockClear();

    await expect(
      generateSkill({ destId: "42", title: "Sales Report", description: "Write weekly reports" }),
    ).rejects.toBe(refusal);

    expect(storage.profiles.readById).not.toHaveBeenCalled();
    expect(customSync).not.toHaveBeenCalled();
  });
});
