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

// Characterization of the chat library's engine (dependency-behaviour.md §1): the real
// `AIEngine` of the pinned `@onlyoffice/ai-chat` reads the live queue `openRoundQueue` hands it,
// so a message `ai/queue-messages` takes while the round runs reaches the model after the next
// tool result, is stored in the thread and is reported with `user-message-stored`. The other
// suites stand in for the engine and so cannot show it; with a library whose engine ignores
// `queuedMessages` every test here fails. Only the model and the storage are doubles.

import { EventEmitter } from "events";
import type { Response } from "express";
import { createRequest, createResponse } from "node-mocks-http";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  AbstractBaseProvider,
  AIEngine,
  registerProvider,
  unregisterProvider,
} from "@onlyoffice/ai-chat/core";
import type { ChatEvent, ProviderConstructor, StorageAdapter } from "@onlyoffice/ai-chat/core";
import { inRequestContext, invoke } from "../../__tests__/helpers/http.js";
import { responseViolations } from "../../__tests__/helpers/schema.js";
import { fakeMessageQueues } from "../../__tests__/helpers/messageQueues.js";
import { aiGate, useUpstream } from "../../__tests__/helpers/upstream.js";
import { openRoundQueue, roundQueueController } from "../roundQueue.js";
import type { RoundQueue, RoundRoute } from "../roundQueue.js";

type Message = Parameters<StorageAdapter["messages"]["create"]>[1];
type Chunk = { isEnd: boolean; responseMessage: Message };

const upstream = useUpstream();

// The model. Each call of the provider takes the next answer queued with `mockImplementationOnce`.
const sendMessageMock = vi.fn<(args: { messages: Message[] }) => AsyncGenerator<Chunk>>();

class StubProvider extends AbstractBaseProvider {
  async *sendMessage(
    args: Parameters<AbstractBaseProvider["sendMessage"]>[0],
  ): ReturnType<AbstractBaseProvider["sendMessage"]> {
    yield* sendMessageMock(args as unknown as { messages: Message[] });
  }
  async sendMessageSync(): Promise<string> {
    return "";
  }
  static getName(): string {
    return "Stub";
  }
  static getBaseUrl(): string {
    return "https://stub";
  }
  static async checkProvider(): Promise<boolean> {
    return true;
  }
  static async getProviderModels(): Promise<[]> {
    return [];
  }
}

const STUB = "round-queue-engine-stub";

/** The thread storage of one test, in memory: the ids are the storage's own, `m1`, `m2`, ... */
function memoryStorage(): { storage: StorageAdapter; messages: Message[] } {
  const messages: Message[] = [];
  const profile = {
    id: "p1",
    name: "P",
    providerType: STUB,
    baseUrl: "https://stub",
    modelId: "m",
    capabilities: 0xff,
  };
  const storage = {
    profiles: { readById: vi.fn(async () => profile) },
    assignments: {
      readByType: vi.fn(async () => "p1"),
      readAll: vi.fn(async () => ({})),
    },
    threads: {
      create: vi.fn(async () => ({ threadId: "t1" })),
      readById: vi.fn(async () => null),
      readAll: vi.fn(async () => []),
      update: vi.fn(),
      touch: vi.fn(async () => undefined),
    },
    messages: {
      create: vi.fn(async (_threadId: string, message: Message) => {
        const stored = { ...message, id: `m${messages.length + 1}` };
        messages.push(stored);
        return stored;
      }),
      readById: vi.fn(async (id: string) => messages.find((m) => m.id === id) ?? null),
      readByThread: vi.fn(async () => [...messages]),
      update: vi.fn(async (id: string, message: Message) => {
        const index = messages.findIndex((m) => m.id === id);
        if (index >= 0) {
          messages[index] = { ...message, id };
        }
      }),
    },
    attachments: {
      updateManyByIds: vi.fn(async () => undefined),
      readManyByIds: vi.fn(async () => []),
    },
    webSearch: { read: vi.fn(async () => null) },
    toolPrefs: {
      readAllowAlways: vi.fn(async () => []),
      readDisabled: vi.fn(async () => ({})),
      upsertAllowAlways: vi.fn(),
    },
  } as unknown as StorageAdapter;
  return { storage, messages };
}

async function* answer(message: Message): AsyncGenerator<Chunk> {
  yield { isEnd: true, responseMessage: message };
}

const text = (value: string): Message => ({
  role: "assistant",
  content: [{ type: "text", text: value }],
});

// A tool nobody offers: the engine answers the call with "not available" by itself and goes on
// with the round, which is where it reads the queue.
const ghostCall: Message = {
  role: "assistant",
  content: [{ type: "tool-call", toolCallId: "c1", toolName: "ghost", args: {}, argsText: "{}" }],
};

const queued = (id: string, value: string): Record<string, unknown> => ({
  id,
  role: "user",
  content: [{ type: "text", text: value }],
});

const ALICE = { host: "portal.example.com", authorization: "Bearer alice" };

/** Opens the queue of a round as the stream route `route` does, and what closes its response. */
async function openRound(
  body: Record<string, unknown>,
  route: RoundRoute = "sendWithStream",
): Promise<{ feed: RoundQueue["feed"]; close: () => void }> {
  const req = createRequest({ headers: ALICE });
  const res = createResponse<Response>({ eventEmitter: EventEmitter, req });
  const queue = await inRequestContext(ALICE, () => openRoundQueue(res, body, route));
  // The engine runs inside the request: its reads of the queue carry the caller's credentials.
  const feed: RoundQueue["feed"] = (engineBody) => {
    const fed = queue.feed(engineBody);
    const read: unknown = Reflect.get(fed, "queuedMessages");
    return typeof read === "function"
      ? { ...fed, queuedMessages: () => inRequestContext(ALICE, () => read() as unknown) }
      : fed;
  };
  return { feed, close: () => res.emit("close") };
}

/** `POST ai/queue-messages` of the same caller. */
async function postQueue(queueId: string, messages: Record<string, unknown>[]) {
  return inRequestContext(ALICE, () =>
    invoke(roundQueueController.queueMessages, { body: { queueId, messages }, headers: ALICE }),
  );
}

async function collect<T>(stream: AsyncGenerator<T>): Promise<T[]> {
  const events: T[] = [];
  for await (const event of stream) {
    events.push(event);
  }
  return events;
}

/** The client ids `user-message-stored` reported, in order (the round's own message has none). */
function storedClientIds(events: ChatEvent[]): Array<string | undefined> {
  return events.flatMap((event) =>
    event.type === "user-message-stored" ? [event.clientMessageId] : [],
  );
}

/** The roles and texts of the history the model was sent in call `index` (the last by default). */
function request(index = -1): string[] {
  const call = sendMessageMock.mock.calls.at(index);
  if (!call) {
    throw new Error(`the model has no call ${index}`);
  }
  return call[0].messages.map((message) => {
    const parts: unknown[] = Array.isArray(message.content) ? message.content : [];
    const body = parts
      .map((part) => {
        const { type, text: value } = part as { type?: string; text?: string };
        return type === "text" ? value : (type ?? "");
      })
      .join("|");
    return `${message.role}:${typeof message.content === "string" ? message.content : body}`;
  });
}

beforeEach(() => {
  registerProvider(STUB, StubProvider as unknown as ProviderConstructor);
  sendMessageMock.mockReset();
  upstream.use(aiGate(), ...fakeMessageQueues().handlers);
});

afterEach(() => {
  unregisterProvider(STUB);
});

describe("the engine of the pinned chat library and the round's queue", () => {
  it("answers in the round a message queued through ai/queue-messages while the model streams", async () => {
    const { storage, messages } = memoryStorage();
    const engine = new AIEngine({ storage, toolProgress: true });
    const body = {
      userMessage: { role: "user", content: [{ type: "text", text: "go" }] },
      queueId: "queue-1",
    };
    const round = await openRound(body);
    let queuedReply: Awaited<ReturnType<typeof postQueue>> | undefined;
    sendMessageMock
      .mockImplementationOnce(async function* () {
        // The user queues a message while the first answer of the model is on its way.
        queuedReply = await postQueue("queue-1", [queued("q1", "also check the title")]);
        yield* answer(ghostCall);
      })
      .mockImplementationOnce(() => answer(text("answer")));

    const events = await collect(engine.sendWithStream(round.feed(body)));

    expect(queuedReply).toMatchObject({ status: 200, body: { accepted: true } });
    expect(responseViolations("aiQueueMessages", 200, queuedReply?.body)).toEqual([]);
    expect(storedClientIds(events)).toEqual([undefined, "q1"]);
    // The model reads the queued message after the tool result, in the same round.
    expect(sendMessageMock).toHaveBeenCalledTimes(2);
    expect(request().at(-1)).toBe("user:also check the title");
    expect(messages.map((m) => m.role)).toEqual(["user", "assistant", "user", "assistant"]);
  });

  it("stores the snapshot the body carries with the round's message, and what ai/queue-messages took after the tool result, each once", async () => {
    const { storage, messages } = memoryStorage();
    const engine = new AIEngine({ storage, toolProgress: true });
    const body = {
      userMessage: { role: "user", content: [{ type: "text", text: "go" }] },
      queueId: "queue-2",
      queuedMessages: [queued("q1", "one")],
    };
    const round = await openRound(body);
    sendMessageMock
      .mockImplementationOnce(async function* () {
        // `q1` again is the widget resending what the snapshot already carries.
        await postQueue("queue-2", [queued("q1", "one"), queued("q2", "two")]);
        yield* answer(ghostCall);
      })
      .mockImplementationOnce(() => answer(text("answer")));

    const events = await collect(engine.sendWithStream(round.feed(body)));

    expect(storedClientIds(events)).toEqual([undefined, "q1", "q2"]);
    // The snapshot goes to the model with the round's own message; the message taken by the
    // route goes after the tool result, and `q1` sent twice is there once.
    expect(request(0)).toEqual(["user:go", "user:one"]);
    expect(request(1)).toEqual(["user:go", "user:one", "assistant:tool-call", "user:two"]);
    expect(messages.map((m) => m.role)).toEqual(["user", "user", "assistant", "user", "assistant"]);
  });

  it("stores a message ai/queue-messages took before the engine's first read right after the round's message", async () => {
    const { storage, messages } = memoryStorage();
    const engine = new AIEngine({ storage, toolProgress: true });
    const body = {
      userMessage: { role: "user", content: [{ type: "text", text: "go" }] },
      queueId: "queue-early",
    };
    const round = await openRound(body);
    // Taken once the queue is open and before the engine has stored the round's message.
    const queuedReply = await postQueue("queue-early", [queued("q1", "early")]);
    sendMessageMock.mockImplementationOnce(() => answer(text("answer")));

    const events = await collect(engine.sendWithStream(round.feed(body)));

    expect(queuedReply.status).toBe(200);
    expect(storedClientIds(events)).toEqual([undefined, "q1"]);
    // No tool call: the message went in with the round's own, not after a tool result.
    expect(request(0)).toEqual(["user:go", "user:early"]);
    expect(messages.map((m) => m.role)).toEqual(["user", "user", "assistant"]);
  });

  it.each(["approveToolCall", "denyToolCall"] as const)(
    "%s reads a message queued for the round after the call is settled",
    async (method) => {
      const { storage, messages } = memoryStorage();
      await storage.messages.create("t1", {
        role: "assistant",
        content: [{ type: "tool-call", toolCallId: "c1", toolName: "search", args: {} }],
      });
      const engine = new AIEngine({ storage, toolProgress: true });
      const body = { threadId: "t1", messageId: "m1", idx: 0, queueId: `queue-${method}` };
      const round = await openRound(body, method);
      sendMessageMock.mockImplementationOnce(() => answer(text("answer")));

      const stream =
        method === "approveToolCall"
          ? engine.approveToolCall(round.feed({ ...body, result: "found" }))
          : engine.denyToolCall(round.feed(body));
      // Queued after the engine was handed the round's body, while the round's request is open:
      // the engine reads the live queue, not a copy taken when the body was built.
      const queuedReply = await postQueue(`queue-${method}`, [queued("q1", "more")]);
      const events = await collect(stream);

      expect(queuedReply.status).toBe(200);
      expect(storedClientIds(events)).toEqual(["q1"]);
      expect(request().at(-1)).toBe("user:more");
      expect(messages.map((m) => m.role)).toEqual(["assistant", "user", "assistant"]);
    },
  );
});

// What the engine leaves unread: the places where the texts say a queued message is not stored, and
// the rounds `openRoundQueue` opens no queue for because the engine reads none in them.
describe("what the engine of the pinned chat library leaves unread", () => {
  const go = { role: "user", content: [{ type: "text", text: "go" }] };

  it("stores no message taken while the model writes an answer without a tool call", async () => {
    const { storage, messages } = memoryStorage();
    const engine = new AIEngine({ storage, toolProgress: true });
    const body = { userMessage: go, queueId: "queue-text" };
    const round = await openRound(body);
    let queuedReply: Awaited<ReturnType<typeof postQueue>> | undefined;
    sendMessageMock.mockImplementationOnce(async function* () {
      queuedReply = await postQueue("queue-text", [queued("q1", "too late")]);
      yield* answer(text("answer"));
    });

    const events = await collect(engine.sendWithStream(round.feed(body)));

    expect(queuedReply?.status).toBe(200);
    expect(storedClientIds(events)).toEqual([undefined]);
    expect(sendMessageMock).toHaveBeenCalledTimes(1);
    expect(messages.map((m) => m.role)).toEqual(["user", "assistant"]);
  });

  it("stores no message taken when the approved call leaves another call of the answer waiting", async () => {
    const { storage, messages } = memoryStorage();
    await storage.messages.create("t1", {
      role: "assistant",
      content: [
        { type: "tool-call", toolCallId: "c1", toolName: "search", args: {} },
        { type: "tool-call", toolCallId: "c2", toolName: "search", args: {} },
      ],
    });
    const engine = new AIEngine({ storage, toolProgress: true });
    const body = { threadId: "t1", messageId: "m1", idx: 0, queueId: "queue-pause" };
    const round = await openRound(body, "approveToolCall");

    // A tool the round offers: the engine leaves its call to the caller instead of answering it.
    const tools = [{ name: "search", description: "", inputSchema: {} }];
    const stream = engine.approveToolCall(
      round.feed({ ...body, result: "found", actionArgs: { tools } }),
    );
    const queuedReply = await postQueue("queue-pause", [queued("q1", "more")]);
    const events = await collect(stream);

    expect(queuedReply.status).toBe(200);
    expect(events.map((e) => e.type)).toContain("tool-call-pending");
    expect(storedClientIds(events)).toEqual([]);
    expect(sendMessageMock).not.toHaveBeenCalled();
    expect(messages.map((m) => m.role)).toEqual(["assistant"]);
  });

  it("stores no message taken when the round is stopped before its tool result", async () => {
    const { storage, messages } = memoryStorage();
    const engine = new AIEngine({ storage, toolProgress: true });
    const stop = new AbortController();
    const body = { userMessage: go, queueId: "queue-stop", actionArgs: { signal: stop.signal } };
    const round = await openRound(body);
    let queuedReply: Awaited<ReturnType<typeof postQueue>> | undefined;
    sendMessageMock.mockImplementationOnce(async function* () {
      queuedReply = await postQueue("queue-stop", [queued("q1", "too late")]);
      // The client goes away as the controller sees it: the signal aborts and the response closes.
      stop.abort();
      round.close();
      yield* answer(ghostCall);
    });
    // This provider ignores the signal, so the engine asks it once more; a real one's request aborts.
    sendMessageMock.mockImplementationOnce(() => answer(text("after the stop")));

    const events = await collect(engine.sendWithStream(round.feed(body)));

    expect(queuedReply?.status).toBe(200);
    expect(storedClientIds(events)).toEqual([undefined]);
    expect(request()).toEqual(["user:go", "assistant:tool-call"]);
    expect(messages.some((m) => JSON.stringify(m).includes("too late"))).toBe(false);
  });

  it.each([
    ["bare: true", { bare: true }],
    ["a seedCall", { seedCall: { title: "Open", args: {} } }],
  ])(
    "a send with %s opens no queue and stores none of its queuedMessages",
    async (_case, fields) => {
      const { storage, messages } = memoryStorage();
      const engine = new AIEngine({ storage, toolProgress: true });
      const body = {
        userMessage: go,
        ...fields,
        queueId: "queue-bare",
        queuedMessages: [queued("q1", "one")],
      };
      const round = await openRound(body);
      sendMessageMock.mockImplementation(() => answer(text("answer")));

      const queuedReply = await postQueue("queue-bare", [queued("q2", "two")]);
      const events = await collect(engine.sendWithStream(round.feed(body)));

      expect(queuedReply.status).toBe(409);
      expect(storedClientIds(events).filter((id) => id !== undefined)).toEqual([]);
      expect(messages.some((m) => JSON.stringify(m.content).includes("one"))).toBe(false);
    },
  );

  it.each([
    ["bare: true", true],
    ["bare: 1", 1],
  ])(
    "an approve with %s opens no queue and stores none of its queuedMessages",
    async (_case, bare) => {
      const { storage, messages } = memoryStorage();
      await storage.messages.create("t1", {
        role: "assistant",
        content: [{ type: "tool-call", toolCallId: "c1", toolName: "search", args: {} }],
      });
      const engine = new AIEngine({ storage, toolProgress: true });
      const body = {
        threadId: "t1",
        messageId: "m1",
        idx: 0,
        bare,
        queueId: "queue-bare",
        queuedMessages: [queued("q1", "one")],
      };
      const round = await openRound(body, "approveToolCall");
      sendMessageMock.mockImplementation(() => answer(text("answer")));

      const queuedReply = await postQueue("queue-bare", [queued("q2", "two")]);
      // The engine's type says boolean; the route hands it the body as the caller sent it.
      const events = await collect(
        engine.approveToolCall(round.feed({ ...body, result: "found" }) as unknown as never),
      );

      expect(queuedReply.status).toBe(409);
      expect(storedClientIds(events)).toEqual([]);
      expect(messages.some((m) => m.role === "user")).toBe(false);
    },
  );

  it("a deny with bare: true reads its queue, as a deny has no bare round", async () => {
    const { storage, messages } = memoryStorage();
    await storage.messages.create("t1", {
      role: "assistant",
      content: [{ type: "tool-call", toolCallId: "c1", toolName: "search", args: {} }],
    });
    const engine = new AIEngine({ storage, toolProgress: true });
    const body = { threadId: "t1", messageId: "m1", idx: 0, bare: true, queueId: "queue-deny" };
    const round = await openRound(body, "denyToolCall");
    sendMessageMock.mockImplementationOnce(() => answer(text("answer")));

    const stream = engine.denyToolCall(round.feed(body));
    const queuedReply = await postQueue("queue-deny", [queued("q1", "more")]);
    const events = await collect(stream);

    expect(queuedReply.status).toBe(200);
    expect(storedClientIds(events)).toEqual(["q1"]);
    expect(messages.map((m) => m.role)).toEqual(["assistant", "user", "assistant"]);
  });

  it("the OpenAI stream stores the queuedMessages after the round's message and reports none of them", async () => {
    const { storage, messages } = memoryStorage();
    const engine = new AIEngine({ storage, toolProgress: true });
    sendMessageMock.mockImplementationOnce(() => answer(text("answer")));

    const chunks = await collect(
      engine.sendWithStreamOpenAI({
        userMessage: go,
        queuedMessages: [queued("q1", "one")],
      } as never),
    );

    expect(JSON.stringify(chunks)).not.toContain("user-message-stored");
    expect(JSON.stringify(chunks)).not.toContain("q1");
    expect(request(0)).toEqual(["user:go", "user:one"]);
    expect(messages.map((m) => m.role)).toEqual(["user", "user", "assistant"]);
  });

  it("skips a queued message without an id", async () => {
    const { storage, messages } = memoryStorage();
    const engine = new AIEngine({ storage, toolProgress: true });
    sendMessageMock.mockImplementationOnce(() => answer(text("answer")));

    const events = await collect(
      engine.sendWithStream({
        userMessage: go,
        queuedMessages: [{ role: "user", content: [{ type: "text", text: "no id" }] }],
      } as never),
    );

    expect(storedClientIds(events)).toEqual([undefined]);
    expect(request(0)).toEqual(["user:go"]);
    expect(messages.map((m) => m.role)).toEqual(["user", "assistant"]);
  });
});
