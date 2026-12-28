// Where the edits of a log stand in a file now, and the file without the chosen ones. Pure: edits.mjs
// reads and writes the files.
//
// Every applied edit carries a record: `at` (its offset), `hashBefore` and `hashAfter` (of the whole
// file) and `around` (AROUND characters on each side). revertEdits takes the edits last first and turns
// each back in memory, so an edit is judged in the text it was made in. What tells its place:
//   - the text is exactly the one its edit left (hashAfter): the new text stands at `at`;
//   - the text is exactly the one from before its edit, or from before an earlier edit that a gapless
//     run of records leads from (each hashBefore is the hashAfter of the record before): the edit is not
//     in the file;
//   - else only the text around: one place of the new or of the old text fits `around` (fits). No such
//     place, or two: the edit is left alone. This is no proof: when the place was rewritten by hand and the
//     same surroundings stand around the same words elsewhere, that other place is taken for it.
// Then the edits that stay are put back in memory at their places, and their records are made anew, so
// the next revert finds them by hash again, whatever was reverted before.

import { createHash } from "node:crypto";

const hashOf = (text) => createHash("sha256").update(text).digest("hex");
export const withEol = (s, eol) => (typeof s === "string" ? s.replace(/\r?\n/g, eol) : s);

// Where needle occurs in hay, overlapping places included: "ab ab" occurs twice in "ab ab ab".
export const placesOf = (hay, needle) => {
  const places = [];
  for (let i = needle ? hay.indexOf(needle) : -1; i >= 0; i = hay.indexOf(needle, i + 1)) places.push(i);
  return places;
};

const AROUND = 100;
// The ends of the file are \0.
const aroundOf = (text, from, to) => ({
  before: `\0${text}`.slice(Math.max(0, from + 1 - AROUND), from + 1),
  after: `${text}\0`.slice(to, to + AROUND),
});

// Puts `to` in place of `from` at `at`: the new text and the record of the edit.
export function replaceAt(text, at, from, to) {
  if (text.slice(at, at + from.length) !== from) throw new Error(`the text at ${at} is not the one of the edit`);
  const result = text.slice(0, at) + to + text.slice(at + from.length);
  return { text: result, record: { at, hashBefore: hashOf(text), hashAfter: hashOf(result), around: aroundOf(text, at, at + from.length) } };
}

// How many characters next to a place are the recorded ones, and whether that is enough to know the place:
// NEAR on each side. A side that ends with the file can be shorter: then it is the recorded one, or has half
// of NEAR and text added beyond it, and the other side makes up for it. With fewer, or with many on one side
// only, a file of repeated sentences has other places that pass for this one (tests/random-edits.mjs).
const NEAR = 16;
function likeness(recorded, found) {
  const side = (a, b, char) => {
    const x = a.replace(/\r\n/g, "\n");
    const y = b.replace(/\r\n/g, "\n");
    let same = 0;
    while (same < x.length && same < y.length && char(x, same) === char(y, same)) same++;
    // text added before the first or after the last line of the file leaves the side whole
    const { length } = x.replace(/\n?\0/, "");
    return { same, exact: same === x.length, whole: length >= NEAR / 2 && same >= length };
  };
  const before = side(recorded.before, found.before, (s, i) => s.at(-1 - i));
  const after = side(recorded.after, found.after, (s, i) => s[i]);
  const size = before.same + after.same;
  const known = (s) => s.exact || s.whole || s.same >= NEAR;
  return { size, fits: (before.exact && after.exact) || (size >= 2 * NEAR && known(before) && known(after)) };
}

// Where an edit stands in the text: { state: "new" | "old", at } or { state: "unknown", why }.
function placeOf(e, was, became, text) {
  if (e.hashAfter && e.hashAfter === hashOf(text)) {
    // a log from before `at`: its new text was in the file once
    const at = Number.isInteger(e.at) ? e.at : text.indexOf(became);
    if (text.startsWith(became, at) && at >= 0) return { state: "new", at };
  }
  const news = placesOf(text, became);
  const olds = placesOf(text, was);
  if (!e.around) {
    if (news.length !== 1) return { state: "unknown", why: `its new text occurs ${news.length} times` };
    const inOld = olds.some((o) => o <= news[0] && news[0] + became.length <= o + was.length);
    return inOld ? { state: "unknown", why: "its old text stands around its new text" } : { state: "new", at: news[0] };
  }
  const measure = (state, words) => (at) => ({ state, at, end: at + words.length, ...likeness(e.around, aroundOf(text, at, at + words.length)) });
  const fitting = [...news.map(measure("new", became)), ...olds.map(measure("old", was))].filter((p) => p.fits);
  // the new text is often a part of the old one: of two readings of one place the likelier counts
  const places = fitting.filter((p) => !fitting.some((q) => q.size > p.size && q.at < p.end && p.at < q.end));
  if (places.length === 1) return places[0];
  if (places.length) return { state: "unknown", why: `the text around it fits ${places.length} places` };
  return { state: "unknown", why: news.length + olds.length ? "the text next to its place changed, so the place is not certain" : "its place was rewritten" };
}

// Takes the edit k out of the edits in memory; the later ones move by the difference in length. Returns
// the later edit that changed the text of k, when there is one: then nothing is taken out.
function takeOut(ops, k) {
  const { to, from } = ops[k];
  let { at } = ops[k];
  const later = [];
  for (const op of ops.slice(k + 1)) {
    if (op.at >= at + to.length) later.push({ ...op, at: op.at - to.length + from.length });
    else if (op.at + op.from.length <= at) {
      at += op.to.length - op.from.length;
      later.push(op);
    } else if (!op.old) return op.e;
  }
  ops.splice(k, ops.length - k, ...later);
  return null;
}

// edits: the applied edits of one file that are not reverted, in the order of the log; chosen: those to
// revert. Returns the new text, the state of each chosen edit ("reverted", "back", or the reason it is
// left alone) and the new records of the edits that stay. Changes none of its arguments.
export function revertEdits(text, edits, chosen, eol) {
  const states = new Map();
  const ops = [];
  let base = text;
  for (let i = edits.length - 1; i >= 0; i--) {
    const e = edits[i];
    const was = withEol(e.was, eol);
    const became = withEol(e.became, eol);
    const hash = hashOf(base);
    let first = i;
    if (e.hashAfter !== hash) {
      while (first >= 0 && edits[first].hashBefore !== hash) first = first > 0 && edits[first].hashBefore && edits[first - 1].hashAfter === edits[first].hashBefore ? first - 1 : -1;
      if (first >= 0) {
        for (; i > first; i--) states.set(edits[i], "back");
        states.set(edits[first], "back");
        continue;
      }
    }
    const place = placeOf(e, was, became, base);
    if (place.state === "unknown") states.set(e, place.why);
    else {
      const old = place.state === "old";
      ops.unshift({ e, at: place.at, from: was, to: old ? was : became, old });
      if (old) states.set(e, "back");
      else base = replaceAt(base, place.at, became, was).text;
    }
  }
  for (const e of [...edits].reverse()) {
    const k = ops.findIndex((op) => op.e === e);
    if (k < 0 || !chosen.includes(e)) continue;
    if (ops[k].old) ops.splice(k, 1);
    else {
      const by = takeOut(ops, k);
      states.set(e, by ? `a later edit, #${by.n}, changed its text (revert both, or that one first)` : "reverted");
    }
  }
  const records = new Map();
  let result = base;
  for (const op of ops) {
    const { text: next, record } = replaceAt(result, op.at, op.from, op.to);
    // an edit whose old text is back has no text of its own to be known by
    records.set(op.e, op.old ? { ...record, hashAfter: null } : record);
    result = next;
  }
  return { text: result, states: new Map(chosen.map((e) => [e, states.get(e)])), records };
}
