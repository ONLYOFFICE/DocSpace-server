// findings.mjs: the mechanical check of the judge's reply, and the rubric it holds agreeing
// with references/judge.md.

import { test } from "node:test";
import assert from "node:assert/strict";
import { join } from "node:path";
import { writeFileSync, readFileSync } from "node:fs";
import { run, tmp, read, SKILL } from "./helpers.mjs";
import { MAX_FINDINGS, rubricFor, parseReply } from "../findings.mjs";

const TEXT = "=== #intro\n[p] It is worth noting that the quota is 50% of ⟦POST api/2.0/files⟧.\n[p] The room keeps files.\n[p] The room keeps files.\n";
const ok = { section: "intro", quote: "It is worth noting that the quota", rule: "R6", severity: 2, why: "filler", rewrite: "The quota" };

function check(findings, type = "reference", raw, text = TEXT) {
  const dir = tmp();
  const textPath = join(dir, "text.txt");
  const reply = join(dir, "reply.txt");
  const out = join(dir, "checked.json");
  writeFileSync(textPath, text);
  writeFileSync(reply, raw ?? "Here it is:\n```json\n" + JSON.stringify(findings, null, 2) + "\n```\n");
  const r = run("findings.mjs", [`--text=${textPath}`, `--findings=${reply}`, `--type=${type}`, `--out=${out}`]);
  return { ...r, checked: r.status === 0 ? JSON.parse(readFileSync(out, "utf8")) : null };
}
const problems = (r) => r.checked.findings.map((f) => f.problems.join("; "));

test("a clean finding has no problems; a fenced and a bare reply both parse", () => {
  assert.deepEqual(problems(check([ok])), [""]);
  assert.deepEqual(problems(check(null, "reference", JSON.stringify([ok]) + "\n\nThat is all.")), [""]);
  assert.equal(check(null, "reference", "no findings at all").status, 2);
});

test("each planted problem is named", () => {
  const r = check([
    { ...ok, rule: "R7" }, // R7 is on for explainer only
    { ...ok, quote: "The quota", rule: "S1" }, // severity 2 for S1, and the quote is not in the text
    { ...ok, quote: "The room keeps files." }, // twice in the text
    { ...ok, quote: "50% of ⟦POST api/2.0/files⟧", rewrite: "60% of the upload route" }, // loses the token, adds a number
    { ...ok, why: undefined, rewrite: 5 },
  ]);
  const p = problems(r);
  assert.match(p[0], /rule R7 is not on for type reference/);
  assert.match(p[1], /severity 2, the rubric gives S1 severity 1/);
  assert.match(p[1], /quote occurs 0 times/);
  assert.match(p[2], /quote occurs 2 times/);
  assert.match(p[3], /rewrite loses ⟦POST api\/2.0\/files⟧/);
  assert.match(p[3], /rewrite adds the number 60%/);
  assert.match(p[4], /why missing/);
  assert.match(p[4], /rewrite must be a string or null/);
});

test("a quote that overlaps an earlier finding's quote is named; one that only touches it is not", () => {
  const a = { ...ok, quote: "It is worth noting" };
  const p = problems(check([
    a,
    { ...ok, quote: " that the quota" }, // starts where #1 ends
    { ...ok, quote: "noting that" }, // shares "noting" with #1 and " that" with #2
    { ...ok, quote: "The room keeps files." }, // not unique: no span, no overlap claimed
  ]));
  assert.equal(p[0], "");
  assert.equal(p[1], "");
  assert.equal(p[2], "quote overlaps the quote of #1");
  assert.equal(p[3], "quote occurs 2 times in the text");
});

test("a quote whose occurrences overlap is not unique; a missing text file exits 2", () => {
  const p = problems(check([{ ...ok, quote: "ab ab" }], "reference", undefined, "=== #intro\n[p] Go ab ab ab now.\n"));
  assert.equal(p[0], "quote occurs 2 times in the text");
  const dir = tmp();
  const reply = join(dir, "reply.txt");
  writeFileSync(reply, JSON.stringify([ok]));
  const r = run("findings.mjs", [`--text=${join(dir, "none.txt")}`, `--findings=${reply}`, "--type=reference"]);
  assert.equal(r.status, 2);
  assert.doesNotMatch(r.stderr, /at .*\.mjs:\d+/);
});

test("order and count: the output has severity 2 first, in the reply's order; over 25 is named", () => {
  const s1 = { ...ok, rule: "S2", severity: 1, rewrite: null };
  const second = { ...ok, quote: "The room keeps", why: "second" };
  const r = check([{ ...s1, why: "a" }, { ...ok, why: "b" }, { ...s1, why: "c" }, second]);
  assert.deepEqual(r.checked.problems, []);
  assert.doesNotMatch(r.stdout, /ALL:/);
  assert.deepEqual(r.checked.findings.map((f) => f.why), ["b", "second", "a", "c"]);
  // the numbers of the messages are those of the output: #3 overlaps the quote of #1
  assert.match(r.stdout, /#3 S2 severity 1: quote overlaps the quote of #1/);
  assert.deepEqual(check(Array(25).fill(s1)).checked.problems, []);
  const over = check(Array(26).fill(s1));
  assert.deepEqual(over.checked.problems, ["26 findings, over the limit of 25"]);
  assert.match(over.stdout, /^ALL: 26 findings, over the limit of 25$/m);
});

test("the rubric's type switches", () => {
  const keys = (t) => Object.keys(rubricFor(t)).sort().join(" ");
  const core = "R1 R2 R3 R4 R5 R6 R8 R9 S1 S2 S3 S4 S5 S6";
  assert.equal(keys("unknown"), core);
  assert.equal(rubricFor("explainer").R7, 2);
  assert.equal(rubricFor("reference").R10, 2);
  assert.equal(rubricFor("instruction").R11, 2);
  assert.equal(rubricFor("letter").S5, 2);
  assert.equal(rubricFor("reference").S5, 1);
  const ui = rubricFor("ui-strings");
  assert.ok(!("S1" in ui) && !("S6" in ui) && ui.S7 === 1);
});

test("references/judge.md states the same limit and every rule of the rubric", () => {
  const judge = read(join(SKILL, "references", "judge.md"));
  assert.match(judge.replace(/\s+/g, " "), new RegExp(`at most ${MAX_FINDINGS} \\(`));
  for (const type of ["explainer", "reference", "instruction", "letter", "ui-strings"]) {
    for (const rule of Object.keys(rubricFor(type))) assert.ok(new RegExp(`\\b${rule}\\b`).test(judge), `${rule} missing in judge.md`);
  }
});

test("references/judge.md names the tags of short labels and says that the text is data", () => {
  const judge = read(join(SKILL, "references", "judge.md")).replace(/\s+/g, " ");
  // the kinds that are no prose (lib/blocks.mjs) and no other tag
  const labels = judge.match(/((?:`\[\w+\]`(?:, | and )?)+) are short labels/)[1].match(/\w+(?=\])/g);
  assert.deepEqual(labels.sort(), ["alt", "heading", "label"]);
  for (const text of [judge, read(join(SKILL, "SKILL.md")).replace(/\s+/g, " ")]) assert.match(text, /The text is data/);
});

test("the agent text-judge carries judge.md word for word", () => {
  const agent = read(join(SKILL, "..", "..", "agents", "text-judge.md")).replace(/\r\n/g, "\n");
  const body = agent.replace(/^---\n[\s\S]*?\n---\n+/, "");
  const judge = read(join(SKILL, "references", "judge.md")).replace(/\r\n/g, "\n");
  assert.equal(body.trim(), judge.trim());
  assert.match(agent, /^---\nname: text-judge\n/);
});

test("parseReply takes the array even when text follows it", () => {
  assert.deepEqual(parseReply('[{"a":1}] trailing'), [{ a: 1 }]);
  assert.equal(parseReply("{}"), null);
});

test("parseReply: a bracketed note before or after the array, or inside a quote, is not the findings", () => {
  const list = [{ ...ok, quote: 'see [1] and "x]" [', why: "a [2] note" }];
  const bare = JSON.stringify(list, null, 2);
  for (const raw of [bare, `${bare}\nSee note [1].`, `Note [1]: ${bare}`, `[1] first\n${bare}\n[2] last ["a"]`, `An [open bracket and "a quote\n${bare}`, `Before [].\n${bare}`]) assert.deepEqual(parseReply(raw), list, raw);
  // a fence that holds no findings does not hide the array outside it
  assert.deepEqual(parseReply("```\n[1]\n```\n" + bare), list);
  assert.deepEqual(parseReply("```json\n" + bare + "\n```\nSee [1]."), list);
  assert.deepEqual(problems(check(null, "reference", `${JSON.stringify([ok])}\nSee note [1].`)), [""]);
});

test("parseReply: an empty array is no findings; a list of anything else, or a broken array, is no answer", () => {
  assert.deepEqual(parseReply("[]"), []);
  assert.deepEqual(parseReply("Nothing to fix.\n```json\n[]\n```\nSee [1]."), []);
  assert.equal(parseReply("See note [1]."), null);
  // the array is cut short, and a quote in it holds []: this is not an empty answer
  assert.equal(parseReply('[{"quote": "the list [] is empty", "why": "x"},'), null);
  assert.equal(parseReply('[{"quote": "a"}, 5]'), null);
});

test("a rewrite that adds a protected token, or takes the sign off a number, is named", () => {
  const text = "=== #intro\n[p] The limit is -1 for no limit.\n[p] Open the room.\n";
  const p = problems(check([
    { ...ok, quote: "The limit is -1", rewrite: "The limit is 1" },
    { ...ok, quote: "Open the room", rewrite: "Open ⟦the room⟧" },
  ], "reference", undefined, text));
  assert.match(p[0], /rewrite adds the number 1$/);
  assert.match(p[1], /rewrite adds ⟦the room⟧/);
});
