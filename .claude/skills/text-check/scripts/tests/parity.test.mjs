// The HTML adapter against the onboard skill's naturalness.mjs: the same plain text, the
// same numbers, the same structure issues and the same --protect result on onboard pages.
//
// fixtures/parity/*.naturalness.* are the outputs of naturalness.mjs of the client repository
// (release/v4.1.0, last change of the scanner and the template in 96270fdf99e), run with --lang=en.
// With NATURALNESS_MJS pointing at a checkout's naturalness.mjs, the test also runs it live.

import { test } from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { writeFileSync, existsSync } from "node:fs";
import { fixture, read, run, tmp } from "./helpers.mjs";

const PAGES = ["onboard-template", "onboard-page"];

function ours(page, dir) {
  const text = join(dir, `${page}.txt`);
  const json = join(dir, `${page}.json`);
  const r = run("measure.mjs", [fixture(`${page}.html`), "--lang=en", "--no-tools", `--text=${text}`, `--json=${json}`]);
  assert.equal(r.status, 0, r.stderr);
  return { text: read(text), json: JSON.parse(read(json)) };
}

for (const page of PAGES) {
  test(`parity with naturalness.mjs: ${page}`, () => {
    const dir = tmp();
    const mine = ours(page, dir);
    const theirs = { text: read(fixture(`parity/${page}.naturalness.txt`)), json: JSON.parse(read(fixture(`parity/${page}.naturalness.json`))) };
    assert.equal(mine.text, theirs.text);
    for (const [k, v] of Object.entries(theirs.json.metrics)) assert.equal(mine.json.metrics[k], v, k);
    assert.deepEqual(mine.json.structure.map((s) => s.rule), theirs.json.structure.map((s) => s.rule));
  });
}

test("parity: the structure rules of the template fire on the onboard page", () => {
  const rules = JSON.parse(read(fixture("parity/onboard-page.naturalness.json"))).structure.map((s) => s.rule);
  for (const r of ["callout over 2 sentences", "caption over 1 sentence", "more than one loose paragraph in a section"]) assert.ok(rules.includes(r), r);
});

test("parity: --protect gives the same verdict as naturalness.mjs", () => {
  const dir = tmp();
  const changed = join(dir, "changed.html");
  writeFileSync(changed, read(fixture("onboard-page.html")).replace("Payments", "Paiments").replace("10.50", "10.75"));
  const r = run("measure.mjs", [changed, "--lang=en", "--no-tools", `--protect=${fixture("onboard-page.html")}`]);
  assert.equal(r.status, 1);
  const diff = r.stdout.split("Protected tokens CHANGED:")[1].trim().split("\n").map((l) => l.trim()).filter((l) => /^(lost|added)/.test(l));
  // naturalness.mjs prints exactly these four lines for the same change
  assert.deepEqual(diff, ["lost UI Payments", "lost # 10.50", "added UI Paiments", "added # 10.75"]);
});

const live = process.env.NATURALNESS_MJS;
test("parity, live: naturalness.mjs of a checkout", { skip: !live || !existsSync(live) ? "NATURALNESS_MJS not set" : false }, () => {
  for (const page of PAGES) {
    const dir = tmp();
    const text = join(dir, "n.txt");
    const json = join(dir, "n.json");
    spawnSync(process.execPath, [live, fixture(`${page}.html`), "--lang=en", `--text=${text}`, `--json=${json}`], { encoding: "utf8" });
    const mine = ours(page, dir);
    assert.equal(mine.text, read(text), page);
    assert.deepEqual(mine.json.metrics, JSON.parse(read(json)).metrics, page);
  }
});
