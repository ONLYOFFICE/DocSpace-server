#!/usr/bin/env node
/**
 * Measures one text: extracts its blocks, counts the language-neutral numbers of the onboard skill's
 * naturalness.mjs, runs the outside tools it finds (Vale and textstat for English, vacuum for an
 * OpenAPI document), and writes the plain text the judge reads. It measures; it never decides.
 *
 * Usage:
 *   node measure.mjs <file> [--format=markdown|plain|html|csharp|openapi] [--lang=xx]
 *        [--type=explainer|reference|instruction|letter|ui-strings]
 *        [--text=out.txt] [--map=out.json] [--json=out.json] [--parts=dir]
 *        [--baseline=prev.json] [--protect=before.json|before-file] [--work=dir] [--no-tools]
 *
 *   --text      plain text for the judge: one block per line, tagged with its kind, ⟦ ⟧ around
 *               tokens that are not prose; for HTML byte for byte what naturalness.mjs --text writes
 *   --map       the blocks with their source lines, to find where a quote sits in the file
 *   --json      a snapshot: the numbers, the structure issues, the tool results and the protected
 *               tokens, for --baseline and --protect later
 *   --parts     when the text is over JUDGE_PART_WORDS, writes part-1.txt, part-2.txt … there, split
 *               on top-level sections (operations of an OpenAPI document, members of a C# file)
 *   --baseline  a previous --json of the same file: prints before → after
 *   --protect   a previous --json (or the file as it was): exit 1 when a protected token (a ⟦ ⟧
 *               token, a hidden link address, a number) was lost or added
 *   --work      a folder for the tools' temporary files (default: a new folder in the system temp)
 *   --no-tools  numbers only, no Vale, textstat or vacuum
 *
 * Exit code: 0, or 1 when --protect found a change, or 2 on a usage error or when the run fails (a
 * missing file, a language tag that is not BCP 47).
 */

import { readFileSync, writeFileSync, mkdirSync, mkdtempSync } from "node:fs";
import { basename, join, resolve } from "node:path";
import { tmpdir } from "node:os";
import { fileURLToPath } from "node:url";
import { parseArgs, usage } from "./lib/args.mjs";
import { plainText, blockMap, tokenDiff } from "./lib/blocks.mjs";
import { load } from "./lib/load.mjs";
import { measure, wordCount } from "./lib/metrics.mjs";
import { detectType, TYPES } from "./lib/detect.mjs";
import { FORMATS, REPORT_ONLY } from "./adapters/index.mjs";
import { runVale, runTextstat, runVacuum } from "./tools.mjs";

// The judge gets the whole text up to this many words, and parts split on top-level sections above
// it. A judgement call, not a value measured on real texts.
export const JUDGE_PART_WORDS = 2500;

// The bands of the formulas' own scales that earn a ⚠: Flesch reading ease below 50
// ("difficult"), Flesch-Kincaid grade and Gunning fog above 12 (past school level), LIX above 50
// ("difficult"). The onboard heuristics (ONBOARD_UNIFORM_CV, the top opener share) are printed as
// numbers, no ⚠.
export const BANDS = { fre: 50, fkgl: 12, fog: 12, lix: 50 };
export const ONBOARD_UNIFORM_CV = 0.35;

// Which numbers earn a ⚠: the keys of BANDS whose value is past its band.
export function overBands({ lix, fkgl, fre, fog }) {
  const over = new Set();
  if (lix > BANDS.lix) over.add("lix");
  if (fkgl > BANDS.fkgl) over.add("fkgl");
  if (fre < BANDS.fre) over.add("fre");
  if (fog > BANDS.fog) over.add("fog");
  return over;
}

// How many Vale alerts and vacuum findings the report lists; the --json snapshot keeps them all.
export const LIST_LIMIT = 40;

function toolText(b) {
  return b.parts
    .map((p) => (typeof p === "string" ? p : p.hidden ? "" : "Code"))
    .join("")
    .replace(/\s+/g, " ")
    .trim();
}

export function splitParts(blocks, lang) {
  const units = [];
  for (const b of blocks) {
    const words = wordCount(b.text, lang);
    const last = units[units.length - 1];
    if (last && last.top === (b.top ?? "")) {
      last.blocks.push(b);
      last.words += words;
    } else units.push({ top: b.top ?? "", blocks: [b], words });
  }
  const parts = [];
  let cur = null;
  const pushBlocks = (list, words) => {
    if (!cur || cur.words + words > JUDGE_PART_WORDS) {
      cur = { blocks: [], words: 0 };
      parts.push(cur);
    }
    cur.blocks.push(...list);
    cur.words += words;
  };
  for (const u of units) {
    if (u.words <= JUDGE_PART_WORDS) pushBlocks(u.blocks, u.words);
    else for (const b of u.blocks) pushBlocks([b], wordCount(b.text, lang));
  }
  return parts;
}

function main() {
  const { positional, flags } = parseArgs(
    process.argv.slice(2),
    ["format", "lang", "type", "text", "map", "json", "parts", "baseline", "protect", "work"],
    ["no-tools"],
  );
  const file = positional[0];
  if (!file) usage("Usage: node measure.mjs <file> [--format=…] [--lang=xx] [--type=…] [--text=f] [--map=f] [--json=f] [--parts=dir] [--baseline=f] [--protect=f] [--work=dir] [--no-tools]");
  if (flags.format && !FORMATS.includes(flags.format)) usage(`--format is one of ${FORMATS.join(", ")}`);
  if (flags.type && !TYPES.includes(flags.type)) usage(`--type is one of ${TYPES.join(", ")}`);

  const { source, format, adapted, blocks, tokens: now } = load(file, flags.format);
  if (!format) usage(`cannot tell the format of ${file}: pass --format=${FORMATS.join("|")}`);

  // as in the onboard skill's naturalness.mjs: --lang, then <html lang>, otherwise "und"; never guessed
  const langSource = flags.lang ? "given" : adapted.declaredLang ? "<html lang>" : "not given";
  const lang = flags.lang || adapted.declaredLang || "und";
  try {
    Intl.getCanonicalLocales(lang);
  } catch {
    usage(`the language ${lang} (${langSource}) is not a BCP 47 tag, such as en or en-US: rerun with --lang=<tag>`);
  }
  const typed = flags.type ? { type: flags.type, reason: "given" } : detectType(file, format, source, adapted);
  const m = measure(blocks, lang, { template: format === "html" && adapted.template, inlineStyles: format === "html" ? adapted.inlineStyles : 0 });
  const { metrics, structure } = m;
  const short = lang.split("-")[0].toLowerCase();

  // tools
  const tools = {};
  if (!flags["no-tools"]) {
    const work = flags.work || mkdtempSync(join(tmpdir(), "text-check-"));
    mkdirSync(work, { recursive: true });
    // each block ends a sentence, as in the own segmentation: list items and cells without a full stop
    // would otherwise run together into one sentence for textstat
    const prose = blocks
      .filter((b) => b.kind === "prose")
      .map(toolText)
      .filter(Boolean)
      .map((t) => (/[.!?…:;]["'”»)\]]*$/.test(t) ? t : `${t}.`))
      .join("\n");
    tools.textstat = prose ? runTextstat(prose, short) : { status: "skipped", note: "no prose" };
    tools.vale = runVale(blocks, short, work);
    if (format === "openapi") tools.vacuum = runVacuum(file, work);
  }

  // report
  const out = [];
  const warn = (cond) => (cond ? " ⚠" : "");
  out.push(`Text check — ${basename(file)}`);
  out.push(`Format: ${format} · language: ${lang} (${langSource}) · type: ${typed.type} (${typed.reason})`);
  if (langSource === "not given") out.push("  Language not given: name the language of the text and rerun with --lang= (Vale and textstat run only for en)");
  if (typed.type === "unknown") out.push(`  Type unknown: ask the user which of ${TYPES.join(", ")} it is, then rerun with --type=`);
  if (REPORT_ONLY.has(format)) out.push("  Report only: this document is generated; edits go to its source (the C# doc comments)");
  out.push(`Prose ${metrics.proseWords} words in ${metrics.sentences} sentences · labels ${metrics.labelWords} words · prose share ${metrics.proseShare}`);
  out.push(`Rhythm: sentence length mean ${metrics.sentenceMean}, CV ${metrics.sentenceCV} · block length CV ${metrics.blockCV} (the onboard heuristic reads below ${ONBOARD_UNIFORM_CV} as uniform; compare versions, no verdict)`);
  out.push(`Density: LIX ${metrics.lix}${warn(overBands(metrics).has("lix"))} (difficult above ${BANDS.lix}) · MTLD ${metrics.mtld} (compare with earlier versions of the same text, not across languages)`);
  out.push(`Per 100 words: dash ${metrics.dashPer100} · colon ${metrics.colonPer100}`);
  if (m.topOpeners.length) out.push(`Sentence openers: ${m.topOpeners.map(([w, n]) => `${w} ×${n}`).join(", ")} (top share ${metrics.topOpenerShare} of ${m.sentenceCount} sentences)`);
  if (m.repeats.length) out.push(`Repeated 3-grams: ${m.repeats.map(([g, n]) => `"${g}" ×${n}`).join(", ")}`);

  const missing = [];
  const toolLine = (name, r, body) => {
    if (!r) return;
    if (r.status === "missing") missing.push(name);
    if (r.status === "ok") out.push(`${name}: ${body()}`);
    else out.push(`${name}: ${r.status.toUpperCase()} — ${r.note}`);
  };
  toolLine("textstat", tools.textstat, () => {
    const n = tools.textstat.numbers;
    return `FKGL ${n.fkgl}${warn(overBands(n).has("fkgl"))} · FRE ${n.fre}${warn(overBands(n).has("fre"))} · Fog ${n.fog}${warn(overBands(n).has("fog"))}${["fkgl", "fre", "fog"].some((k) => overBands(n).has(k)) ? ` (⚠: FKGL or Fog above ${BANDS.fkgl}, FRE below ${BANDS.fre})` : ""}`;
  });
  toolLine("Vale", tools.vale, () => {
    const a = tools.vale.alerts;
    const lines = [`${a.length} alert(s), ${tools.vale.note}`];
    for (const x of a.slice(0, LIST_LIMIT)) lines.push(`  ${x.severity} ${x.check}${x.line ? ` [line ${x.line}]` : ""} #${x.section || adapted.emptySection}: ${x.message} ("${x.match}")`);
    if (a.length > LIST_LIMIT) lines.push(`  … and ${a.length - LIST_LIMIT} more (all of them in --json)`);
    return lines.join("\n");
  });
  toolLine("vacuum", tools.vacuum, () => {
    const f = tools.vacuum.findings;
    const byCode = new Map();
    f.forEach((x) => byCode.set(x.code, (byCode.get(x.code) || 0) + 1));
    const lines = [`${f.length} finding(s) about descriptions: ${[...byCode].map(([c, n]) => `${c} ×${n}`).join(", ") || "none"}`];
    for (const x of f.slice(0, LIST_LIMIT)) lines.push(`  ${x.code}${x.line ? ` [line ${x.line}]` : ""} ${x.path}: ${x.message}`);
    if (f.length > LIST_LIMIT) lines.push(`  … and ${f.length - LIST_LIMIT} more (all of them in --json)`);
    return lines.join("\n");
  });

  out.push("", "Longest sentences:");
  for (const s of m.longest) out.push(`  [${s.words}] ${s.text}`);
  if (structure.length) {
    out.push("", "Structure:");
    for (const s of structure) out.push(`  ${s.rule}${s.n ? ` (${s.n})` : ""}${s.line ? ` [line ${s.line}]` : ""}${s.text ? `: ${s.text.slice(0, 160)}` : ""}`);
  }

  const toolNumbers = {
    fkgl: tools.textstat?.numbers?.fkgl,
    fre: tools.textstat?.numbers?.fre,
    fog: tools.textstat?.numbers?.fog,
    valeAlerts: tools.vale?.status === "ok" ? tools.vale.alerts.length : undefined,
    vacuumFindings: tools.vacuum?.status === "ok" ? tools.vacuum.findings.length : undefined,
  };
  if (flags.baseline) {
    const prev = JSON.parse(readFileSync(flags.baseline, "utf8"));
    out.push("", "Against baseline:");
    for (const k of Object.keys(metrics)) if (typeof metrics[k] === "number" && prev.metrics?.[k] !== undefined && prev.metrics[k] !== metrics[k]) out.push(`  ${k}: ${prev.metrics[k]} → ${metrics[k]}`);
    for (const [k, v] of Object.entries(toolNumbers)) if (v !== undefined && prev.toolNumbers?.[k] !== undefined && prev.toolNumbers[k] !== v) out.push(`  ${k}: ${prev.toolNumbers[k]} → ${v}`);
    if (out[out.length - 1] === "Against baseline:") out.push("  no number moved");
  }

  let failed = false;
  if (flags.protect) {
    let before;
    if (/\.json$/i.test(flags.protect)) {
      const snap = JSON.parse(readFileSync(flags.protect, "utf8"));
      before = snap.tokens;
      if (!before) usage(`${flags.protect} has no tokens: give a --json snapshot of this skill or the file as it was`);
    } else before = load(flags.protect, format).tokens;
    const diff = tokenDiff(before, now);
    out.push("", diff.length ? "Protected tokens CHANGED:" : "Protected tokens: unchanged (⟦ ⟧ tokens, link addresses and numbers)");
    for (const d of diff) out.push(`  ${d}`);
    failed = diff.length > 0;
  }

  // the judge's input
  const parts = splitParts(blocks, lang);
  const total = parts.reduce((s, p) => s + p.words, 0);
  if (parts.length <= 1) out.push("", `Judge: the whole text, ${total} words (parts start above ${JUDGE_PART_WORDS})`);
  else if (flags.parts) {
    mkdirSync(flags.parts, { recursive: true });
    const names = parts.map((p, i) => {
      const name = join(flags.parts, `part-${i + 1}.txt`);
      writeFileSync(name, plainText(p.blocks, adapted.emptySection));
      return `${name} (${p.words} words)`;
    });
    out.push("", `Judge: ${parts.length} parts, one judge call each (${total} words, over ${JUDGE_PART_WORDS}):`, ...names.map((n) => `  ${n}`));
  } else out.push("", `Judge: ${total} words, over ${JUDGE_PART_WORDS} — rerun with --parts=<dir> for ${parts.length} parts`);

  out.push("", `MISSING TOOLS: ${missing.length ? missing.join(", ") : "none"}`);
  console.log(out.join("\n"));

  if (flags.text) writeFileSync(flags.text, plainText(blocks, adapted.emptySection));
  if (flags.map) writeFileSync(flags.map, JSON.stringify(blockMap(blocks, adapted.emptySection), null, 2));
  if (flags.json)
    writeFileSync(
      flags.json,
      JSON.stringify({ file, format, lang, type: typed.type, metrics, structure, toolNumbers, tools, tokens: now }, null, 2),
    );
  process.exit(failed ? 1 : 0);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    main();
  } catch (err) {
    usage(`measure.mjs: ${err.message}`);
  }
}
