// Shared helpers of the text-check tests: paths, running a script, a temporary folder.

import { spawn, spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

export const TESTS = dirname(fileURLToPath(import.meta.url));
export const SCRIPTS = resolve(TESTS, "..");
export const SKILL = resolve(SCRIPTS, "..");
export const FIXTURES = join(TESTS, "fixtures");
export const fixture = (name) => join(FIXTURES, name);
export const read = (path) => readFileSync(path, "utf8");

export const tmp = () => mkdtempSync(join(tmpdir(), "text-check-test-"));

// Runs a script of the skill with node; returns { status, stdout, stderr }.
export function run(script, args, options = {}) {
  const p = spawnSync(process.execPath, [join(SCRIPTS, script), ...args], { encoding: "utf8", ...options });
  return { status: p.status, stdout: p.stdout, stderr: p.stderr };
}

// The same without waiting for it, for scripts that run at one time; resolves to { status, stdout, stderr }.
export function start(script, args, options = {}) {
  const p = spawn(process.execPath, [join(SCRIPTS, script), ...args], options);
  const out = { stdout: "", stderr: "" };
  for (const k of ["stdout", "stderr"]) p[k].setEncoding("utf8").on("data", (s) => (out[k] += s));
  return new Promise((done, fail) => p.on("error", fail).on("close", (status) => done({ status, ...out })));
}

// Blocks of a source text as the judge sees them: [{ tag, text, section }].
export async function judgeView(format, source) {
  const { fromSource } = await import("../lib/load.mjs");
  return fromSource(source, format).blocks.map((b) => ({ tag: b.kind === "prose" ? b.sub : b.kind, text: b.text, section: b.section }));
}
