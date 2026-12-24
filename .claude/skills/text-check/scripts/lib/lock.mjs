// One run of edits.mjs at a time per file. A run reads a file, changes it and writes it back, so two
// runs at one time would lose the edits of one of them (the text), or its records (the log).
//
// A lock is a claim: an empty file of its own in the system temp folder, named by the key, the process
// id and a random part. A run first writes its claims, then looks for others': of two runs, the later
// to look sees the claim of the other, so both never go on. A run that sees one takes all its claims
// back and tries again after a random pause, so no call waits while holding part of its keys. A claim
// is removed when the process exits, on an error too. One left by a killed process is not honoured:
// its process is gone, or, when the system gave the id to another one, it is older than STALE_MS. No
// two claims share a name, so removing a dead one cannot remove a live one.
//
// Runs with different temp folders do not see each other's claims.

import { createHash, randomBytes } from "node:crypto";
import { mkdirSync, readdirSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { basename, join } from "node:path";

// How long a run waits for a file before it gives up.
export const WAIT_MS = 30_000;
// A claim this old belongs to no run: one takes seconds.
export const STALE_MS = 10 * 60_000;

// a folder per user, since one user cannot write into another's
const FOLDER = join(tmpdir(), `text-check-locks${process.getuid ? `-${process.getuid()}` : ""}`);

// Two names that differ by case are one file on Windows and macOS; elsewhere they only wait for each other.
const prefixOf = (key) => `${createHash("sha256").update(key.toLowerCase()).digest("hex").slice(0, 32)}.`;
const pidOf = (claim) => Number(basename(claim).split(".")[1]);

function alive(pid) {
  try {
    process.kill(pid, 0); // sends nothing, only looks for the process
    return true;
  } catch (err) {
    return err.code !== "ESRCH";
  }
}

const drop = (claim) => {
  try {
    rmSync(claim, { force: true });
  } catch {
    // it dies with its process
  }
};

export function claimsOf(key) {
  try {
    return readdirSync(FOLDER).filter((name) => name.startsWith(prefixOf(key))).map((name) => join(FOLDER, name));
  } catch (err) {
    if (err.code === "ENOENT") return [];
    throw err;
  }
}

// The first claim of another live run on a key, or undefined; claims nobody holds are removed.
function heldBy(key) {
  return claimsOf(key).find((claim) => {
    if (pidOf(claim) === process.pid) return false;
    let age;
    try {
      age = Date.now() - statSync(claim).mtimeMs;
    } catch {
      return false; // taken back in the meantime
    }
    if (age <= STALE_MS && alive(pidOf(claim))) return true;
    drop(claim);
    return false;
  });
}

// Waits until the keys (file paths) are free, takes all of them and returns a function that releases
// them. Throws after waitMs.
export function lock(keys, { waitMs = WAIT_MS } = {}) {
  const until = Date.now() + waitMs;
  mkdirSync(FOLDER, { recursive: true });
  for (;;) {
    const mine = [];
    const release = () => {
      mine.forEach(drop);
      process.off("exit", release);
    };
    process.on("exit", release);
    let other;
    try {
      for (const prefix of new Set(keys.map(prefixOf))) {
        const claim = join(FOLDER, `${prefix}${process.pid}.${randomBytes(6).toString("hex")}`);
        mine.push(claim);
        writeFileSync(claim, "", { flag: "wx" });
      }
      for (const key of keys) {
        const claim = heldBy(key);
        if (claim) {
          other = { key, claim };
          break;
        }
      }
    } catch (err) {
      release();
      throw err;
    }
    if (!other) return release;
    release();
    if (Date.now() >= until) throw new Error(`${other.key} is in use by another run of edits.mjs (process ${pidOf(other.claim)}): try again when it ends`);
    Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 10 + Math.random() * 40);
  }
}
