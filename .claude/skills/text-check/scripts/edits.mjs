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
 * apply: every snapshot and file is read before the first write. A file that is not UTF-8 is not edited
 * (status "rejected"): rewriting it would replace its other bytes. Edits run one by one, in the order
 * given; edits whose paths name one file run on that file together (fileKey). An edit is applied only when
 * `was` occurs exactly once in the file, lies within the source lines of one extracted block and, in HTML,
 * only on lines that hold its text, not on a comment or a tag on a line of its own (status "outside"
 * otherwise), `became` is not empty and occurs exactly once after the edit (so revert can find it again),
 * and the protected tokens (⟦ ⟧ tokens, the link addresses of Markdown and of a <see href>, numbers), the
 * markup that writes a ⟦ ⟧ token and the tags the markup gives the blocks stay the same, in the same order, and match the snapshot; plain
 * text has no tags, and its lines stay instead: an edit stays within one line, adds no line break and
 * keeps each list marker with its number. In Markdown the lists and quotes a text is in stay too (nest,
 * lib/blocks.mjs). The form of a file that is not plain text stays whole (formDiff): its comments and
 * scripts, in Markdown its code blocks and breaks too, its character references, in a .cs or an HTML file its markup, and in a .cs file the strings of
 * the code that are no text. In Markdown a heading that a link of the file leads to (as far as
 * references/formats.md says), and the name of an OpenSpec requirement or scenario, keep their words. In HTML an
 * edit changes no tag but for the value of an alt and a pair of plain emphasis. An edit that changes any of these is undone at once (status "protect"). The check is by line: code or markup that shares a line with
 * a block's text is guarded only by the protected tokens, the block's tag and the form. Line breaks of
 * `was` and `became` follow the file's own (CRLF or LF). The log is written before each file: an existing
 * log is added to, so a second apply with the same --log is reverted with the first. The log names each
 * file by its full real path, whatever spelling edits.json used, so revert works from any folder. For
 * revert it also holds, per applied edit, its offset, the hash of the file before and after it and the text
 * around its place.
 *
 * revert: each selected applied edit is turned back at the place its record in the log gives: by the
 * hashes when nobody else changed the file, else by the text around the place (lib/places.mjs). When the
 * place is not certain (rewritten, changed right next to it, or two places alike), or a later edit of the
 * log that stays rewrote its text, the edit is named with the reason and left alone, and it stays in the
 * log as applied. The limit: when the place was rewritten by hand and the file has nearly the same text
 * elsewhere, that text can be taken for the place, and is changed or called "already back". An edit the
 * file does not hold any more (its old text put back by hand, or a run cut short between the log and the
 * file) is "already back": the file stays as it is and the log takes it as reverted. The records of the
 * edits that stay are written anew, for the next revert. An edit of an older log, which holds no
 * surroundings, is turned back when its `became` occurs exactly once and not inside its `was`. A file that
 * cannot be read or written, or that an older log names by a relative path, is named too: the edits of the
 * other files are reverted, its own stay in the log as applied, and the exit code is 2.
 *
 * The text and the log are each written as a whole (lib/write.mjs): a run that is cut short leaves the old
 * one or the new one, never a part. A file saved by someone after the run read it is not written: its edits
 * are "failed" on apply and "not reverted" on revert. On apply a file that cannot be written is the same:
 * its edits are "failed", and the other files are still done. When the log cannot be written either, the run
 * stops, and its output names the edits up to there and those it did not reach.
 *
 * A run holds its log and its files until it ends; another run that needs one of them waits
 * (lib/lock.mjs).
 *
 * Exit code: 0, or 2 on a usage error, when the run fails (a missing file, a snapshot that is not
 * JSON, a file another run holds too long), when apply could not write a file or when revert could not reach one. The statuses are in
 * the output and the log.
 */

import { existsSync, mkdirSync, readFileSync, realpathSync } from "node:fs";
import { basename, dirname, join, normalize, resolve } from "node:path";
import { parseArgs, usage } from "./lib/args.mjs";
import { fromSource } from "./lib/load.mjs";
import { lock } from "./lib/lock.mjs";
import { placesOf, replaceAt, revertEdits, withEol } from "./lib/places.mjs";
import { tokenDiff, tokenSequence } from "./lib/blocks.mjs";
import { writeWhole } from "./lib/write.mjs";
import { FORMATS, REPORT_ONLY } from "./adapters/index.mjs";

// One key per file: its real path, so a relative or an absolute spelling, another case or a short (8.3)
// name on Windows, and a path through a link to its folder are one file (edits.test.mjs). Of a file that
// does not exist (a new log), the part that exists is resolved.
const fileKey = (file) => {
  const path = resolve(file);
  try {
    return realpathSync.native(path);
  } catch {
    return dirname(path) === path ? path : join(fileKey(dirname(path)), basename(path));
  }
};

// A path that names one file whatever the current folder is, and on Windows the current drive too.
const isFull = (file) => typeof file === "string" && resolve(file) === normalize(file);

const count = (hay, needle) => placesOf(hay, needle).length;
const lineAt = (s, i) => (s.slice(0, i).match(/\n/g) || []).length + 1;

function readText(file) {
  const bytes = readFileSync(file);
  const raw = bytes.toString("utf8");
  const bom = raw.startsWith("\uFEFF");
  const content = bom ? raw.slice(1) : raw;
  // a file that does not survive the round trip is not UTF-8: its bytes would be lost on writing
  return { utf8: Buffer.from(raw, "utf8").equals(bytes), bytes, bom, content, eol: content.includes("\r\n") ? "\r\n" : "\n" };
}
// `bytes`: what the file held when it was read; a file saved by someone since is not written
const writeText = (file, { bom, content, bytes }) => writeWhole(file, (bom ? "\uFEFF" : "") + content, bytes);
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

// The items of a list that the other one does not have as often.
const extra = (list = [], other = []) => {
  const left = [...other];
  return list.filter((x) => {
    const i = left.indexOf(x);
    if (i >= 0) left.splice(i, 1);
    return i < 0;
  });
};

// The first and the last offset of the characters that differ between was, which starts at `at`, and became.
function changedPlace(at, was, became) {
  const shorter = Math.min(was.length, became.length);
  let start = 0;
  while (start < shorter && was[start] === became[start]) start++;
  let tail = 0;
  while (tail < shorter - start && was.at(-1 - tail) === became.at(-1 - tail)) tail++;
  return [at + start, at + was.length - tail];
}

// What an edit broke in the form of the file (an adapter's `form`), or null: a change of what a reader
// does not see, an error the file did not have as often before, or a change of the shape around the texts.
// An error from before the edit stays allowed, so a file that has one can be edited.
// place: the first and the last offset of what the edit changes in the file before it.
function formDiff(before, after, place) {
  const hidden = before.hidden ?? [];
  const nowHidden = after.hidden ?? [];
  for (let k = 0; k < Math.max(hidden.length, nowHidden.length); k++)
    if (hidden[k] !== nowHidden[k])
      return `form: the edit changes a comment, a script or another part that is not shown: ${(nowHidden[k] ?? hidden[k]).slice(0, 60)}`;
  // an edit of an alt text that also changes the file around it: a quote or a > ended the attribute early
  const same = (list) => before[list].join("\n") === after[list].join("\n");
  const inAlt = () => before.altPlaces.some(([from, to]) => from <= place[0] && place[1] <= to);
  if (before.alts && before.aroundAlts !== after.aroundAlts && (!same("alts") || inAlt()))
    return "form: the edit reaches past the value of an alt attribute: keep it to the value, in quotes that its words do not hold";
  const [error] = extra(after.errors, before.errors);
  if (error) return `form: ${error}`;
  // a new "&word;" of no known name is text ("AT&T;"), unless the edit has it in place of another "&word;",
  // which can be a character reference, known here or not
  const all = (form) => [...(form.references ?? []), ...(form.unknown ?? [])];
  const [heading] = extra(before.anchors, after.anchors);
  if (heading) return `form: the edit rewords ${heading}`;
  const [unknown] = extra(after.unknown, before.unknown);
  const [lost] = extra(all(before), all(after));
  if (unknown && lost) return `form: ${lost} is gone, and ${unknown} is no character reference this skill knows (write the character itself, or &amp; for an &)`;
  const shape = before.shape ?? [];
  const now = after.shape ?? [];
  if (shape.length === now.length && shape.every((s, i) => s === now[i])) return null;
  if (before.alts) return "form: the edit changes a tag: keep every tag and its attributes; only an alt text, or a plain pair of b, em, i or strong, can change";
  return "form: the edit changes the code around the texts, or a line of a doc comment lost its ///";
}

function apply(flags) {
  if (!flags.edits || !flags.log) usage("Usage: node edits.mjs apply --edits=edits.json --log=applied.json");
  const input = JSON.parse(readFileSync(flags.edits, "utf8"));
  const given = input.edits || [];
  // every input is read before the first write, so a bad one leaves every file as it was
  const snapshots = new Map(Object.entries(input.snapshots || {}).map(([f, s]) => [fileKey(f), s]));
  if (given.some((e) => typeof e.file !== "string")) usage(`every edit in ${flags.edits} needs its file`);
  // revert finds an edit by its number
  if (given.some((e) => !Number.isSafeInteger(e.n) || e.n < 0) || new Set(given.map((e) => e.n)).size < given.length)
    usage(`every edit in ${flags.edits} needs its own number n, a whole one from 0 up`);
  const edits = given.map((e) => ({ ...e, file: fileKey(e.file) }));
  const names = [...new Set(edits.map((e) => e.file))];
  lock([fileKey(flags.log), ...names]);
  const files = names.map((file) => {
    const snapPath = snapshots.get(file);
    if (!snapPath) usage(`no snapshot for ${file} in ${flags.edits}: take one with measure.mjs --json before editing`);
    const snap = JSON.parse(readFileSync(snapPath, "utf8"));
    if (!snap?.tokens || !FORMATS.includes(snap.format)) usage(`${snapPath} is no snapshot of measure.mjs --json`);
    return { file, snap, text: readText(file) };
  });
  mkdirSync(dirname(resolve(flags.log)), { recursive: true });
  const log = existsSync(flags.log)
    ? JSON.parse(readFileSync(flags.log, "utf8"))
    : { created: new Date().toISOString(), snapshots: {}, edits: [] };
  log.snapshots = { ...log.snapshots, ...Object.fromEntries([...snapshots].map(([f, s]) => [f, resolve(s)])) };
  const earlier = log.edits;
  const results = [];
  const save = () => writeWhole(flags.log, JSON.stringify({ ...log, edits: [...earlier, ...results] }, null, 2));
  const report = () => {
    for (const r of [...results].sort((a, b) => a.n - b.n))
      console.log(`#${r.n} ${r.status}${r.rule ? ` [${r.rule}]` : ""}${r.detail ? `: ${r.detail}` : ""}`);
    const applied = results.filter((r) => r.status === "applied").length;
    const reached = new Set(results.map((r) => r.n));
    for (const e of edits) if (!reached.has(e.n)) console.log(`#${e.n} not reached: the run stopped before it`);
    console.log(`Applied ${applied} of ${edits.length}; log ${flags.log}`);
  };

  // where the results of the file being edited start: until it is written, none of its edits stands
  let unwritten = 0;
  try {
    editFiles();
    save();
  } catch (err) {
    for (const r of results.slice(unwritten)) if (r.status === "applied") Object.assign(r, { status: "failed", detail: `the run stopped before the file was written: ${err.message}` });
    throw err;
  } finally {
    // a run that stops too: the files before that are edited
    report();
  }

  function editFiles() {
    for (const { file, snap, text } of files) {
      unwritten = results.length;
      const mine = edits.filter((e) => e.file === file);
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
        const { text: candidate, record } = replaceAt(text.content, at, was, became);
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
        const form = before.adapted.form && formDiff(before.adapted.form, after.adapted.form, changedPlace(at, was, became));
        if (diff.length || order || shape || form) {
          reject(rec, "protect", [...diff, order, shape, form].filter(Boolean).join("; "));
          continue;
        }
        results.push({ ...rec, status: "applied", ...record });
        text.content = candidate;
        changed = true;
      }
      if (changed) {
        let target = "log";
        try {
          save();
          target = "file";
          writeText(file, text);
        } catch (err) {
          for (const r of results.slice(mark)) if (r.status === "applied") Object.assign(r, { status: "failed", detail: `writing the ${target} failed: ${err.message}` });
          process.exitCode = 2;
          try {
            save();
          } catch (second) {
            throw new Error(`writing ${target === "log" ? flags.log : file} failed: ${err.message}; then the log could not be written: ${second.message}`);
          }
        }
      }
    }
    unwritten = results.length;
  }
}

function revert(flags) {
  if (!flags.log) usage("Usage: node edits.mjs revert --log=applied.json [--only=3,5]");
  let only = null;
  if (flags.only !== undefined) {
    const numbers = flags.only.split(",").map((s) => s.trim());
    if (!numbers.every((s) => /^\d+$/.test(s))) usage(`--only=${flags.only}: give the numbers of the edits, as in --only=3,5`);
    only = new Set(numbers.map(Number));
  }
  // the log first: it names the files
  lock([fileKey(flags.log)]);
  const log = JSON.parse(readFileSync(flags.log, "utf8"));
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
  const unreached = (list, why) => {
    for (const e of list) console.log(`#${e.n} not reverted: ${why}`);
    process.exitCode = 2;
  };
  const byFile = new Map();
  for (const e of chosen) {
    if (!isFull(e.file)) unreached([e], `the log names its file as ${e.file}, not a full path; write the full path into the log and revert again`);
    else byFile.set(fileKey(e.file), [...(byFile.get(fileKey(e.file)) || []), e]);
  }
  if (byFile.size) lock([...byFile.keys()]);
  for (const [file, list] of byFile) {
    let text;
    try {
      text = readText(file);
    } catch (err) {
      unreached(list, `${file} cannot be read: ${err.message}`);
      continue;
    }
    if (!text.utf8) {
      for (const e of list) console.log(`#${e.n} not reverted: ${file} is not UTF-8 now`);
      continue;
    }
    const left = log.edits.filter((e) => applied(e) && !e.reverted && isFull(e.file) && fileKey(e.file) === file);
    const { text: content, states, records } = revertEdits(text.content, left, list, text.eol);
    try {
      if (content !== text.content) writeText(file, { ...text, content });
    } catch (err) {
      unreached(list, `${file} cannot be written: ${err.message}`);
      continue;
    }
    for (const [e, record] of records) Object.assign(e, record);
    for (const [e, state] of [...states].reverse()) {
      if (state === "reverted" || state === "back") {
        e.reverted = true;
        delete e.revertNote;
        console.log(`#${e.n} ${state === "back" ? "already back: the file does not hold this edit any more" : state}`);
      } else {
        e.revertNote = state;
        console.log(`#${e.n} not reverted: ${state} in ${file}`);
      }
    }
    // after each file, so a run cut short leaves a log that names what is reverted
    writeWhole(flags.log, JSON.stringify(log, null, 2));
  }
  writeWhole(flags.log, JSON.stringify(log, null, 2));
}

try {
  const { positional, flags } = parseArgs(process.argv.slice(2), ["edits", "log", "only"]);
  if (positional.length > 1) usage(`unknown argument ${positional[1]}`);
  if (positional[0] === "apply") apply(flags);
  else if (positional[0] === "revert") revert(flags);
  else usage("Usage: node edits.mjs apply --edits=edits.json --log=applied.json | revert --log=applied.json [--only=3,5]");
} catch (err) {
  // not process.exit, which could cut off the statuses just printed
  console.error(`edits.mjs: ${err.message}`);
  process.exitCode = 2;
}
