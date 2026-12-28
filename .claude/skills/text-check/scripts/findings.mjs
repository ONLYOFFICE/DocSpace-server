#!/usr/bin/env node
/**
 * The mechanical half of the author's check of the judge's answer. It does not judge
 * meaning or facts — that stays with the author; it catches what a script can:
 *
 *   - the reply holds one JSON array of findings, at most MAX_FINDINGS (an "ALL:" line otherwise);
 *   - every finding has section, quote, rule, severity, why, rewrite;
 *   - the rule is on for the text type, and its severity is the rubric's;
 *   - the quote occurs exactly once in the text the judge read, and overlaps no earlier finding's
 *     quote (two edits of one passage: the second would not find its text after the first);
 *   - a rewrite keeps every ⟦ ⟧ token of the quote, adds none, and adds no number.
 *
 * Usage:
 *   node findings.mjs --text=text.txt --findings=reply.txt --type=<type> [--out=checked.json]
 *
 * The reply may be the judge's raw answer (a fenced json block) or bare JSON, with text around it.
 * The findings are put in order, severity 2 first and otherwise as in the reply; the numbers in the output
 * are those of that order. --out writes the findings with a `problems` list each, and in `problems` of its
 * own the "ALL:" line. Exit code: 0, or 2 on a usage error, a reply with no array of findings or a run
 * that fails (a missing file).
 */

import { readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { parseArgs, usage } from "./lib/args.mjs";
import { NUMBER } from "./lib/blocks.mjs";
import { TYPES } from "./lib/detect.mjs";

// The judge's limit of findings per call; references/judge.md states the same number.
export const MAX_FINDINGS = 25;

// The rubric of references/judge.md: the core for every type, then each type's switches.
const CORE = { R1: 2, R2: 2, R3: 2, R4: 2, R5: 2, R6: 2, R8: 2, R9: 2, S1: 1, S2: 1, S3: 1, S4: 1, S5: 1, S6: 1 };
const SWITCHES = {
  explainer: { add: { R7: 2 } },
  reference: { add: { R10: 2 } },
  instruction: { add: { R11: 2 } },
  letter: { add: { S5: 2 } },
  "ui-strings": { remove: ["S1", "S6"], add: { S7: 1 } },
};

export function rubricFor(type) {
  const rules = { ...CORE };
  const sw = SWITCHES[type] || {};
  for (const r of sw.remove || []) delete rules[r];
  Object.assign(rules, sw.add || {});
  return rules;
}

const TOKEN = /⟦[^⟦⟧]*⟧/g;
const bag = (list) => list.reduce((m, x) => m.set(x, (m.get(x) || 0) + 1), new Map());
// Occurrences of needle in hay, overlapping ones included.
const count = (hay, needle) => {
  let n = 0;
  for (let i = hay.indexOf(needle); i >= 0 && needle; i = hay.indexOf(needle, i + 1)) n++;
  return n;
};

// The text from the bracket at `start` to the one that closes it, brackets in JSON strings not counted,
// or null when nothing closes it.
function bracketed(s, start) {
  let depth = 0;
  for (let i = start, inString = false; i < s.length; i++) {
    const c = s[i];
    if (inString) {
      if (c === "\\") i++;
      else if (c === '"') inString = false;
    } else if (c === '"') inString = true;
    else if (c === "[") depth++;
    else if (c === "]" && --depth === 0) return s.slice(start, i + 1);
  }
  return null;
}

// The first array of objects in the text: a note such as [1] around the answer is an array too, but
// not of findings. An empty array is an answer only where there is no object at all; next to one it can
// be a piece of a broken answer.
function findingsIn(s) {
  let empty = null;
  for (const m of s.matchAll(/\[/g)) {
    let v;
    try {
      v = JSON.parse(bracketed(s, m.index));
    } catch {
      continue;
    }
    if (!Array.isArray(v)) continue;
    if (!v.length) empty = v;
    else if (v.every((f) => f && typeof f === "object" && !Array.isArray(f))) return v;
  }
  return s.includes("{") ? null : empty;
}

export function parseReply(raw) {
  const fenced = raw.match(/```(?:json)?\s*\n([\s\S]*?)\n```/);
  return (fenced && findingsIn(fenced[1])) ?? findingsIn(raw);
}

function main() {
  const { flags } = parseArgs(process.argv.slice(2), ["text", "findings", "type", "out"]);
  if (!flags.text || !flags.findings || !flags.type) usage("Usage: node findings.mjs --text=text.txt --findings=reply.txt --type=<type> [--out=checked.json]");
  if (!TYPES.includes(flags.type)) usage(`--type is one of ${TYPES.join(", ")}`);
  const text = readFileSync(flags.text, "utf8");
  const reply = parseReply(readFileSync(flags.findings, "utf8"));
  if (!reply) usage(`${flags.findings} holds no JSON array`);
  const findings = [...reply].sort((a, b) => (b.severity === 2) - (a.severity === 2));
  const rubric = rubricFor(flags.type);

  const general = [];
  if (findings.length > MAX_FINDINGS) general.push(`${findings.length} findings, over the limit of ${MAX_FINDINGS}`);

  const spans = [];
  findings.forEach((f, i) => {
    const p = [];
    for (const k of ["section", "quote", "rule", "why"]) if (typeof f[k] !== "string" || (k !== "section" && !f[k])) p.push(`${k} missing or not a string`);
    if (!("rewrite" in f) || (f.rewrite !== null && typeof f.rewrite !== "string")) p.push("rewrite must be a string or null");
    if (!(f.rule in rubric)) p.push(`rule ${f.rule} is not on for type ${flags.type}`);
    else if (f.severity !== rubric[f.rule]) p.push(`severity ${f.severity}, the rubric gives ${f.rule} severity ${rubric[f.rule]}`);
    if (typeof f.quote === "string" && f.quote) {
      const n = count(text, f.quote);
      if (n !== 1) p.push(`quote occurs ${n} times in the text`);
      else {
        const start = text.indexOf(f.quote);
        const end = start + f.quote.length;
        const hit = spans.find((s) => start < s.end && s.start < end);
        if (hit) p.push(`quote overlaps the quote of #${hit.n}`);
        spans.push({ n: i + 1, start, end });
      }
    }
    if (typeof f.rewrite === "string" && typeof f.quote === "string") {
      const qt = bag(f.quote.match(TOKEN) || []);
      const rt = bag(f.rewrite.match(TOKEN) || []);
      for (const [t, n] of qt) if ((rt.get(t) || 0) < n) p.push(`rewrite loses ${t}`);
      for (const [t, n] of rt) if ((qt.get(t) || 0) < n) p.push(`rewrite adds ${t}`);
      const qn = bag(f.quote.replace(TOKEN, " ").match(NUMBER) || []);
      const rn = bag(f.rewrite.replace(TOKEN, " ").match(NUMBER) || []);
      for (const [t, n] of rn) if ((qn.get(t) || 0) < n) p.push(`rewrite adds the number ${t}`);
    }
    f.problems = p;
  });

  for (const g of general) console.log(`ALL: ${g}`);
  findings.forEach((f, i) => console.log(`#${i + 1} ${f.rule} severity ${f.severity}: ${f.problems.length ? f.problems.join("; ") : "ok"}`));
  const bad = findings.filter((f) => f.problems.length).length;
  console.log(`${findings.length} finding(s), ${bad} with problems`);
  if (flags.out) writeFileSync(flags.out, JSON.stringify({ problems: general, findings }, null, 2));
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    main();
  } catch (err) {
    usage(`findings.mjs: ${err.message}`);
  }
}
