// lib/lock.mjs: one run at a time per file, no lock left behind by a run that failed or was killed.

import { test } from "node:test";
import assert from "node:assert/strict";
import { spawn, spawnSync } from "node:child_process";
import { once } from "node:events";
import { existsSync, readdirSync, utimesSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { pathToFileURL } from "node:url";
import { setTimeout as sleep } from "node:timers/promises";
import { read, run, start, tmp, SCRIPTS } from "./helpers.mjs";
import { claimsOf, lock, STALE_MS } from "../lib/lock.mjs";

const LOCK = pathToFileURL(join(SCRIPTS, "lib", "lock.mjs")).href;
const script = (key, then) => ["--input-type=module", "-e", `import { lock } from ${JSON.stringify(LOCK)}; lock([${JSON.stringify(key)}]); ${then}`];

// A process that holds the lock of a key until it is killed.
async function holder(key) {
  const p = spawn(process.execPath, script(key, 'console.log("held"); setInterval(() => {}, 1000);'));
  await once(p.stdout, "data");
  return { pid: p.pid, kill: () => (p.kill("SIGKILL"), once(p, "exit")) };
}

test("a key another process holds is waited for, then refused with the process named; its death frees the key", async () => {
  const key = join(tmp(), "a.md");
  const h = await holder(key);
  try {
    assert.throws(() => lock([key], { waitMs: 200 }), new RegExp(`a\\.md is in use by another run of edits\\.mjs \\(process ${h.pid}\\)`));
    // all keys or none: the free one is not kept while the other is held
    const free = join(tmp(), "b.md");
    assert.throws(() => lock([free, key], { waitMs: 200 }));
    assert.deepEqual(claimsOf(free), []);
  } finally {
    await h.kill();
  }
  assert.equal(claimsOf(key).length, 1);
  lock([key], { waitMs: 200 })();
  assert.deepEqual(claimsOf(key), []);
});

test("a claim older than STALE_MS is not honoured, whoever has its process id now; a younger one is", async () => {
  const key = join(tmp(), "a.md");
  const h = await holder(key);
  try {
    const age = (ms) => utimesSync(claimsOf(key)[0], new Date(Date.now() - ms), new Date(Date.now() - ms));
    age(STALE_MS - 60_000);
    assert.throws(() => lock([key], { waitMs: 200 }));
    age(STALE_MS + 60_000);
    lock([key], { waitMs: 200 })();
  } finally {
    await h.kill();
  }
});

test("the lock is released when its process exits, throws or calls process.exit; a kill leaves a claim nobody honours", () => {
  for (const then of ["", 'throw new Error("x");', "process.exit(2);"]) {
    const key = join(tmp(), "a.md");
    spawnSync(process.execPath, script(key, then));
    assert.deepEqual(claimsOf(key), [], then);
  }
  const key = join(tmp(), "a.md");
  spawnSync(process.execPath, script(key, 'process.kill(process.pid, "SIGKILL");'));
  assert.equal(claimsOf(key).length, 1);
  lock([key], { waitMs: 200 })();
});

test("edits.mjs: apply and revert wait for the text and for the log, and leave no claim after an error", async () => {
  const dir = tmp();
  const file = join(dir, "a.md");
  const source = "In order to change the room, open it.\n";
  writeFileSync(file, source);
  const snap = join(dir, "a.json");
  run("measure.mjs", [file, "--no-tools", "--type=reference", `--json=${snap}`]);
  const edits = join(dir, "edits.json");
  writeFileSync(edits, JSON.stringify({ snapshots: { [file]: snap }, edits: [{ n: 1, file, was: "In order to change", became: "To change" }] }));
  const log = join(dir, "applied.json");
  for (const [args, held, before, after] of [
    [["apply", `--edits=${edits}`, `--log=${log}`], file, source, "To change the room, open it.\n"],
    [["revert", `--log=${log}`], log, "To change the room, open it.\n", source],
  ]) {
    const release = lock([held]);
    const done = start("edits.mjs", args);
    const early = await Promise.race([done, sleep(700, "waiting")]);
    assert.equal(early, "waiting", args[0]);
    assert.equal(read(file), before);
    release();
    assert.equal((await done).status, 0);
    assert.equal(read(file), after);
  }
  writeFileSync(log, "not json");
  assert.equal(run("edits.mjs", ["revert", `--log=${log}`]).status, 2);
  assert.equal(run("edits.mjs", ["apply", `--edits=${edits}`, `--log=${log}`]).status, 2);
  for (const key of [file, log]) assert.deepEqual(claimsOf(key), []);
  // the claims are in the temp folder, not beside the user's files
  assert.deepEqual(readdirSync(dir).sort(), ["a.json", "a.md", "applied.json", "edits.json"]);
  assert.ok(existsSync(file));
});

test("two names that differ by case wait for each other", () => {
  const key = join(tmp(), "Doc.md");
  lock([key]);
  assert.equal(claimsOf(key.toLowerCase()).length, 1);
});
