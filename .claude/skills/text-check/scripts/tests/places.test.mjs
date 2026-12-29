// lib/places.mjs in random runs of apply and revert (random-edits.mjs): the same seeds every time.

import { test } from "node:test";
import assert from "node:assert/strict";
import { playMany } from "./random-edits.mjs";

test("revert in random runs: only the places of the edits change, each state it reports is true, and a full revert of a file nobody else changed gives its first text back", () => {
  const { total, problems } = playMany(1, 10_000);
  assert.deepEqual(problems.slice(0, 3).map((p) => [...p.problems, ...p.trace]), []);
  // the runs reach every answer of revert, and full reverts of files nobody else changed
  for (const k of ["reverted", "back", "refused", "full"]) assert.ok(total[k] > 1000, `${k}: ${total[k]}`);
});
