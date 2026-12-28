#!/usr/bin/env node
// The outside tools: Vale (the Microsoft style), textstat (FKGL, FRE, Fog) and vacuum (OpenAPI
// documents). Each is optional: a tool that is not found is MISSING in the report, never a failure of
// the run. A tool that runs but misses its canary checked nothing: it is FAILED and its output dropped.
//
// Finding them: VALE_BIN, VACUUM_BIN, TEXTSTAT_PYTHON, else PATH. The Microsoft style lives in Vale's
// global StylesPath (`vale ls-dirs`) or in TEXT_CHECK_VALE_STYLES; `--sync-vale` downloads
// it there, and the skill runs that only after asking the user.
//
// Usage:
//   node tools.mjs --check        what is found, what is missing, and whether each tool passes its canary
//   node tools.mjs --sync-vale    vale sync of the Microsoft style into the StylesPath

import { spawnSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, writeFileSync, statSync, mkdtempSync } from "node:fs";
import { delimiter, dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { tmpdir } from "node:os";

const HERE = dirname(fileURLToPath(import.meta.url));
const SKILL = resolve(HERE, "..");

// Milliseconds a tool run may take before it counts as failed.
export const TOOL_TIMEOUT_MS = 300_000;

const isFile = (p) => {
  try {
    return statSync(p).isFile();
  } catch {
    return false;
  }
};

export function which(name) {
  // On Windows a command is a file with one of the PATHEXT extensions; elsewhere the bare name.
  const exts = process.platform === "win32" ? (process.env.PATHEXT || ".EXE;.CMD;.BAT;.COM").split(";").filter(Boolean).map((e) => e.toLowerCase()) : [""];
  for (const dir of (process.env.PATH || "").split(delimiter)) {
    if (!dir) continue;
    for (const ext of exts) {
      const p = join(dir, name + ext);
      if (isFile(p)) return p;
    }
  }
  return null;
}

// Runs a tool and waits; a cmd shim (npm installs vacuum.cmd) goes through the shell, which spawnSync
// alone does not do.
export function run(bin, args, options = {}) {
  const shim = /\.(cmd|bat)$/i.test(bin);
  if (shim && [bin, ...args].some((a) => /[&|<>^%"]/.test(a)))
    return { error: new Error(`${bin} is a cmd shim and an argument holds one of & | < > ^ % "; point the variable at the binary itself`) };
  const quote = (a) => (shim && /\s/.test(a) ? `"${a}"` : a);
  return spawnSync(shim ? quote(bin) : bin, shim ? args.map(quote) : args, {
    encoding: "utf8",
    timeout: TOOL_TIMEOUT_MS,
    maxBuffer: 512 * 1024 * 1024,
    shell: shim,
    ...options,
  });
}

const fromEnv = (name) => (process.env[name] && isFile(process.env[name]) ? process.env[name] : null);

// --- Vale ----------------------------------------------------------------------------------------

export function findVale() {
  return fromEnv("VALE_BIN") || which("vale");
}

export function valeStylesPath(vale) {
  if (process.env.TEXT_CHECK_VALE_STYLES) return process.env.TEXT_CHECK_VALE_STYLES;
  const p = run(vale, ["ls-dirs", "--output=JSON"]);
  try {
    return JSON.parse(p.stdout).StylesPath || null;
  } catch {
    return null;
  }
}

function valeConfig(work, styles) {
  const ini = readFileSync(join(SKILL, "vale", ".vale.ini"), "utf8").replace(/^StylesPath = .*$/m, `StylesPath = ${styles.replace(/\\/g, "/")}`);
  mkdirSync(work, { recursive: true });
  const path = join(work, ".vale.ini");
  writeFileSync(path, ini);
  return path;
}

// A paragraph the Microsoft style has to flag; a run that leaves it clean checked nothing.
export const VALE_CANARY = "Utilize the menu, e.g. the one on the top.";

const codeSpan = (s) => (s.includes("`") ? `\`\` ${s} \`\`` : `\`${s}\``);

// blocks → { status: ok | missing | failed | skipped, note, alerts: [{ block, line, check, severity, message, match }] }
export function runVale(blocks, lang, work) {
  if (lang !== "en") return { status: "skipped", note: "English only" };
  const vale = findVale();
  if (!vale) return { status: "missing", note: "not found (VALE_BIN or PATH)" };
  const styles = valeStylesPath(vale);
  if (!styles) return { status: "failed", note: "no StylesPath: vale ls-dirs gave none; set TEXT_CHECK_VALE_STYLES" };
  if (!existsSync(join(styles, "Microsoft")))
    return { status: "missing", note: `style Microsoft not synced into ${styles}: ask the user, then node tools.mjs --sync-vale` };
  // absolute: Vale runs with the folder as its working directory, and a relative --config would miss
  const folder = resolve(work, "vale");
  const config = valeConfig(folder, styles);
  const out = [];
  const lineToBlock = new Map();
  blocks.forEach((b, i) => {
    const text = b.parts
      .map((p) => (typeof p === "string" ? p : p.hidden ? "" : codeSpan(p.protect)))
      .join("")
      .replace(/\s+/g, " ")
      .trim();
    if (!text) return;
    lineToBlock.set(out.length + 1, i);
    out.push(b.kind === "heading" ? `## ${text}` : text, "");
  });
  const canaryLine = out.length + 1;
  out.push(VALE_CANARY, "");
  const file = join(folder, "text.md");
  writeFileSync(file, out.join("\n"));
  const p = run(vale, ["--config", config, "--output=JSON", "text.md"], { cwd: folder });
  if (p.error) return { status: "failed", note: String(p.error.message).slice(0, 300) };
  let data;
  try {
    data = JSON.parse(p.stdout || "{}");
  } catch {
    return { status: "failed", note: (p.stderr || p.stdout || "").trim().slice(0, 300) };
  }
  const alerts = Object.values(data).flat();
  if (!alerts.some((a) => a.Line === canaryLine)) return { status: "failed", note: "the canary got no alert: Vale checked nothing, its alerts are dropped" };
  const mapped = alerts
    .filter((a) => a.Line !== canaryLine)
    .map((a) => ({ block: lineToBlock.get(a.Line), check: a.Check, severity: a.Severity, message: a.Message, match: a.Match }))
    .filter((a) => a.block !== undefined)
    .map((a) => ({ ...a, line: blocks[a.block].line ?? null, section: blocks[a.block].section }));
  return { status: "ok", note: `style Microsoft from ${styles}`, alerts: mapped };
}

export function syncVale() {
  const vale = findVale();
  if (!vale) return { ok: false, note: "Vale not found (VALE_BIN or PATH)" };
  const styles = valeStylesPath(vale);
  if (!styles) return { ok: false, note: "no StylesPath; set TEXT_CHECK_VALE_STYLES" };
  mkdirSync(styles, { recursive: true });
  const config = valeConfig(mkdtempSync(join(tmpdir(), "text-check-vale-")), styles);
  const p = run(vale, ["--config", config, "sync"]);
  const ok = !p.error && p.status === 0 && existsSync(join(styles, "Microsoft"));
  return { ok, note: ok ? `Microsoft synced into ${styles}` : (p.error?.message || p.stderr || p.stdout || "").trim().slice(0, 300) };
}

// --- textstat ------------------------------------------------------------------------------------

export function findTextstatPython() {
  if (process.env.TEXTSTAT_PYTHON) return { python: process.env.TEXTSTAT_PYTHON, configured: true };
  for (const name of ["python3", "python"]) {
    const py = which(name);
    if (py && run(py, ["-I", "-c", "import textstat"]).status === 0) return { python: py, configured: false };
  }
  return { python: null };
}

// What textstat gives for TEXTSTAT_CANARY (tools.test.mjs pins the exact numbers), with room for another version.
const TEXTSTAT_CANARY = "The service sends the file to the room. The owner reads it.";
const TEXTSTAT_RANGES = { fkgl: [0, 2], fre: [90, 115], fog: [1.5, 4] };
export const textstatCanary = (numbers) => Object.entries(TEXTSTAT_RANGES).every(([k, [from, to]]) => numbers?.[k] >= from && numbers[k] <= to);

// text → { status, note, numbers: { fkgl, fre, fog } }
export function runTextstat(text, lang) {
  if (lang !== "en") return { status: "skipped", note: "English only" };
  const { python, configured } = findTextstatPython();
  if (!python) return { status: "missing", note: "not found (TEXTSTAT_PYTHON, or python3/python with textstat)" };
  if (configured && !isFile(python)) return { status: "failed", note: `TEXTSTAT_PYTHON ${python} does not exist` };
  const canary = askTextstat(python, TEXTSTAT_CANARY);
  if (canary.status === "ok" && !textstatCanary(canary.numbers)) return { status: "failed", note: `the canary got other numbers: ${JSON.stringify(canary.numbers)}` };
  return canary.status === "ok" ? askTextstat(python, text) : canary;
}

function askTextstat(python, text) {
  const p = run(python, ["-I", join(HERE, "textstat_worker.py")], { input: JSON.stringify({ text }) });
  if (p.error || p.status !== 0) return { status: "failed", note: (p.error?.message || p.stderr || "").trim().split("\n").pop().slice(0, 300) };
  try {
    return { status: "ok", note: python, numbers: JSON.parse(p.stdout) };
  } catch {
    return { status: "failed", note: "the worker printed no JSON" };
  }
}

// --- vacuum --------------------------------------------------------------------------------------

export function findVacuum() {
  return fromEnv("VACUUM_BIN") || which("vacuum");
}

// --no-update-check: the flag vacuum --help lists as "Disable checking for newer vacuum releases";
// tools.test.mjs shows only that vacuum accepts it.
export const VACUUM_ARGS = ["spectral-report", "--no-update-check", "-q", "-n", "-o"];

// A finding of vacuum's built-in rules counts when its rule or its path is about a description or a
// summary; the rule names are not listed here, they change between vacuum versions.
const ABOUT_TEXT = /description|summary/i;

function vacuumReport(vacuum, file) {
  const p = run(vacuum, [...VACUUM_ARGS, file]);
  if (p.error) return { error: String(p.error.message).slice(0, 300) };
  const text = p.stdout || "";
  for (const m of text.matchAll(/\[/g)) {
    try {
      const value = JSON.parse(text.slice(m.index));
      if (Array.isArray(value)) return { results: value };
    } catch {
      // vacuum may print a banner before the report; try the next [
    }
  }
  return { error: (p.stderr || text).trim().slice(0, 300) };
}

const VACUUM_CANARY = {
  openapi: "3.0.1",
  info: { title: "canary", version: "1" },
  paths: { "/canary": { get: { operationId: "canary", summary: "Canary", responses: { 200: { description: "OK" } } } } },
};

// file → { status, note, findings: [{ code, message, line, path }] }
export function runVacuum(file, work) {
  const vacuum = findVacuum();
  if (!vacuum) return { status: "missing", note: "not found (VACUUM_BIN or PATH)" };
  work = resolve(work);
  mkdirSync(work, { recursive: true });
  const canary = join(work, "vacuum-canary.json");
  writeFileSync(canary, JSON.stringify(VACUUM_CANARY));
  const c = vacuumReport(vacuum, canary);
  if (c.error) return { status: "failed", note: c.error };
  if (!c.results.some((r) => ABOUT_TEXT.test(r.code || "") || ABOUT_TEXT.test((r.path || []).join(".")))) {
    return { status: "failed", note: "the canary (an operation without a description) got no finding about descriptions: vacuum checked nothing" };
  }
  const r = vacuumReport(vacuum, file);
  if (r.error) return { status: "failed", note: r.error };
  const findings = r.results
    .filter((x) => ABOUT_TEXT.test(x.code || "") || ABOUT_TEXT.test((x.path || []).join(".")))
    .map((x) => ({ code: x.code, message: x.message, line: x.range?.start?.line != null ? x.range.start.line + 1 : null, path: (x.path || []).join(".") }));
  return { status: "ok", note: "built-in rules", findings };
}

// --- CLI -----------------------------------------------------------------------------------------

function check() {
  const missing = [];
  const failed = [];
  const work = mkdtempSync(join(tmpdir(), "text-check-tools-"));
  const sample = [{ kind: "prose", parts: ["The service sends the file to the room."], line: 1, section: "" }];

  const vale = runVale(sample, "en", work);
  console.log(`  Vale       ${vale.status}: ${vale.note}`);
  const stat = runTextstat(TEXTSTAT_CANARY, "en");
  console.log(`  textstat   ${stat.status}: ${stat.note}${stat.numbers ? ` (FKGL ${stat.numbers.fkgl})` : ""}`);
  const doc = join(work, "sample.json");
  writeFileSync(doc, JSON.stringify(VACUUM_CANARY));
  const vac = runVacuum(doc, work);
  console.log(`  vacuum     ${vac.status}: ${vac.note}`);
  for (const [name, r] of [["Vale", vale], ["textstat", stat], ["vacuum", vac]]) {
    if (r.status === "missing") missing.push(name);
    if (r.status === "failed") failed.push(name);
  }
  console.log(`MISSING TOOLS: ${missing.length ? missing.join(", ") : "none"}`);
  if (failed.length) console.log(`FAILED TOOLS: ${failed.join(", ")}`);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const flag = process.argv[2];
  if (flag === "--check") check();
  else if (flag === "--sync-vale") {
    const r = syncVale();
    console.log(r.note);
    process.exit(r.ok ? 0 : 1);
  } else {
    console.error("Usage: node tools.mjs --check | --sync-vale");
    process.exit(2);
  }
}
