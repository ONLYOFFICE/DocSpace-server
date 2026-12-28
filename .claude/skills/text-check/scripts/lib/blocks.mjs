// Blocks: the unit every adapter produces and every other part of the skill reads.
//
// A block is { kind, sub, section, top, line, endLine, textLines?, marker?, nest?, parts, lead?, direct? }:
//   kind     "prose" | "heading" | "label" | "alt" — only prose feeds the metrics, as in naturalness.mjs
//   sub      the tag the judge sees: [p], [li], [summary], [param id] …
//   section  the anchor the block sits under, printed as "=== #section"
//   top      the top-level section, the unit the text is split on for the judge (JUDGE_PART_WORDS)
//   line     1-based source line where the block starts (the --map output), endLine where it ends
//   textLines  optional (HTML): the lines from line to endLine that hold the block's text or a protected
//            token of it; a comment or a tag on a line of its own is not one of them, and edits.mjs
//            keeps an edit off it
//   marker   optional (Markdown): the marker of a list item with its number, and its task box
//   nest     optional (Markdown): how many list items the block is in, and the same inside each quote ("1>0")
//   parts    strings and protected tokens { protect, hidden?, markup? }; a hidden token (a link address) is
//            guarded by --protect but never shown to the judge or counted in the metrics; markup is how the
//            source writes the token (a code span, <paramref>), which an edit may not change either

export function finalize(blocks) {
  for (const b of blocks) {
    b.text = b.parts
      .map((p) => (typeof p === "string" ? p : p.hidden ? "" : `⟦${p.protect}⟧`))
      .join("")
      .replace(/\s+/g, " ")
      .trim();
    b.metricText = b.parts
      .map((p) => (typeof p === "string" ? p : p.hidden ? " " : " uistr "))
      .join("")
      .replace(/\s+/g, " ")
      .trim();
    b.protects = b.parts.filter((p) => typeof p !== "string" && !p.hidden).map((p) => p.protect);
    b.hiddenProtects = b.parts.filter((p) => typeof p !== "string" && p.hidden).map((p) => p.protect);
  }
  return blocks.filter((b) => b.text);
}

// The plain text for the judge: one block per line, tagged with its kind, grouped by section.
// The same layout as naturalness.mjs --text, so an HTML page gives the same file byte for byte.
export function plainText(blocks, emptySection) {
  let sec = null;
  const lines = [];
  for (const b of blocks) {
    if (b.section !== sec) {
      sec = b.section;
      lines.push("", `=== #${sec || emptySection}`);
    }
    lines.push(`[${b.kind === "prose" ? b.sub : b.kind}] ${b.text}`);
  }
  return lines.join("\n").trim() + "\n";
}

export function blockMap(blocks, emptySection) {
  return blocks.map((b, i) => ({
    i,
    section: b.section || emptySection,
    tag: b.kind === "prose" ? b.sub : b.kind,
    line: b.line ?? null,
    endLine: b.endLine ?? b.line ?? null,
    text: b.text,
  }));
}

// Protected tokens: what a rewrite may never lose or add. UI strings and ⟦ ⟧ tokens, hidden link
// addresses, and numbers in the prose around them — the --protect rule of naturalness.mjs, plus the hidden
// addresses, the sign of a number and all its parts ("4.1.0"). A sign stands after no letter, digit or
// closing bracket: the hyphen of "10-20" or "UTF-8" is none.
export const NUMBER = /(?:(?<![\p{L}\p{N}_)\]%])[-+\u2212])?\d+(?:[.,]\d+)*%?/gu;

export function tokens(blocks, extra = []) {
  const m = {};
  const add = (k) => (m[k] = (m[k] || 0) + 1);
  for (const b of blocks) {
    b.protects.forEach((p) => add(`UI ${p}`));
    b.hiddenProtects.forEach((p) => add(`LINK ${p}`));
    (b.metricText.match(NUMBER) || []).forEach((n) => add(`# ${n}`));
  }
  extra.forEach((p) => add(`LINK ${p}`));
  return m;
}

// The protected tokens in their order, block by block, each block led by its kind and tag. An edit
// may rephrase the prose around the tokens; it may not move one, swap two, or change what element a
// block is (a [param] name, a [response] code, a heading level, a list item's marker, the lists and quotes it
// is in). Numbers are read from the joined
// prose between tokens, as tokens() reads them. tags: false leaves the blocks out, for an adapter
// whose tags come from a guess about the text, not from markup (plain text: [str], [p], [li]).
export function tokenSequence(blocks, { tags = true } = {}) {
  const seq = [];
  for (const b of blocks) {
    if (tags) seq.push(`BLOCK ${b.kind} ${b.sub}${b.marker ? ` ${b.marker}` : ""}${b.nest === undefined ? "" : ` nested ${b.nest}`}`);
    let prose = "";
    const flush = () => {
      (prose.match(NUMBER) || []).forEach((n) => seq.push(`# ${n}`));
      prose = "";
    };
    for (const p of b.parts) {
      if (typeof p === "string") {
        prose += p;
        continue;
      }
      flush();
      seq.push(`${p.hidden ? "LINK" : "UI"} ${p.protect}${p.markup ? ` (${p.markup})` : ""}`);
    }
    flush();
  }
  return seq;
}

export function tokenDiff(before, after) {
  const diff = [];
  for (const [k, n] of Object.entries(before)) if ((after[k] || 0) < n) diff.push(`lost ${k}`);
  for (const [k, n] of Object.entries(after)) if ((before[k] || 0) < n) diff.push(`added ${k}`);
  return diff;
}
