#!/usr/bin/env node
/**
 * Applies the skill's edits to the source files and reverts them, without copies of the files and
 * without git.
 *
 *   node edits.mjs apply  --edits=edits.json --log=applied.json
 *   node edits.mjs revert --log=applied.json [--only=3,5]
 *
 * edits.json:
 *   {
 *     "snapshots": { "<file>": "<the measure.mjs --json snapshot taken before any edit>" },
 *     "edits": [ { "n": 1, "file": "<file>", "was": "<exact source text>", "became": "<new source text>",
 *                  "rule": "R6", "shown": { "was": "<as in the report>", "became": "…" } } ]
 *   }
 *
 * apply: every snapshot and file is read before the first write. A file that is not UTF-8 is not
 * edited (status "rejected"): rewriting it would replace its other bytes. Edits run one by one, in the
 * order given; edits whose paths name one file run on that file together (fileKey). An edit is applied only when `was` occurs
 * exactly once in the file, lies within the source lines of one extracted block and, in HTML, only on
 * lines that hold its text, not on a comment or a tag on a line of its own (status "outside"
 * otherwise), `became` is not empty and occurs exactly once after the edit (so revert can find it
 * again), and the protected tokens (⟦ ⟧ tokens, the link addresses of Markdown and of a <see href>,
 * numbers) and the tags the markup gives the blocks stay the same, in the same order, and match the
 * snapshot; plain text has no tags, and its lines stay instead: an edit stays within one line, adds no
 * line break and keeps each list marker with its number. An edit that changes them is undone at once
 * (status "protect"). The check is by line: code or markup that shares a line with a
 * block's text is guarded only by the protected tokens and the block's tag. Line breaks of `was` and
 * `became` follow the file's own (CRLF or LF). The log is written before each file: an existing log is
 * added to, so a second apply with the same --log is reverted with the first.
 *
 * revert: each selected applied edit, last first, is turned back when its `became` occurs exactly once
 * in the file; otherwise it is named and left alone, so later edits by anyone else survive.
 *
 * Exit code: 0, or 2 on a usage error or when the run fails (a missing file, a snapshot that is not
 * JSON). The statuses are in the output and the log.
 */

import { existsSync, mkdirSync, readFileSync, realpathSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { parseArgs, usage } from "./lib/args.mjs";
import { fromSource } from "./lib/load.mjs";
import { tokenDiff, tokenSequence } from "./lib/blocks.mjs";
import { REPORT_ONLY } from "./adapters/index.mjs";

// One key per file: its real path, so a relative or an absolute spelling, another case or a short (8.3)
// name on Windows, and a path through a link to its folder are one file (edits.test.mjs). A path that
// does not resolve keeps its own spelling; reading that file fails anyway.
const fileKey = (file) => {
  try {
    return realpathSync.native(file);
  } catch {
    return resolve(file);
  }
};

// Occurrences of needle in hay, overlapping ones included: "ab ab" occurs twice in "ab ab ab".
const count = (hay, needle) => {
  if (!needle) return 0;
  let n = 0;
  for (let i = hay.indexOf(needle); i >= 0; i = hay.indexOf(needle, i + 1)) n++;
  return n;
};
const replaceOnce = (hay, from, to) => {
  const i = hay.indexOf(from);
  return hay.slice(0, i) + to + hay.slice(i + from.length);
};
const lineAt = (s, i) => (s.slice(0, i).match(/\n/g) || []).length + 1;

function readText(file) {
  const bytes = readFileSync(file);
  const raw = bytes.toString("utf8");
  const bom = raw.startsWith("\uFEFF");
  const content = bom ? raw.slice(1) : raw;
  // a file that does not survive the round trip is not UTF-8: its bytes would be lost on writing
  return { utf8: Buffer.from(raw, "utf8").equals(bytes), bom, content, eol: content.includes("\r\n") ? "\r\n" : "\n" };
}
const writeText = (file, { bom, content }) => writeFileSync(file, (bom ? "\uFEFF" : "") + content);
const withEol = (s, eol) => (typeof s === "string" ? s.replace(/\r?\n/g, eol) : s);

// The first difference of two token sequences, as a protect detail, or null.
function orderDiff(before, after) {
  for (let k = 0; k < Math.max(before.length, after.length); k++)
    if (before[k] !== after[k]) return `order: ${before[k] ?? "nothing"} became ${after[k] ?? "nothing"}`;
  return null;
}

// The first difference of two line shapes (plain text: a line, a blank line, a list marker), or null.
function shapeDiff(before, after) {
  if (before.length !== after.length) return `lines: ${before.length} became ${after.length}`;
  const k = before.findIndex((s, i) => s !== after[i]);
  return k < 0 ? null : `line ${k + 1}: ${before[k]} became ${after[k]}`;
}

function apply(flags) {
  if (!flags.edits || !flags.log) usage("Usage: node edits.mjs apply --edits=edits.json --log=applied.json");
  const input = JSON.parse(readFileSync(flags.edits, "utf8"));
  const edits = input.edits || [];
  // every input is read before the first write, so a bad one leaves every file as it was
  const snapshots = new Map(Object.entries(input.snapshots || {}).map(([f, s]) => [fileKey(f), s]));
  if (edits.some((e) => typeof e.file !== "string")) usage(`every edit in ${flags.edits} needs its file`);
  const byKey = new Map();
  for (const e of edits) if (!byKey.has(fileKey(e.file))) byKey.set(fileKey(e.file), e.file);
  const files = [...byKey].map(([key, file]) => {
    const snapPath = snapshots.get(key);
    if (!snapPath) usage(`no snapshot for ${file} in ${flags.edits}: take one with measure.mjs --json before editing`);
    return { key, file, snap: JSON.parse(readFileSync(snapPath, "utf8")), text: readText(file) };
  });
  mkdirSync(dirname(resolve(flags.log)), { recursive: true });
  const log = existsSync(flags.log)
    ? JSON.parse(readFileSync(flags.log, "utf8"))
    : { created: new Date().toISOString(), snapshots: {}, edits: [] };
  log.snapshots = { ...log.snapshots, ...input.snapshots };
  const earlier = log.edits;
  const results = [];
  const save = () => writeFileSync(flags.log, JSON.stringify({ ...log, edits: [...earlier, ...results] }, null, 2));

  for (const { key, file, snap, text } of files) {
    const mine = edits.filter((e) => fileKey(e.file) === key);
    const reject = (e, status, detail) => results.push({ ...e, status, detail });

    if (REPORT_ONLY.has(snap.format)) {
      mine.forEach((e) => reject(e, "rejected", `${snap.format} is report only: edit the source it is generated from`));
      continue;
    }
    if (!text.utf8) {
      mine.forEach((e) => reject(e, "rejected", "the file is not UTF-8: its other bytes would be lost on writing"));
      continue;
    }
    const start = tokenDiff(snap.tokens, fromSource(text.content, snap.format).tokens);
    if (start.length) {
      // a snapshot taken by an earlier version of the skill can differ too: its reading of the file changed
      mine.forEach((e) => reject(e, "rejected", `the file, or the skill's reading of it, changed since the snapshot (${start[0]}…): measure it again`));
      continue;
    }
    const mark = results.length;
    let changed = false;
    for (const e of mine) {
      const was = withEol(e.was, text.eol);
      const became = withEol(e.became, text.eol);
      const rec = { ...e, was, became };
      if (typeof was !== "string" || typeof became !== "string") {
        reject(rec, "rejected", "was and became must be strings");
        continue;
      }
      if (!became) {
        reject(rec, "rejected", "became is empty: widen was and became by a neighbouring word, so revert can find the place");
        continue;
      }
      const n = count(text.content, was);
      if (n !== 1) {
        reject(rec, n ? "ambiguous" : "not-found", `was occurs ${n} times in the file`);
        continue;
      }
      const before = fromSource(text.content, snap.format);
      const at = text.content.indexOf(was);
      const first = lineAt(text.content, at);
      const last = lineAt(text.content, at + was.length - 1);
      const lines = Array.from({ length: last - first + 1 }, (_, k) => first + k);
      const holds = (b) => b.line != null && b.line <= first && last <= (b.endLine ?? b.line) && (!b.textLines || lines.every((l) => b.textLines.has(l)));
      // plain text first: a was across a line break is refused as such, whichever blocks it reaches
      if (before.adapted.lineShape && was.includes("\n")) {
        reject(rec, "protect", "plain text: was spans a line break, and an edit of plain text stays within one line");
        continue;
      }
      if (!before.blocks.some(holds)) {
        reject(rec, "outside", `was spans lines ${first}-${last}, outside the lines of every extracted block`);
        continue;
      }
      const candidate = replaceOnce(text.content, was, became);
      const k = count(candidate, became);
      if (k !== 1) {
        reject(rec, "rejected", `became occurs ${k} times after the edit: widen it, so revert can find it`);
        continue;
      }
      const after = fromSource(candidate, snap.format);
      const diff = tokenDiff(snap.tokens, after.tokens);
      const tags = !before.adapted.derivedTags;
      const order = orderDiff(tokenSequence(before.blocks, { tags }), tokenSequence(after.blocks, { tags }));
      const shape = before.adapted.lineShape && shapeDiff(before.adapted.lineShape, after.adapted.lineShape);
      if (diff.length || order || shape) {
        reject(rec, "protect", [...diff, ...(order ? [order] : []), ...(shape ? [shape] : [])].join("; "));
        continue;
      }
      text.content = candidate;
      changed = true;
      results.push({ ...rec, status: "applied" });
    }
    if (changed) {
      save();
      try {
        writeText(file, text);
      } catch (err) {
        for (const r of results.slice(mark)) if (r.status === "applied") Object.assign(r, { status: "failed", detail: `writing the file failed: ${err.message}` });
        save();
        throw err;
      }
    }
  }
  save();
  for (const r of [...results].sort((a, b) => (a.n ?? 0) - (b.n ?? 0)))
    console.log(`#${r.n} ${r.status}${r.rule ? ` [${r.rule}]` : ""}${r.detail ? `: ${r.detail}` : ""}`);
  const applied = results.filter((r) => r.status === "applied").length;
  console.log(`Applied ${applied} of ${results.length}; log ${flags.log}`);
}

function revert(flags) {
  if (!flags.log) usage("Usage: node edits.mjs revert --log=applied.json [--only=3,5]");
  const log = JSON.parse(readFileSync(flags.log, "utf8"));
  const only = flags.only ? new Set(String(flags.only).split(",").map((s) => Number(s.trim()))) : null;
  const applied = (e) => e.status === "applied";
  if (only) {
    // a number can be in the log more than once: an edit fixed and applied again by a later apply
    for (const n of only) {
      const all = log.edits.filter((x) => x.n === n);
      if (!all.length) console.log(`#${n} not in the log`);
      else if (!all.some(applied)) console.log(`#${n} was not applied (${all[all.length - 1].status}), nothing to revert`);
      else if (all.filter(applied).every((e) => e.reverted)) console.log(`#${n} already reverted`);
    }
  }
  const chosen = log.edits.filter((e) => applied(e) && !e.reverted && (!only || only.has(e.n)));
  const byFile = new Map();
  for (const e of chosen) byFile.set(fileKey(e.file), [...(byFile.get(fileKey(e.file)) || []), e]);
  for (const list of byFile.values()) {
    const file = list[0].file;
    const text = readText(file);
    if (!text.utf8) {
      for (const e of list) console.log(`#${e.n} not reverted: ${file} is not UTF-8 now`);
      continue;
    }
    let changed = false;
    for (const e of [...list].reverse()) {
      const became = withEol(e.became, text.eol);
      const was = withEol(e.was, text.eol);
      const n = count(text.content, became);
      if (n !== 1) {
        console.log(`#${e.n} not reverted: its new text occurs ${n} times in ${file} (changed after the skill, or repeated)`);
        e.revertNote = `became occurs ${n} times`;
        continue;
      }
      text.content = replaceOnce(text.content, became, was);
      e.reverted = true;
      changed = true;
      console.log(`#${e.n} reverted`);
    }
    if (changed) {
      writeText(file, text);
      // after each file, so a failure on a later file leaves a log that names what is reverted
      writeFileSync(flags.log, JSON.stringify(log, null, 2));
    }
  }
  writeFileSync(flags.log, JSON.stringify(log, null, 2));
}

try {
  const { positional, flags } = parseArgs(process.argv.slice(2), ["edits", "log", "only"]);
  if (positional[0] === "apply") apply(flags);
  else if (positional[0] === "revert") revert(flags);
  else usage("Usage: node edits.mjs apply --edits=edits.json --log=applied.json | revert --log=applied.json [--only=3,5]");
} catch (err) {
  usage(`edits.mjs: ${err.message}`);
}
