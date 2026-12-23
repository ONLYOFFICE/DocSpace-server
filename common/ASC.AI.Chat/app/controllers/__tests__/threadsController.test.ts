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

const engine = { touch: vi.fn(), openOrCreate: vi.fn(), create: vi.fn(), regenerateTitle: vi.fn() };
// The scope check before a provider call (storage/modelCallAccess.ts) asks the AI service with
// `POST internal/ai/modelCalls`; a stand-in that answers lets the code under test go on.
vi.mock("../../storage/modelCallAccess.js", () => ({
  assertModelCallAccess: vi.fn(() => Promise.resolve()),
}));
vi.mock("@onlyoffice/ai-chat/core", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@onlyoffice/ai-chat/core")>();
  return {
    ...actual,
    ThreadsEngine: class {
      touch = engine.touch;
      openOrCreate = engine.openOrCreate;
      create = engine.create;
      regenerateTitle = engine.regenerateTitle;
    },
    AssignmentsEngine: class {
      tryResolveForAction = vi.fn();
    },
  };
});
const readById = vi.fn();
// HttpStorageAdapter: the base of the resolve engine's storage in assignmentsController, which
// the thread gate calls; the engine class itself is the mock above.
// The access gate (aiAccess.ts) reads the tool prefs; a stand-in that answers lets the route go on.
const toolPrefs = vi.hoisted(() => ({ readDisabled: vi.fn(async () => ({})) }));
vi.mock("../../storage/index.js", () => ({
  storage: { profiles: { readById }, toolPrefs },
  HttpStorageAdapter: class {},
}));
const assertEntityAccessible = vi.fn(async () => {});
vi.mock("../../storage/docspaceFilesApi.js", () => ({
  DocspaceApiHttpError: class extends Error {},
  assertEntityAccessible,
  primeSourceMeta: vi.fn(async () => {}),
}));
const markForwardHeadersToProvider = vi.fn();
vi.mock("../../requestContext.js", () => ({
  getSourceMeta: vi.fn(),
  markForwardHeadersToProvider,
}));
const readAiProjectChatContext = vi.fn();
vi.mock("../../storage/aiProjectChatContext.js", () => ({ readAiProjectChatContext }));

const { threadsController } = await import("../threadsController.js");
const { handlerSettled } = await import("../_helpers.js");

type Handler = (req: unknown, res: unknown, next: (e?: unknown) => void) => unknown;

const run = async (name: keyof typeof threadsController, body: unknown) => {
  const res = { status: vi.fn(), json: vi.fn() };
  res.status.mockReturnValue(res);
  const next = vi.fn();
  (threadsController[name] as unknown as Handler)({ body, query: {} }, res, next);
  await handlerSettled(res);
  return {
    status: res.status.mock.calls[0]?.[0] as number | undefined,
    body: res.json.mock.calls[0]?.[0],
  };
};

const profile = { id: "p1", name: "Chatty" };
const FIRST = { role: "user", content: [{ type: "text", text: "hi" }] };

beforeEach(() => {
  engine.touch.mockReset().mockResolvedValue(undefined);
  engine.openOrCreate.mockReset().mockResolvedValue({ thread: { id: "t1" } });
  engine.create.mockReset().mockResolvedValue({ threadId: "t1" });
  markForwardHeadersToProvider.mockReset();
  readById.mockReset().mockResolvedValue(profile);
  readAiProjectChatContext.mockReset().mockResolvedValue(undefined);
});

describe("threadsController.touch", () => {
  it.each([[{}], [null], [[undefined, "p1"]], [{ threadId: 7 }]])(
    "answers 400 for the body %j, with no thread id",
    async (body) => {
      expect((await run("touch", body)).status).toBe(400);
      expect(engine.touch).not.toHaveBeenCalled();
    },
  );

  it("touches the thread the widget names", async () => {
    expect((await run("touch", ["t1", "p1"])).body).toEqual({ success: true });
    expect(engine.touch).toHaveBeenCalledWith("t1", "p1");
  });
});

describe("threadsController.openOrCreate in an AI project", () => {
  const body = { profile: { id: "p1" }, entityId: "12", firstMessage: FIRST };

  it("refuses to create a thread for a caller who may not chat in it", async () => {
    readAiProjectChatContext.mockResolvedValue({ canChat: false });
    const outcome = await run("openOrCreate", body);
    expect(outcome.status).toBe(403);
    expect(engine.openOrCreate).not.toHaveBeenCalled();
  });

  it("refuses to create a thread while the project's model is unavailable", async () => {
    readAiProjectChatContext.mockResolvedValue({ canChat: true, profileAvailable: false });
    const outcome = await run("openOrCreate", body);
    expect(outcome.status).toBe(409);
    expect(engine.openOrCreate).not.toHaveBeenCalled();
  });

  it("creates one for a caller who may chat", async () => {
    readAiProjectChatContext.mockResolvedValue({
      canChat: true,
      profileAvailable: true,
      effectiveProfileId: "p1",
    });
    expect((await run("openOrCreate", body)).body).toEqual({ thread: { id: "t1" } });
  });

  it("opens an existing thread without the creation gate", async () => {
    readAiProjectChatContext.mockResolvedValue({ canChat: false });
    const outcome = await run("openOrCreate", { ...body, threadId: "t1" });
    expect(outcome.body).toEqual({ thread: { id: "t1" } });
    expect(readAiProjectChatContext).not.toHaveBeenCalled();
  });

  it("creates one outside a project as before", async () => {
    expect(
      (await run("openOrCreate", { profile: { id: "p1" }, firstMessage: FIRST })).body,
    ).toEqual({
      thread: { id: "t1" },
    });
  });
});

describe("threadsController.openOrCreate creating from the first message (Bug 82826)", () => {
  it("marks the forwarded headers before the profile is resolved, so the title call is authorized", async () => {
    let markedBeforeRead = false;
    readById.mockImplementation(async () => {
      markedBeforeRead = markForwardHeadersToProvider.mock.calls.length > 0;
      return profile;
    });
    await run("openOrCreate", { profile: { id: "p1" }, firstMessage: FIRST });
    expect(markedBeforeRead).toBe(true);
  });
});

describe("a thread in an AI project runs on the project's model (Bug 82915)", () => {
  const project = { canChat: true, profileAvailable: true, effectiveProfileId: "p-project" };
  const projectProfile = { id: "p-project", name: "Project model" };

  beforeEach(() => {
    readAiProjectChatContext.mockResolvedValue(project);
    readById.mockImplementation(async (id: string) =>
      id === "p-project" ? projectProfile : profile,
    );
  });

  it("threads/create stores the project's model instead of the profileId sent", async () => {
    await run("create", { title: "T", profileId: "p1", entityId: "12" });
    expect(engine.create).toHaveBeenCalledWith({
      title: "T",
      profileId: "p-project",
      entityId: "12",
    });
  });

  it("threads/create keeps the caller's profile outside a project", async () => {
    readAiProjectChatContext.mockResolvedValue(undefined);
    await run("create", { title: "T", profileId: "p1" });
    expect(engine.create).toHaveBeenCalledWith({ title: "T", profileId: "p1" });
  });

  it("open-or-create creates the thread and its title on the project's model", async () => {
    await run("openOrCreate", {
      profile: { id: "p1" },
      profileId: "p1",
      entityId: "12",
      firstMessage: FIRST,
    });
    expect(engine.openOrCreate).toHaveBeenCalledWith(
      expect.objectContaining({ profile: projectProfile, profileId: "p-project" }),
    );
  });
});

describe("threadsController.openOrCreate without a usable first message (Bug 82826, deviation A23)", () => {
  it("creates an empty thread under the fallback title when no firstMessage is sent", async () => {
    engine.create.mockResolvedValue({ threadId: "t-new" });
    const outcome = await run("openOrCreate", { profile: { id: "p1" }, profileId: "p1" });
    expect(outcome.body).toEqual({ threadId: "t-new", title: "New chat", priorMessages: [] });
    expect(engine.create).toHaveBeenCalledWith({ title: "New chat", profileId: "p1" });
    expect(engine.openOrCreate).not.toHaveBeenCalled();
  });

  it("stores the project's model on the empty thread inside an AI project", async () => {
    readAiProjectChatContext.mockResolvedValue({
      canChat: true,
      profileAvailable: true,
      effectiveProfileId: "p-project",
    });
    readById.mockImplementation(async (id: string) => ({ id, name: id }));
    await run("openOrCreate", { profile: { id: "p1" }, profileId: "p1", entityId: "12" });
    expect(engine.create).toHaveBeenCalledWith({
      title: "New chat",
      entityId: "12",
      profileId: "p-project",
    });
  });

  it.each([
    ["a string", "hi"],
    ["a message with no role", { content: [] }],
  ])(
    "answers 400 for a firstMessage that is %s and creates nothing",
    async (_what, firstMessage) => {
      const outcome = await run("openOrCreate", { profile: { id: "p1" }, firstMessage });
      expect(outcome.status).toBe(400);
      expect(engine.create).not.toHaveBeenCalled();
      expect(engine.openOrCreate).not.toHaveBeenCalled();
    },
  );
});

describe("threadsController.regenerateTitle (Bug 82828, the cause of Bug 82826)", () => {
  it("marks the forwarded headers before the profile is resolved, so the title call is authorized", async () => {
    engine.regenerateTitle.mockResolvedValue("Quarterly report");
    let markedBeforeRead = false;
    readById.mockImplementation(async () => {
      markedBeforeRead = markForwardHeadersToProvider.mock.calls.length > 0;
      return profile;
    });
    const outcome = await run("regenerateTitle", ["t1", { id: "p1" }]);
    expect(outcome.body).toEqual({ title: "Quarterly report" });
    expect(markedBeforeRead).toBe(true);
  });
});
