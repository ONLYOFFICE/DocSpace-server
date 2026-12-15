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

// The queue of a running round: what the stream routes hand the engine, and what
// `ai/queue-messages` takes for the round while its response is open.

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { listen, send, until } from "../../__tests__/helpers/rawHttp.js";
import { requestViolations, responseViolations } from "../../__tests__/helpers/schema.js";
import * as h from "./aiController.harness.js";

// The same boundary as the other aiController suites: the engine class, the storage (the
// access gate reads the tool preferences through it), the chat-context aggregate, the project
// binding, the context folders, the source, the custom MCP servers, the tools prompt and the
// thread gate.
vi.mock("@onlyoffice/ai-chat/core", async (original) => ({
  ...(await original<typeof import("@onlyoffice/ai-chat/core")>()),
  AIEngine: (await import("./aiController.harness.js")).FakeAIEngine,
}));
vi.mock("../../storage/index.js", async (original) => ({
  ...(await original<typeof import("../../storage/index.js")>()),
  storage: (await import("./aiController.harness.js")).storage,
}));
// The scope check before a provider call (storage/modelCallAccess.ts) asks the AI service with
// `POST internal/ai/modelCalls`; a stand-in that answers lets the code under test go on.
vi.mock("../../storage/modelCallAccess.js", () => ({
  assertModelCallAccess: vi.fn(() => Promise.resolve()),
}));
vi.mock("../../storage/chatContext.js", async () => {
  const h = await import("./aiController.harness.js");
  return {
    primeChatContext: h.primeChatContext,
    describeChatContextUsage: h.describeChatContextUsage,
  };
});
vi.mock("../../storage/aiProjectChatContext.js", async () => ({
  applyAiProjectChatContext: (await import("./aiController.harness.js")).applyAiProjectChatContext,
}));
vi.mock("../../storage/contextFolders.js", async (original) => {
  const h = await import("./aiController.harness.js");
  return {
    ...(await original<typeof import("../../storage/contextFolders.js")>()),
    resolveContextFolders: h.resolveContextFolders,
    resolveLocation: h.resolveLocation,
  };
});
vi.mock("../../storage/docspaceFilesApi.js", async (original) => ({
  ...(await original<typeof import("../../storage/docspaceFilesApi.js")>()),
  primeSourceMeta: (await import("./aiController.harness.js")).primeSourceMeta,
}));
vi.mock("../../tools/customTools.js", async (original) => ({
  ...(await original<typeof import("../../tools/customTools.js")>()),
  customToolsSource: { source: "custom" },
  primeCustomServers: (await import("./aiController.harness.js")).primeCustomServers,
}));
vi.mock("../../tools/httpToolsAdapter.js", async (original) => ({
  ...(await original<typeof import("../../tools/httpToolsAdapter.js")>()),
  safeGetToolsPrompt: (await import("./aiController.harness.js")).safeGetToolsPrompt,
}));
vi.mock("../../tools/systemTools.js", async (original) => ({
  ...(await original<typeof import("../../tools/systemTools.js")>()),
  systemToolsSource: { getServerTypes: (await import("./aiController.harness.js")).getServerTypes },
}));
vi.mock("../../tools/formAnalysisSubAgent.js", async (original) => ({
  ...(await original<typeof import("../../tools/formAnalysisSubAgent.js")>()),
  formAnalysisSubAgent: { source: "form" },
}));
vi.mock("../../tools/documentAgent.js", async (original) => ({
  ...(await original<typeof import("../../tools/documentAgent.js")>()),
  documentAgentTools: { source: "agent" },
}));
vi.mock("../threadsController.js", async (original) => ({
  ...(await original<typeof import("../threadsController.js")>()),
  assertThreadCreatable: (await import("./aiController.harness.js")).assertThreadCreatable,
}));

const { aiController } = await import("../aiController.js");
const { createApp } = await import("../../createApp.js");
const {
  roundQueueController,
  openRoundCount,
  QUEUED_BYTES_PER_ROUND,
  QUEUED_MESSAGES_PER_REQUEST,
  QUEUED_MESSAGES_PER_ROUND,
} = await import("../roundQueue.js");
const { getRoundAttachmentIds } = await import("../../requestContext.js");

const queueMessages = roundQueueController.queueMessages;

const queued = (id: string, value = `message ${id}`): Record<string, unknown> => ({
  id,
  role: "user",
  content: [{ type: "text", text: value }],
});

const userMessage = { role: "user", content: [{ type: "text", text: "hi" }] };

/** A file part that carries the attachment `ref`, as the composer sends one. */
const filePart = (ref: string): Record<string, unknown> => ({
  type: "file",
  data: "",
  mimeType: JSON.stringify({ ref, title: `${ref}.pdf`, kind: "file" }),
});

/** A queued message with one attachment. */
const queuedWithFile = (id: string, ref: string): Record<string, unknown> => ({
  id,
  role: "user",
  content: [{ type: "text", text: `message ${id}` }, filePart(ref)],
});

/** A queued message whose JSON is exactly `bytes` long. */
function queuedOfSize(id: string, bytes: number): Record<string, unknown> {
  const message = queued(id, "");
  const padding = bytes - Buffer.byteLength(JSON.stringify(message));
  return queued(id, "x".repeat(padding));
}

type Route = "sendWithStream" | "sendWithStreamOpenAI" | "approveToolCall" | "denyToolCall";

const ROUTES: readonly Route[] = [
  "sendWithStream",
  "sendWithStreamOpenAI",
  "approveToolCall",
  "denyToolCall",
];

/** The published operation of each route. */
const OPERATION: Record<Route, string> = {
  sendWithStream: "aiSendWithStream",
  sendWithStreamOpenAI: "aiSendWithStreamOpenAI",
  approveToolCall: "aiApproveToolCall",
  denyToolCall: "aiDenyToolCall",
};

const VALID: Record<Route, Record<string, unknown>> = {
  sendWithStream: { threadId: "t1", userMessage },
  sendWithStreamOpenAI: { threadId: "t1", userMessage },
  approveToolCall: { threadId: "t1", messageId: "m1", idx: 0 },
  denyToolCall: { threadId: "t1", messageId: "m1", idx: 0 },
};

const ALICE = { host: "portal.example.com", authorization: "Bearer alice" };
const BOB = { host: "portal.example.com", authorization: "Bearer bob" };

// The routes behind the application's own parsers, reached over a raw socket.
const SEND_PATH = "/api/2.0/ai/ai/send-with-stream";
const QUEUE_PATH = "/api/2.0/ai/ai/queue-messages";

// Every round a test holds open, released after it whether the test passed or not: the open
// rounds live in the module, and one left open would hand its queue to the next test's round.
const held: Array<{ release: () => void; done: Promise<unknown> }> = [];

/** A stream for the engine method that waits until the test, or `afterEach`, releases it. */
function holdStream(): { stream: AsyncGenerator<never>; release: () => void } {
  const stream = h.heldStream([]);
  held.push({ release: stream.release, done: Promise.resolve() });
  return stream;
}

/** A stand-in that answers once the test, or `afterEach`, releases it. */
function holdStep(step: {
  mockImplementation: (fn: () => Promise<undefined>) => unknown;
}): () => void {
  let release: () => void = () => {};
  const gate = new Promise<undefined>((resolve) => {
    release = () => resolve(undefined);
  });
  step.mockImplementation(() => gate);
  held.push({ release, done: Promise.resolve() });
  return release;
}

// Lets the stream run up to its next wait.
const settle = async (): Promise<void> => {
  for (let i = 0; i < 10; i++) {
    await new Promise<void>((resolve) => setImmediate(resolve));
  }
};

/** The queue the engine method `name` was handed, read as the engine reads it. */
function readQueue(name: Route): unknown[] {
  const queue = h.engineInput(name)["queuedMessages"];
  if (typeof queue !== "function") {
    throw new Error(`engine.${name} was handed no live queue`);
  }
  return queue() as unknown[];
}

/** Starts a `sendWithStream` round of `headers` that waits until `release()`. */
async function openRound(
  body: Record<string, unknown>,
  headers: Record<string, string> = ALICE,
): Promise<{ release: () => void; done: Promise<h.Reply> }> {
  const stream = holdStream();
  h.engine.sendWithStream.mockReturnValue(stream.stream as never);
  const started = h.start(
    aiController.sendWithStream,
    { ...VALID.sendWithStream, ...body },
    headers,
  );
  held.push({ release: stream.release, done: started.done });
  await settle();
  return { release: stream.release, done: started.done };
}

beforeEach(() => {
  vi.clearAllMocks();
  h.resetHarness();
  h.engine.sendWithStream.mockImplementation(() => h.streamOf() as never);
  h.engine.sendWithStreamOpenAI.mockImplementation(() => h.streamOf() as never);
  h.engine.approveToolCall.mockImplementation(() => h.streamOf() as never);
  h.engine.denyToolCall.mockImplementation(() => h.streamOf() as never);
});

afterEach(async () => {
  for (const round of held.splice(0)) {
    round.release();
    await round.done;
  }
  // The open rounds live in the module, which the tests share: a round left open would hand its
  // queue to a later test's round of the same caller and queueId.
  expect(openRoundCount()).toBe(0);
});

/** The routes that open a live queue: not the OpenAI one, whose stream reports no stored message. */
const LIVE: readonly Route[] = ["sendWithStream", "approveToolCall", "denyToolCall"];

describe("the queue a stream route hands the engine", () => {
  it.each(LIVE)("%s hands a live queue that starts with the snapshot sent", async (name) => {
    await h.call(aiController[name], {
      ...VALID[name],
      queueId: "q1",
      queuedMessages: [queued("a")],
    });

    expect(readQueue(name)).toEqual([queued("a")]);
  });

  it.each(ROUTES)("%s takes the queue fields its published schema declares", (name) => {
    expect(
      requestViolations(OPERATION[name], {
        ...VALID[name],
        ...(name === "approveToolCall" ? { result: "ok" } : {}),
        queueId: "q".repeat(64),
        queuedMessages: [queued("m".repeat(64))],
      }),
    ).toEqual([]);
  });

  it("sendWithStreamOpenAI hands the snapshot as sent, whatever queueId it names", async () => {
    await h.call(aiController.sendWithStreamOpenAI, {
      ...VALID.sendWithStreamOpenAI,
      queueId: "q1",
      queuedMessages: [queued("a")],
    });

    expect(h.engineInput("sendWithStreamOpenAI")["queuedMessages"]).toEqual([queued("a")]);
    const reply = await h.call(queueMessages, { queueId: "q1", messages: [queued("b")] });
    expect(reply.status).toBe(409);
  });

  // Whether a round opens a live queue follows whether its engine method runs it bare, and so
  // reads no queue: a send when `bare` is true or a `seedCall` is set, an approve when `bare` is
  // set to anything truthy, a deny never (roundQueue.engine.test.ts runs the engine on each).
  const BARE: ReadonlyArray<readonly [Route, string, Record<string, unknown>, number]> = [
    ["sendWithStream", "bare: true", { bare: true }, 409],
    ["sendWithStream", "a seedCall", { seedCall: { title: "x", args: {} } }, 409],
    ["sendWithStream", 'bare: "yes"', { bare: "yes" }, 200],
    ["approveToolCall", "bare: true", { bare: true }, 409],
    ["approveToolCall", "bare: 1", { bare: 1 }, 409],
    ["approveToolCall", "a seedCall", { seedCall: { title: "x", args: {} } }, 200],
    ["denyToolCall", "bare: true", { bare: true }, 200],
  ];

  it.each(BARE)("%s with %s answers ai/queue-messages %i", async (name, _case, fields, status) => {
    const stream = holdStream();
    h.engine[name].mockReturnValue(stream.stream as never);
    const started = h.start(
      aiController[name],
      { ...VALID[name], ...fields, queueId: "q1", queuedMessages: [queued("a")] },
      ALICE,
    );
    held.push({ release: stream.release, done: started.done });
    await settle();

    const reply = await h.call(queueMessages, { queueId: "q1", messages: [queued("b")] }, ALICE);

    expect(reply.status).toBe(status);
    const sent = h.engineInput(name)["queuedMessages"];
    if (status === 409) {
      expect(sent).toEqual([queued("a")]);
    } else {
      expect(readQueue(name)).toEqual([queued("a"), queued("b")]);
    }
  });

  it.each(LIVE)(
    "%s opens its queue only once the checks of its request have passed",
    async (name) => {
      const stream = holdStream();
      h.engine[name].mockReturnValue(stream.stream as never);
      const release = holdStep(h.primeCustomServers);
      const started = h.start(aiController[name], { ...VALID[name], queueId: "q1" }, ALICE);
      held.push({ release: stream.release, done: started.done });
      await settle();

      const early = await h.call(queueMessages, { queueId: "q1", messages: [queued("a")] }, ALICE);
      release();
      await settle();
      const late = await h.call(queueMessages, { queueId: "q1", messages: [queued("b")] }, ALICE);

      expect(early.status).toBe(409);
      expect(late.status).toBe(200);
      expect(readQueue(name)).toEqual([queued("b")]);
    },
  );

  it.each(LIVE)(
    "%s refused by a check after the queue fields never opens a queue",
    async (name) => {
      h.applyAiProjectChatContext.mockResolvedValue({
        status: 409,
        body: { error: "the project has no model", code: "projectModelUnavailable" },
      });

      const reply = await h.call(aiController[name], { ...VALID[name], queueId: "q1" }, ALICE);
      const queuedAfter = await h.call(
        queueMessages,
        { queueId: "q1", messages: [queued("a")] },
        ALICE,
      );

      expect(reply.status).toBe(409);
      expect(h.engine[name]).not.toHaveBeenCalled();
      expect(queuedAfter.status).toBe(409);
      expect(openRoundCount()).toBe(0);
    },
  );

  it("sendWithStream hands the tools prompt and the document agent the attachments of its queuedMessages", async () => {
    let seen: string[] = [];
    h.engine.sendWithStream.mockImplementation(() => {
      seen = getRoundAttachmentIds();
      return h.streamOf() as never;
    });

    await h.call(
      aiController.sendWithStream,
      {
        ...VALID.sendWithStream,
        userMessage: { role: "user", content: [{ type: "text", text: "hi" }, filePart("a1")] },
        queuedMessages: [queuedWithFile("q", "a2"), queuedWithFile("r", "a1")],
      },
      ALICE,
    );

    expect(h.safeGetToolsPrompt.mock.calls[0]?.[2]).toEqual(["a1", "a2"]);
    expect(seen).toEqual(["a1", "a2"]);
  });

  it.each(LIVE)(
    "%s hands the document agent the attachments of a queued message once the engine reads it",
    async (name) => {
      let release: () => void = () => {};
      const gate = new Promise<void>((resolve) => {
        release = resolve;
      });
      let beforeRead: string[] = [];
      let afterRead: string[] = [];
      h.engine[name].mockImplementation(((input: { queuedMessages: () => unknown[] }) =>
        (async function* () {
          await gate;
          beforeRead = getRoundAttachmentIds();
          input.queuedMessages();
          afterRead = getRoundAttachmentIds();
        })()) as never);
      const started = h.start(aiController[name], { ...VALID[name], queueId: "q1" }, ALICE);
      held.push({ release, done: started.done });
      await settle();

      await h.call(queueMessages, { queueId: "q1", messages: [queuedWithFile("b", "f1")] }, ALICE);
      release();
      await started.done;

      expect(beforeRead).not.toContain("f1");
      expect(afterRead).toContain("f1");
    },
  );

  it("approveToolCall hands the document agent the attachments of every user turn of the round it resumes", async () => {
    let seen: string[] = [];
    h.engine.approveToolCall.mockImplementation(() => {
      seen = getRoundAttachmentIds();
      return h.streamOf() as never;
    });
    const user = (ref: string, queuedClientId?: string): Record<string, unknown> => ({
      role: "user",
      content: [{ type: "text", text: ref }, filePart(ref)],
      ...(queuedClientId ? { metadata: { custom: { queuedClientId } } } : {}),
    });
    const assistant = { role: "assistant", content: [{ type: "text", text: "..." }] };
    h.storage.messages.readByThread.mockResolvedValue([
      user("earlier"),
      assistant,
      user("question"),
      assistant,
      user("queued", "c1"),
      assistant,
    ]);

    await h.call(
      aiController.approveToolCall,
      { ...VALID.approveToolCall, queuedMessages: [queuedWithFile("s", "snapshot")] },
      ALICE,
    );

    // Newest first; the earlier round's question is not one the resumed round answers.
    expect(seen).toEqual(["queued", "question", "snapshot"]);
  });

  it.each(ROUTES)("%s hands the snapshot as sent when the body names no queueId", async (name) => {
    await h.call(aiController[name], { ...VALID[name], queuedMessages: [queued("a")] });

    expect(h.engineInput(name)["queuedMessages"]).toEqual([queued("a")]);
  });

  const BAD: ReadonlyArray<readonly [string, Record<string, unknown>, string]> = [
    ["a queueId that is a number", { queueId: 5 }, "queueId must be a string"],
    ["a queueId with a slash", { queueId: "a/b" }, "queueId must be a string"],
    ["a queueId over 64 characters", { queueId: "q".repeat(65) }, "queueId must be a string"],
    ["queuedMessages that is an object", { queuedMessages: {} }, "queuedMessages must be an array"],
    [
      "more queuedMessages than a request carries",
      {
        queuedMessages: Array.from({ length: QUEUED_MESSAGES_PER_REQUEST + 1 }, (_, i) =>
          queued(`m${i}`),
        ),
      },
      `queuedMessages may carry at most ${QUEUED_MESSAGES_PER_REQUEST} messages`,
    ],
    [
      "a queued message without an id",
      { queuedMessages: [{ role: "user", content: "hi" }] },
      "queuedMessages[0].id must be a string",
    ],
    [
      "a queued message without text or an attachment",
      { queuedMessages: [{ id: "a", role: "user", content: "  " }] },
      "queuedMessages[0] must contain non-empty text content or an attachment",
    ],
    [
      "a queued message over the attachment limit",
      {
        queuedMessages: [
          {
            id: "a",
            role: "user",
            content: Array.from({ length: 6 }, () => ({ type: "file", data: "", mimeType: "x" })),
          },
        ],
      },
      "queuedMessages[0]: a message may carry at most 5 file and 5 image attachments",
    ],
  ];

  it.each(ROUTES.flatMap((name) => BAD.map((row) => [name, ...row] as const)))(
    "%s answers 400 for %s",
    async (name, _case, fields, error) => {
      const reply = await h.call(aiController[name], { ...VALID[name], ...fields });

      expect(reply.status).toBe(400);
      expect(String((reply.body as { error?: unknown }).error)).toContain(error);
      expect(responseViolations(OPERATION[name], 400, reply.body)).toEqual([]);
      expect(h.engine[name]).not.toHaveBeenCalled();
    },
  );
});

describe("POST ai/queue-messages", () => {
  it("hands the running round the messages queued after its request left", async () => {
    const round = await openRound({ queueId: "q1", queuedMessages: [queued("a")] });

    const body = { queueId: "q1", messages: [queued("b"), queued("c")] };
    expect(requestViolations("aiQueueMessages", body)).toEqual([]);
    const reply = await h.call(queueMessages, body, ALICE);

    expect(reply.status).toBe(200);
    expect(reply.body).toEqual({ accepted: true });
    expect(responseViolations("aiQueueMessages", 200, reply.body)).toEqual([]);
    expect(readQueue("sendWithStream")).toEqual([queued("a"), queued("b"), queued("c")]);
    round.release();
    await round.done;
  });

  it("takes a message once per id, whether the snapshot or an earlier call had it", async () => {
    const round = await openRound({ queueId: "q1", queuedMessages: [queued("a")] });

    await h.call(queueMessages, { queueId: "q1", messages: [queued("a"), queued("b")] }, ALICE);
    await h.call(queueMessages, { queueId: "q1", messages: [queued("b"), queued("c")] }, ALICE);

    expect(readQueue("sendWithStream")).toEqual([queued("a"), queued("b"), queued("c")]);
    round.release();
    await round.done;
  });

  it("answers 409 once the round's response has ended", async () => {
    const round = await openRound({ queueId: "q1" });
    round.release();
    await round.done;

    const reply = await h.call(queueMessages, { queueId: "q1", messages: [queued("b")] }, ALICE);

    expect(reply.status).toBe(409);
    expect(responseViolations("aiQueueMessages", 409, reply.body)).toEqual([]);
    expect(readQueue("sendWithStream")).toEqual([]);
  });

  it("answers 409 once the client has gone away from the round", async () => {
    const stream = holdStream();
    h.engine.sendWithStream.mockReturnValue(stream.stream as never);
    const started = h.start(
      aiController.sendWithStream,
      { ...VALID.sendWithStream, queueId: "q1" },
      ALICE,
    );
    held.push({ release: stream.release, done: started.done });
    await settle();

    started.res.emit("close");
    const reply = await h.call(queueMessages, { queueId: "q1", messages: [queued("b")] }, ALICE);

    expect(reply.status).toBe(409);
  });

  it("does not hand one caller's messages to another caller's round of the same queueId", async () => {
    const round = await openRound({ queueId: "q1" }, ALICE);

    const reply = await h.call(queueMessages, { queueId: "q1", messages: [queued("b")] }, BOB);

    expect(reply.status).toBe(409);
    expect(readQueue("sendWithStream")).toEqual([]);
    round.release();
    await round.done;
  });

  it("answers 409 for a queueId no round of the caller holds", async () => {
    const round = await openRound({ queueId: "q1" });

    const reply = await h.call(queueMessages, { queueId: "q2", messages: [queued("b")] }, ALICE);

    expect(reply.status).toBe(409);
    round.release();
    await round.done;
  });

  it("answers 409 to a second round of the caller that names the queueId a running round holds", async () => {
    const first = await openRound({ queueId: "q1" });

    const second = await h.call(
      aiController.sendWithStream,
      { ...VALID.sendWithStream, queueId: "q1", queuedMessages: [queued("x")] },
      ALICE,
    );

    expect(second.status).toBe(409);
    expect(second.body).toEqual({ error: "a reply of this queueId is already running" });
    expect(responseViolations("aiSendWithStream", 409, second.body)).toEqual([]);
    expect(h.engine.sendWithStream).toHaveBeenCalledTimes(1);
    // The running round keeps its queue: a message for the queueId still reaches it.
    await h.call(queueMessages, { queueId: "q1", messages: [queued("b")] }, ALICE);
    expect(readQueue("sendWithStream")).toEqual([queued("b")]);
    first.release();
    await first.done;
  });

  it("lets another caller's round name the same queueId", async () => {
    const alices = await openRound({ queueId: "q1" }, ALICE);
    const bobs = await openRound({ queueId: "q1" }, BOB);

    expect(h.engine.sendWithStream).toHaveBeenCalledTimes(2);
    alices.release();
    bobs.release();
    await Promise.all([alices.done, bobs.done]);
  });

  // The published texts say 512 KiB; a round filled to exactly that is served and one byte more
  // is not, so a limit one byte off either way turns this red.
  it("takes 512 KiB of queued messages for a round and answers 409 for one byte more", async () => {
    expect(QUEUED_BYTES_PER_ROUND).toBe(512 * 1024);
    const atLimit = await openRound({ queueId: "q1" });
    const over = await openRound({ queueId: "q2" });

    const taken = await h.call(
      queueMessages,
      { queueId: "q1", messages: [queuedOfSize("a", 512 * 1024)] },
      ALICE,
    );
    const refused = await h.call(
      queueMessages,
      { queueId: "q2", messages: [queuedOfSize("a", 512 * 1024 + 1)] },
      ALICE,
    );
    const next = await h.call(queueMessages, { queueId: "q1", messages: [queued("b")] }, ALICE);

    expect(taken.status).toBe(200);
    expect(refused.status).toBe(409);
    expect(refused.body).toEqual({ error: "a reply takes at most 512 KiB of queued messages" });
    expect(responseViolations("aiQueueMessages", 409, refused.body)).toEqual([]);
    expect(next.status).toBe(409);
    atLimit.release();
    over.release();
    await Promise.all([atLimit.done, over.done]);
  });

  it("counts the bytes of a message once, whatever times its id is sent", async () => {
    const round = await openRound({ queueId: "q1" });
    const half = queuedOfSize("a", 256 * 1024);

    const first = await h.call(queueMessages, { queueId: "q1", messages: [half, half] }, ALICE);
    const again = await h.call(queueMessages, { queueId: "q1", messages: [half] }, ALICE);
    const rest = await h.call(
      queueMessages,
      { queueId: "q1", messages: [queuedOfSize("b", 256 * 1024)] },
      ALICE,
    );

    expect([first.status, again.status, rest.status]).toEqual([200, 200, 200]);
    expect(readQueue("sendWithStream")).toHaveLength(2);
    round.release();
    await round.done;
  });

  // The published texts say 50; the literals pin it, so 49 or 51 in the code turns this red.
  it("takes 50 messages for a round and answers 409 for the 51st", async () => {
    const round = await openRound({ queueId: "q1" });
    const batch = (from: number, count: number): Record<string, unknown>[] =>
      Array.from({ length: count }, (_, i) => queued(`m${from + i}`));

    for (const [from, count] of [
      [0, 20],
      [20, 20],
      [40, 10],
    ] as const) {
      const reply = await h.call(
        queueMessages,
        { queueId: "q1", messages: batch(from, count) },
        ALICE,
      );
      expect(reply.status).toBe(200);
    }
    const over = await h.call(queueMessages, { queueId: "q1", messages: batch(1000, 1) }, ALICE);

    expect(over.status).toBe(409);
    expect(String((over.body as { error?: unknown }).error)).toBe(
      "a reply takes at most 50 queued messages",
    );
    expect(readQueue("sendWithStream")).toHaveLength(50);
    round.release();
    await round.done;
  });

  it("does not count the queuedMessages of the round's own request toward the 50", async () => {
    const snapshot = Array.from({ length: 20 }, (_, i) => queued(`s${i}`));
    const round = await openRound({ queueId: "q1", queuedMessages: snapshot });

    for (const from of [0, 20, 40]) {
      const count = from === 40 ? 10 : 20;
      const messages = Array.from({ length: count }, (_, i) => queued(`m${from + i}`));
      expect((await h.call(queueMessages, { queueId: "q1", messages }, ALICE)).status).toBe(200);
    }

    expect(readQueue("sendWithStream")).toHaveLength(70);
    round.release();
    await round.done;
  });

  it("opens a live queue for 8 rounds of one caller at once, not for a 9th", async () => {
    const rounds = [];
    for (let i = 1; i <= 8; i += 1) {
      rounds.push(await openRound({ queueId: `q${i}` }));
    }
    const ninth = await openRound({ queueId: "q9" });
    const bobs = await openRound({ queueId: "q9" }, BOB);

    for (let i = 1; i <= 8; i += 1) {
      const reply = await h.call(
        queueMessages,
        { queueId: `q${i}`, messages: [queued("b")] },
        ALICE,
      );
      expect(reply.status).toBe(200);
    }
    const refused = await h.call(queueMessages, { queueId: "q9", messages: [queued("b")] }, ALICE);
    expect(refused.status).toBe(409);
    expect(responseViolations("aiQueueMessages", 409, refused.body)).toEqual([]);
    // Another caller's rounds are counted apart.
    expect(
      (await h.call(queueMessages, { queueId: "q9", messages: [queued("b")] }, BOB)).status,
    ).toBe(200);

    // A round that ends frees its place for the caller's next one.
    rounds[0]?.release();
    await rounds[0]?.done;
    const tenth = await openRound({ queueId: "q10" });
    expect(
      (await h.call(queueMessages, { queueId: "q10", messages: [queued("b")] }, ALICE)).status,
    ).toBe(200);

    for (const round of [...rounds.slice(1), ninth, bobs, tenth]) {
      round.release();
      await round.done;
    }
  });

  it("takes none of a batch that would bring the round over its limit", async () => {
    const round = await openRound({ queueId: "q1" });
    const room = QUEUED_MESSAGES_PER_ROUND - 5;
    for (let from = 0; from < room; from += QUEUED_MESSAGES_PER_REQUEST) {
      const count = Math.min(QUEUED_MESSAGES_PER_REQUEST, room - from);
      const messages = Array.from({ length: count }, (_, i) => queued(`m${from + i}`));
      expect((await h.call(queueMessages, { queueId: "q1", messages }, ALICE)).status).toBe(200);
    }
    const messages = Array.from({ length: 10 }, (_, i) => queued(`n${i}`));

    const reply = await h.call(queueMessages, { queueId: "q1", messages }, ALICE);

    expect(reply.status).toBe(409);
    expect(readQueue("sendWithStream")).toHaveLength(room);
    round.release();
    await round.done;
  });

  it("takes 20 messages in one call and refuses 21 with 400", async () => {
    const round = await openRound({ queueId: "q1" });
    const batch = (count: number): Record<string, unknown>[] =>
      Array.from({ length: count }, (_, i) => queued(`m${i}`));

    const over = await h.call(queueMessages, { queueId: "q1", messages: batch(21) }, ALICE);
    const atLimit = await h.call(queueMessages, { queueId: "q1", messages: batch(20) }, ALICE);

    expect(over.status).toBe(400);
    expect(over.body).toEqual({ error: "messages may carry at most 20 messages" });
    expect(atLimit.status).toBe(200);
    expect(readQueue("sendWithStream")).toHaveLength(20);
    round.release();
    await round.done;
  });

  it("takes a queueId and a message id of 64 characters", async () => {
    const queueId = "q".repeat(64);
    const round = await openRound({ queueId });

    const reply = await h.call(
      queueMessages,
      { queueId, messages: [queued("m".repeat(64))] },
      ALICE,
    );

    expect(reply.status).toBe(200);
    expect(readQueue("sendWithStream")).toEqual([queued("m".repeat(64))]);
    round.release();
    await round.done;
  });

  const BAD: ReadonlyArray<readonly [string, unknown, string]> = [
    ["a body that is null", null, "the request body must be an object"],
    ["a body that is a string", "q1", "the request body must be an object"],
    ["a body without a queueId", { messages: [queued("a")] }, "queueId is required"],
    ["a queueId that is null", { queueId: null, messages: [queued("a")] }, "queueId is required"],
    [
      "a queueId that is a number",
      { queueId: 1, messages: [queued("a")] },
      "queueId must be a string",
    ],
    ["an empty queueId", { queueId: "", messages: [queued("a")] }, "queueId must be a string"],
    [
      "a queueId over 64 characters",
      { queueId: "q".repeat(65), messages: [queued("a")] },
      "queueId must be a string",
    ],
    ["a body without messages", { queueId: "q1" }, "messages must be a non-empty array"],
    [
      "messages that is null",
      { queueId: "q1", messages: null },
      "messages must be a non-empty array",
    ],
    [
      "messages that is a string",
      { queueId: "q1", messages: "x" },
      "messages must be a non-empty array",
    ],
    ["empty messages", { queueId: "q1", messages: [] }, "messages must be a non-empty array"],
    [
      "a message that is a string",
      { queueId: "q1", messages: ["x"] },
      "messages[0].id must be a string",
    ],
    [
      "a message whose id has a slash",
      { queueId: "q1", messages: [queued("a/b")] },
      "messages[0].id must be a string",
    ],
    [
      "a message over the attachment limit",
      {
        queueId: "q1",
        messages: [
          {
            id: "a",
            role: "user",
            content: Array.from({ length: 6 }, () => ({ type: "image", image: "x" })),
          },
        ],
      },
      "messages[0]: a message may carry at most 5 file and 5 image attachments",
    ],
    [
      "more messages than a request carries",
      {
        queueId: "q1",
        messages: Array.from({ length: QUEUED_MESSAGES_PER_REQUEST + 1 }, (_, i) =>
          queued(`m${i}`),
        ),
      },
      `messages may carry at most ${QUEUED_MESSAGES_PER_REQUEST} messages`,
    ],
    [
      "a message whose id is a number",
      { queueId: "q1", messages: [{ id: 1, role: "user", content: "hi" }] },
      "messages[0].id must be a string",
    ],
    [
      "a message without text or an attachment",
      { queueId: "q1", messages: [queued("a"), { id: "b", role: "user", content: [] }] },
      "messages[1] must contain non-empty text content or an attachment",
    ],
  ];

  it.each(BAD)("answers 400 for %s", async (_case, body, error) => {
    const round = await openRound({ queueId: "q1" });

    const reply = await h.call(queueMessages, body, ALICE);

    expect(reply.status).toBe(400);
    expect(String((reply.body as { error?: unknown }).error)).toContain(error);
    expect(responseViolations("aiQueueMessages", 400, reply.body)).toEqual([]);
    expect(readQueue("sendWithStream")).toEqual([]);
    round.release();
    await round.done;
  });
});

describe("POST ai/queue-messages through the application", () => {
  // Through a raw socket: the browser's caller is its session cookie, which only the
  // application's own cookie parser reads, and a client that goes away is a real socket closing.
  const sendRound = (port: number, cookie: string) =>
    send(port, {
      path: SEND_PATH,
      headers: { "Content-Type": "application/json", Cookie: `asc_auth_key=${cookie}` },
      body: JSON.stringify({ ...VALID.sendWithStream, queueId: "q1" }),
    });
  const queueOver = (port: number, cookie: string) =>
    send(port, {
      path: QUEUE_PATH,
      headers: { "Content-Type": "application/json", Cookie: `asc_auth_key=${cookie}` },
      body: JSON.stringify({ queueId: "q1", messages: [queued("b")] }),
    }).done;

  it("keeps the round of one session cookie from another's call", async () => {
    const stream = holdStream();
    h.engine.sendWithStream.mockReturnValue(stream.stream as never);
    const server = await listen(createApp());
    try {
      const round = sendRound(server.port, "alice");
      await until(() => h.engine.sendWithStream.mock.calls.length > 0);

      const bob = await queueOver(server.port, "bob");
      const alice = await queueOver(server.port, "alice");

      expect(bob.status).toBe(409);
      expect(alice.status).toBe(200);
      expect(readQueue("sendWithStream")).toEqual([queued("b")]);
      stream.release();
      await round.done;
      expect((await queueOver(server.port, "alice")).status).toBe(409);
    } finally {
      await server.close();
    }
  });

  it("answers 409 once the client of the round has gone away mid-stream", async () => {
    const stream = holdStream();
    h.engine.sendWithStream.mockReturnValue(stream.stream as never);
    const server = await listen(createApp());
    try {
      const round = sendRound(server.port, "alice");
      await until(() => h.engine.sendWithStream.mock.calls.length > 0);
      expect((await queueOver(server.port, "alice")).status).toBe(200);

      round.abort();
      await until(() => round.closed());
      await until(() => false, 50).catch(() => undefined);

      expect((await queueOver(server.port, "alice")).status).toBe(409);
    } finally {
      stream.release();
      await server.close();
    }
  });

  it("opens no queue for a round whose client went away before the queue would open", async () => {
    const release = holdStep(h.primeCustomServers);
    h.primeChatContext.mockImplementation(async () => {
      await gone;
      return false;
    });
    let leave: () => void = () => {};
    const gone = new Promise<void>((resolve) => {
      leave = resolve;
    });
    const server = await listen(createApp());
    try {
      const round = sendRound(server.port, "alice");
      await until(() => h.primeChatContext.mock.calls.length > 0);
      round.abort();
      await until(() => round.closed());
      // One more turn, so that the server sees the socket close before the round goes on.
      await until(() => false, 50).catch(() => undefined);
      leave();
      release();
      await until(() => h.engine.sendWithStream.mock.calls.length > 0);

      const reply = await queueOver(server.port, "alice");

      expect(reply.status).toBe(409);
    } finally {
      await server.close();
    }
  });
});
