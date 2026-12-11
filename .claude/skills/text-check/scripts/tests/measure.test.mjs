// The numbers, the language and type, the judge parts, the bands, --baseline and --protect.

import { test } from "node:test";
import assert from "node:assert/strict";
import { join } from "node:path";
import { writeFileSync } from "node:fs";
import { fixture, read, run, tmp } from "./helpers.mjs";
import { fromSource } from "../lib/load.mjs";
import { measure } from "../lib/metrics.mjs";
import { detectType } from "../lib/detect.mjs";
import { looksLikeStrings } from "../adapters/plain.mjs";
import { splitParts, overBands } from "../measure.mjs";

const metricsOf = (text, lang = "en") => measure(fromSource(text, "plain").blocks, lang).metrics;

test("metrics: a text with a known answer", () => {
  // 3 sentences of 4, 2 and 6 words; two words over six letters ("service", "checking")
  const m = metricsOf("The room has files. It works. The service is checking every upload.");
  assert.equal(m.sentences, 3);
  assert.equal(m.proseWords, 12);
  assert.equal(m.sentenceMean, 4);
  assert.equal(m.sentenceCV, 0.41); // sd of 4, 2, 6 is 1.63; 1.63 / 4
  assert.equal(m.lix, Math.round(4 + (100 * 2) / 12));
});

test("metrics: repeated 3-grams and sentence openers need three occurrences", () => {
  // "shared folders hold" and the opener "shared" occur twice: under the threshold, not listed
  const text = "Every room keeps files. Every room keeps links. Every room keeps tags. Rooms differ. Shared folders hold drafts. Shared folders hold notes.";
  const r = measure(fromSource(text, "plain").blocks, "en");
  assert.deepEqual(r.repeats, [["every room keeps", 3]]);
  assert.deepEqual(r.topOpeners, [["every", 3]]);
});

test("segmentation: abbreviations do not end a sentence (ICU)", () => {
  assert.equal(metricsOf("Use a filter, e.g. the type. Then save.").sentences, 2);
});

test("language: --lang, then <html lang>, otherwise und and a request to name it; never guessed", () => {
  const second = (args) => run("measure.mjs", [...args, "--type=reference", "--no-tools"]).stdout.split("\n").slice(1, 3);
  const [plain, hint] = second([fixture("sample.md")]);
  assert.match(plain, /language: und \(not given\)/);
  assert.match(hint, /Language not given: .*--lang=/);
  assert.match(second([fixture("sample.md"), "--lang=en"])[0], /language: en \(given\)/);
  const page = join(tmp(), "page.html");
  writeFileSync(page, '<html lang="de"><body><p>Every room has a quota.</p></body></html>');
  const [html, next] = second([page]);
  assert.match(html, /language: de \(<html lang>\)/);
  assert.doesNotMatch(next, /Language not given/);
});

test("type: by path, then by content", () => {
  const t = (file, format, source = "x", adapted = {}) => detectType(file, format, source, adapted).type;
  assert.equal(t("repo/.claude/skills/a/SKILL.md", "markdown"), "instruction");
  assert.equal(t("repo\\.claude\\rules\\tests.md", "markdown"), "instruction");
  assert.equal(t("repo/README.md", "markdown"), "instruction");
  assert.equal(t("repo/openspec/specs/files/spec.md", "markdown"), "reference");
  assert.equal(t("repo/A.cs", "csharp"), "reference");
  assert.equal(t("repo/doc.json", "openapi"), "reference");
  assert.equal(t("page.html", "html", "", { template: true }), "explainer");
  assert.equal(t("page.html", "html", "", { template: false }), "unknown");
  assert.equal(t("repo/notify/patterns/welcome.html", "html"), "letter");
  assert.equal(t("list.txt", "plain", read(fixture("strings.txt"))), "ui-strings");
  assert.equal(t("notes.md", "markdown"), "unknown");
});

test("ui strings: lines of at most 8 words, at least 3 of them", () => {
  const line = (n) => Array.from({ length: n }, () => "word").join(" ");
  assert.equal(looksLikeStrings(Array(3).fill(line(8))), true);
  assert.equal(looksLikeStrings(Array(3).fill(line(9))), false);
  assert.equal(looksLikeStrings(Array(2).fill(line(1))), false);
  assert.equal(looksLikeStrings(["Save.", "Cancel.", "Open"]), false);
});

test("bands: a ⚠ only past FRE 50, FKGL 12, Fog 12 and LIX 50", () => {
  assert.deepEqual([...overBands({ lix: 50, fkgl: 12, fre: 50, fog: 12 })], []);
  assert.deepEqual([...overBands({ lix: 51, fkgl: 12.1, fre: 49.9, fog: 12.1 })].sort(), ["fkgl", "fog", "fre", "lix"]);
});

test("parts: the whole text up to 2500 words, parts on top-level sections above it", () => {
  const section = (name, words) => `## ${name}

${Array.from({ length: words - 1 }, () => "word").join(" ")} end.

`;
  // each section: its heading (one word) and 1249 prose words; 2500 words in all
  const exact = fromSource(section("a", 1249) + section("b", 1249), "markdown");
  assert.equal(splitParts(exact.blocks, "en").length, 1);
  const over = fromSource(section("a", 1249) + section("b", 1250), "markdown");
  const parts = splitParts(over.blocks, "en");
  assert.equal(parts.length, 2);
  assert.equal(parts[1].blocks[0].text, "b");
});

test("--baseline prints before → after, --protect fails only on a changed token", () => {
  const dir = tmp();
  const file = join(dir, "doc.md");
  writeFileSync(file, "The quota is 50% of the tariff. Use `quota` here.\n");
  const snap = join(dir, "before.json");
  assert.equal(run("measure.mjs", [file, "--no-tools", `--json=${snap}`]).status, 0);
  writeFileSync(file, "By default, the quota is 50% of the tariff, and long. Use `quota` here.\n");
  let r = run("measure.mjs", [file, "--no-tools", `--baseline=${snap}`, `--protect=${snap}`]);
  assert.equal(r.status, 0, r.stdout);
  assert.match(r.stdout, /proseWords: 10 → 14/);
  assert.match(r.stdout, /Protected tokens: unchanged/);
  writeFileSync(file, "The quota is 40% of the tariff. Use `quotas` here.\n");
  r = run("measure.mjs", [file, "--no-tools", `--protect=${snap}`]);
  assert.equal(r.status, 1);
  assert.match(r.stdout, /lost # 50%/);
  assert.match(r.stdout, /added UI quotas/);
});

test("a missing file, a language tag that is not BCP 47 and a bad character reference", () => {
  const dir = tmp();
  let r = run("measure.mjs", [join(dir, "none.md"), "--no-tools"]);
  assert.equal(r.status, 2);
  assert.doesNotMatch(r.stderr, /at .*\.mjs:\d+/, "a message, not a stack trace");
  const md = join(dir, "doc.md");
  writeFileSync(md, "The room keeps files.\n");
  r = run("measure.mjs", [md, "--no-tools", "--lang=en_US"]);
  assert.equal(r.status, 2);
  assert.match(r.stderr, /en_US \(given\) is not a BCP 47 tag/);
  const html = join(dir, "page.html");
  writeFileSync(html, '<html lang="en_US"><body><p>The room keeps files.</p></body></html>');
  r = run("measure.mjs", [html, "--no-tools"]);
  assert.equal(r.status, 2);
  assert.match(r.stderr, /en_US \(<html lang>\)/);
  writeFileSync(md, "A code point &#1114112; past the last one.\n");
  r = run("measure.mjs", [md, "--no-tools", "--lang=en", "--type=reference", `--text=${join(dir, "t.txt")}`]);
  assert.equal(r.status, 0, r.stderr);
  assert.match(read(join(dir, "t.txt")), /&#1114112;/);
});

test("a format the skill does not read is a usage error (exit 2)", () => {
  const dir = tmp();
  const file = join(dir, "strings.resx");
  writeFileSync(file, "<root/>");
  assert.equal(run("measure.mjs", [file, "--no-tools"]).status, 2);
});
