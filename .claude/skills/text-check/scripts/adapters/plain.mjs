// Plain text → blocks. Paragraphs are separated by blank lines; a line that starts like a list item
// is an [li] of its own. A paragraph whose lines are all short UI-like strings is split into one [str]
// block per line (looksLikeStrings, which detect.mjs uses for the ui-strings type too).

import { protectInline } from "./inline.mjs";

// A UI string: at most this many words, and most lines of the run without a full stop at the end.
// A judgement call, not values measured on real texts.
export const UI_LINE_WORDS = 8;
export const UI_MIN_LINES = 3;

const ITEM = /^\s*([-*+•]|\d{1,9}[.)])\s+(.*)$/;

export function looksLikeStrings(lines) {
  const real = lines.map((l) => l.trim()).filter(Boolean);
  if (real.length < UI_MIN_LINES) return false;
  const short = real.every((l) => l.split(/\s+/).length <= UI_LINE_WORDS);
  const ended = real.filter((l) => /[.!?…]$/.test(l)).length;
  return short && ended * 2 < real.length;
}

export function plainAdapter(source) {
  const lines = source.split(/\r?\n/);
  const blocks = [];
  let para = [];
  const flush = () => {
    if (!para.length) return;
    const texts = para.map((p) => p.text);
    if (looksLikeStrings(texts)) {
      for (const p of para) blocks.push(block("str", p.i, p.i, p.text));
    } else {
      let cur = null;
      for (const p of para) {
        const m = ITEM.exec(p.text);
        if (m) {
          cur = block("li", p.i, p.i, m[2]);
          blocks.push(cur);
        } else if (cur) {
          cur.raw.push(p.text.trim());
          cur.endLine = p.i + 1;
        } else {
          cur = block("p", p.i, p.i, p.text.trim());
          blocks.push(cur);
        }
      }
    }
    para = [];
  };
  lines.forEach((text, i) => {
    if (text.trim()) para.push({ text, i });
    else flush();
  });
  flush();
  for (const b of blocks) {
    b.parts = protectInline(b.raw.join(" "));
    delete b.raw;
  }
  // The tags [str], [p] and [li] are a guess about the text (looksLikeStrings), not markup. The markup
  // of plain text is its lines: one UI string per line, a blank line between paragraphs, a list marker
  // with its number. lineShape keeps it, one entry per source line, for edits.mjs to compare.
  const lineShape = lines.map((text) => (!text.trim() ? "blank" : ITEM.test(text) ? `item ${ITEM.exec(text)[1]}` : "text"));
  return { blocks, extraTokens: [], emptySection: "text", derivedTags: true, lineShape };
}

function block(sub, from, to, text) {
  return { kind: "prose", sub, section: "", top: "", line: from + 1, endLine: to + 1, raw: [text] };
}
