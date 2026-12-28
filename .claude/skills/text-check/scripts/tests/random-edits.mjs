// Random runs of apply and revert over one small file with repeated words, with changes by hand and runs
// cut short between them. The model keeps every character as a cell of its own, so it knows where each
// edit really stands, whatever the text looks like, and checks what revert says and writes. Words typed by
// hand between the neighbours of a place that read like its old or its new text count as that text:
// the file is the same.

import { replaceAt, revertEdits, withEol } from "../lib/places.mjs";

export const current = { apply: (text, at, was, became) => replaceAt(text, at, was, became), revert: revertEdits };

const WORDS = "the key room use utilize open very good a new is".split(" ");
const SENTENCES = ["We utilize the key daily.", "We use the key daily.", "The room is a very good one.", "It is a very very good room.", "Open the room to use the key.", "The the key is new.", "Users open a good room."];

// How many characters on each side of a place count as its neighbours.
const NEIGHBOURS = 12;

// mulberry32: the same seed gives the same run
function randomOf(seed) {
  let a = seed;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

// One run of actions; returns { problems, counts, trace }.
export function play(seed, driver = current) {
  const random = randomOf(seed);
  const int = (n) => Math.floor(random() * n);
  const pick = (list) => list[int(list.length)];
  const eol = random() < 0.3 ? "\r\n" : "\n";
  let id = 0;
  const cells = (s) => [...s].map((c) => ({ c, id: id++ }));
  const str = (list) => list.map((x) => x.c).join("");
  const at = (doc, part) => {
    const i = doc.indexOf(part[0]);
    return i >= 0 && part.every((x, k) => doc[i + k] === x) ? i : -1;
  };
  // The words an edit does not change stay the cells they were.
  const rewritten = (old, became) => {
    let head = 0;
    while (head < old.length && head < became.length && old[head].c === became[head]) head++;
    let tail = 0;
    while (tail < old.length - head && tail < became.length - head && old.at(-1 - tail).c === became.at(-1 - tail)) tail++;
    return [...old.slice(0, head), ...cells(became.slice(head, became.length - tail)), ...old.slice(old.length - tail)];
  };
  // What stands at the place of an edit: { is: "new" | "old", place: [offset, length] of its new text, or of
  // the old one }, or null. Two things tell it: the characters themselves, and how the text reads between
  // the neighbours of the place. When they disagree (words typed beside the place), or when only the
  // shorter of the two texts is there, a part of the longer one, it is "unsure".
  const standing = (doc, { truth: { now, old, left, right } }) => {
    const [long, short] = now.length > old.length ? [now, old] : [old, now];
    const name = (part) => (part === now ? "new" : "old");
    const spot = (part) => [at(doc, part), part.length];
    const whole = [long, short].find((part) => at(doc, part) >= 0);
    for (let w = NEIGHBOURS; w >= 0; w--) {
      const l = left.slice(left.length - w);
      const r = right.slice(0, w);
      const from = left.length > w ? doc.indexOf(left.at(-1 - w)) + 1 : 0;
      const to = right.length > w ? doc.indexOf(right[w]) : doc.length;
      if ((left.length > w && !from) || to < from) continue;
      const between = str(doc.slice(from, to));
      const reads = [now, old].find((part) => between === str([...l, ...part, ...r]));
      if (!reads) continue;
      const other = reads === now ? old : now;
      const sure = !whole || whole === reads || (at(doc, reads) >= 0 && whole !== long);
      if (sure || at(doc, other) < 0) return { is: name(reads), place: [from + l.length, reads.length] };
      return { is: "unsure", place: reads === now ? [from + l.length, now.length] : spot(now)[0] >= 0 ? spot(now) : spot(old) };
    }
    if (!whole) return null;
    return { is: whole === short && short.every((x) => long.includes(x)) ? "unsure" : name(whole), place: spot(whole) };
  };
  const put = (doc, i, length, part) => [...doc.slice(0, i), ...part, ...doc.slice(i + length)];

  let doc = cells(Array.from({ length: 2 + int(6) }, () => pick(SENTENCES)).reduce((s, x) => s + pick([" ", eol, eol + eol]) + x) + eol);
  const original = str(doc);
  let edits = [];
  let clean = true;
  const problems = [];
  const texts = new Set([original]); // every text the file has had
  const trace = [`start ${JSON.stringify(original)}`];
  const counts = { reverts: 0, reverted: 0, back: 0, refused: 0, refusedInPlace: 0, unsure: 0, full: 0 };
  const live = () => edits.filter((e) => !e.reverted);
  const phrase = (n) => Array.from({ length: n }, () => pick(WORDS)).join(" ");
  // a run of whole words of one line: [offset, length]
  const range = () => {
    const words = [...str(doc).matchAll(/[^\s]+/g)];
    if (!words.length) return null;
    const i = int(words.length);
    const last = words[Math.min(words.length - 1, i + int(4))];
    return [words[i].index, last.index + last[0].length - words[i].index];
  };

  function apply() {
    const before = doc;
    const made = [];
    for (let k = 1 + int(3); k > 0; k--) {
      const r = range();
      if (!r) return;
      const text = str(doc);
      const was = text.slice(r[0], r[0] + r[1]);
      const words = was.split(" ");
      const became = pick([() => words.slice(1).join(" "), () => words.slice(0, -1).join(" "), () => phrase(1 + int(3)), () => `${was} ${phrase(1)}`, () => `${phrase(1)} ${words.slice(1).join(" ")}`])().trim();
      const once = (s, x) => s.indexOf(x) >= 0 && s.indexOf(x) === s.lastIndexOf(x);
      // the skill writes was with the line breaks of the file: one of another kind is not found
      if (withEol(was, eol) !== was || !became || became === was || !once(text, was)) continue;
      const next = driver.apply(text, r[0], was, became);
      if (!once(next.text, became)) continue;
      const e = { n: edits.length + made.length + 1, was, became, ...next.record };
      const now = rewritten(doc.slice(r[0], r[0] + r[1]), became);
      const after = put(doc, r[0], r[1], now);
      // an edit that only takes back an earlier one leaves no way to tell which of the two is in the file
      if (texts.has(str(after)) || [...live(), ...made].some((x) => standing(doc, x)?.is === "new" && ["old", "unsure"].includes(standing(after, x)?.is))) continue;
      made.push(Object.defineProperty(e, "truth", { value: { now, old: doc.slice(r[0], r[0] + r[1]), left: doc.slice(Math.max(0, r[0] - NEIGHBOURS - 1), r[0]), right: doc.slice(r[0] + r[1], r[0] + r[1] + NEIGHBOURS + 1), seen: new Set([...texts, text]) } }));
      doc = after;
      texts.add(str(doc));
    }
    edits.push(...made);
    trace.push(`apply ${made.map((e) => `#${e.n} ${JSON.stringify(e.was)} -> ${JSON.stringify(e.became)}`).join(", ")} : ${JSON.stringify(str(doc))}`);
    if (made.length && random() < 0.1) {
      doc = before; // the log was written, the file was not
      clean = false;
      trace.push("  cut short: the file is as before");
    }
  }

  function revert() {
    const open = live();
    if (!open.length) return;
    const all = random() < 0.5;
    const chosen = all ? open : open.filter(() => random() < 0.4);
    if (!chosen.length) return;
    const text = str(doc);
    const r = driver.revert(text, open, chosen, eol);
    const say = (what) => problems.push(`seed ${seed}: ${what}`);
    trace.push(`revert ${chosen.map((e) => `#${e.n} ${r.states.get(e)}`).join(", ")} : ${JSON.stringify(r.text)}`);
    counts.reverts++;
    let expected = doc;
    let view = doc; // without every later edit that stands in the file
    let readings = [doc]; // the same with the unsure ones both ways: which texts the file can be read as
    for (const e of [...open].reverse()) {
      const stands = standing(view, e);
      if (chosen.includes(e)) {
        const state = r.states.get(e);
        if (state === "reverted") {
          counts.reverted++;
          const place = standing(expected, e);
          if (place?.is === "unsure") counts.unsure++;
          else if (place?.is !== "new") say(`#${e.n} reverted, but its new text does not stand at its place`);
          if (place) expected = put(expected, ...place.place, e.truth.old);
        } else if (state === "back") {
          counts.back++;
          if (stands?.is === "unsure") counts.unsure++;
          else if (stands?.is !== "old" && ![expected, ...readings].some((x) => e.truth.seen.has(str(x)))) say(`#${e.n} already back, but its ${stands ? "new text stands" : "old text does not stand"} at its place`);
        } else {
          counts.refused++;
          if (standing(expected, e)?.is === "new" && !/later edit/.test(state)) {
            counts.refusedInPlace++;
            if (clean) say(`#${e.n} refused in a file nobody else changed: ${state}`);
          }
        }
      }
      if (stands?.is === "new") view = put(view, ...stands.place, e.truth.old);
      readings = readings.flatMap((x) => {
        const there = standing(x, e);
        if (there?.is === "new") return [put(x, ...there.place, e.truth.old)];
        return there?.is === "unsure" && readings.length < 8 ? [x, put(x, ...there.place, e.truth.old)] : [x];
      });
    }
    if (r.text !== str(expected)) say(`the text is not the one without the reverted edits: ${JSON.stringify(r.text)}, expected ${JSON.stringify(str(expected))}`);
    if (all && clean) {
      counts.full++;
      if (r.text !== original) say("a full revert did not give the first text back");
    }
    doc = r.text === str(expected) ? expected : cells(r.text);
    texts.add(r.text);
    for (const e of chosen) if (["reverted", "back"].includes(r.states.get(e))) e.truth.seen.add(r.text);
    if (random() < 0.1) {
      clean = false; // the file was written, the log was not
      trace.push("  cut short: the log is as before");
      return;
    }
    for (const [e, record] of r.records) Object.assign(e, record);
    for (const e of chosen) if (["reverted", "back"].includes(r.states.get(e))) e.reverted = true;
  }

  function byHand() {
    const e = pick(live().length ? live() : [null]);
    const i = e && standing(doc, e)?.is === "new" ? at(doc, e.truth.now) : -1;
    const n = i < 0 ? 0 : e.truth.now.length;
    const any = range();
    if (!any) return;
    const actions = [
      ["a word somewhere", () => put(doc, any[0], 0, cells(`${phrase(1)} `))],
      ["words changed somewhere", () => put(doc, any[0], any[1], rewritten(doc.slice(any[0], any[0] + any[1]), phrase(1 + int(3))))],
    ];
    if (i >= 0) {
      actions.push(
        ["a word before the place", () => put(doc, i, 0, cells(`${phrase(1)} `))],
        ["a word after the place", () => put(doc, i + n, 0, cells(` ${phrase(1)}`))],
        ["the place rewritten", () => put(doc, i, n, cells(`${phrase(1 + int(3))} so`))],
        ["the place changed", () => put(doc, i + int(n), 1, cells("x"))],
        ["the place rewritten, its text typed elsewhere", () => [...put(doc, i, n, cells(`${phrase(2)} so`)), ...cells(`${phrase(2)} ${e.became} ${phrase(1)}.${eol}`)]],
        ["put back", () => put(doc, i, n, e.truth.old)],
        ["put back", () => put(doc, i, n, e.truth.old)],
      );
    }
    const [name, act] = pick(actions);
    const before = str(doc);
    const next = act();
    // the same words typed again are no change a program can see
    if (name !== "put back" && str(next) === before) return;
    doc = next;
    texts.add(str(doc));
    clean = false;
    trace.push(`by hand, ${name}${e && i >= 0 ? ` (#${e.n})` : ""} : ${JSON.stringify(str(doc))}`);
  }

  const hands = random() < 0.6;
  for (let step = 3 + int(9); step > 0 && !problems.length; step--) {
    const p = random();
    if (p < 0.45 || !edits.length) apply();
    else if (p < 0.75 || !hands) revert();
    else byHand();
  }
  if (!problems.length) revert();
  return { problems, counts, trace };
}

export function playMany(from, count, driver) {
  const total = {};
  const problems = [];
  for (let seed = from; seed < from + count; seed++) {
    const r = play(seed, driver);
    for (const [k, v] of Object.entries(r.counts)) total[k] = (total[k] || 0) + v;
    if (r.problems.length) problems.push({ ...r, seed });
  }
  return { total, problems };
}
