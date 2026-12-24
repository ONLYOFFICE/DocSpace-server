// Markdown → blocks. Headings, paragraphs, list items, block quotes and table cells; fenced and
// indented code (inside a list item too, its indentation counted from the item's content, and inside
// a quote, counted from after its ">"), front matter, HTML comments and link reference definitions
// never reach the judge.
// Inline: code spans and autolinks go into ⟦ ⟧; a link keeps its text as prose and its address as a
// hidden protected token; then the tokens of inline.mjs.

import { protectInline, decodeEntities, characterReferences, hiddenIn } from "./inline.mjs";

const HTML_INLINE = new Set([
  "a", "abbr", "b", "br", "code", "del", "details", "div", "em", "i", "img", "ins", "kbd", "mark", "p",
  "q", "s", "small", "span", "strong", "sub", "summary", "sup", "u", "ul", "ol", "li", "hr", "table",
  "tr", "td", "th", "tbody", "thead", "pre", "blockquote", "h1", "h2", "h3", "h4", "h5", "h6", "picture",
  "source", "figure", "figcaption", "center", "font",
]);

// An image inside a link's text, as in a badge: [![alt](image)](address). The text holds no other "![".
const IMAGE = String.raw`!\[[^\]]*\](?:\(\s*<?[^)\s>]+>?(?:\s+"[^"]*")?\s*\)|\[[^\]]*\])`;
const LINK_TEXT = String.raw`(?:${IMAGE}|(?!!\[)[^\]])+`;

const INLINE_RE = new RegExp(
  [
    "(?<code>(?<!`)(?<ticks>`+)(?!`)(?<codeText>[\\s\\S]*?[^`])\\k<ticks>(?!`))",
    String.raw`(?<image>!\[(?<imageAlt>[^\]]*)\]\(\s*<?(?<imageUrl>[^)\s>]+)>?(?:\s+"[^"]*")?\s*\))`,
    String.raw`(?<refImage>!\[(?<refAlt>[^\]]*)\]\[(?<refImageLabel>[^\]]*)\])`,
    String.raw`(?<link>\[(?<linkText>${LINK_TEXT})\]\(\s*<?(?<linkUrl>[^)\s>]*)>?(?:\s+"[^"]*")?\s*\))`,
    String.raw`(?<refLink>\[(?<refText>${LINK_TEXT})\]\[(?<refLabel>[^\]]*)\])`,
    String.raw`(?<autolink><(?<autoUrl>(?:https?|ftp|mailto):[^>\s]+)>)`,
    String.raw`(?<comment><!--[\s\S]*?-->)`,
    String.raw`(?<tag></?(?<tagName>[a-zA-Z][\w-]*)(?:\s[^<>]*)?/?>)`,
  ].join("|"),
  "g",
);

const PRIVATE = 0xe000; // escaped characters are parked in the Private Use Area while emphasis is stripped
// What the parking pass stops at: an escape, a code span, a run of backticks that opens none, an autolink.
// CommonMark: a backslash inside a code span or an autolink is a character of it, not an escape.
const PARK_RE = /\\([\\`*_{}\[\]()#+\-.!|>~<])|(`+)(?:(?!`)[\s\S]*?[^`]\2(?!`))?|<(?:https?|ftp|mailto):[^>\s]+>/g;

// What in a text is no place for emphasis: a code span, an autolink, a link's address or label, a comment, a tag.
const MASK_RE = /(?<!`)(`+)(?!`)[\s\S]*?[^`]\1(?!`)|<(?:https?|ftp|mailto):[^>\s]+>|(?<=\])\([^)]*\)|(?<=\])\[[^\]]*\]|<!--[\s\S]*?-->|<\/?[a-zA-Z][^<>]*>/g;
const SPACE = /^$|\s/;
const PUNCT = /[\p{P}\p{S}\uE000-\uF8FF]/u;

// The positions of the stars that are text, not emphasis markers: those CommonMark pairs with no other
// star (the last ones of "rules/** and docs/**"), and, unlike CommonMark, the star of a path that it
// would pair ("a/**/x and b/**/y"): after a separator it opens nothing unless a word follows, before
// one it closes nothing unless a word precedes.
function textStars(text) {
  const s = text.replace(MASK_RE, (m) => "`".repeat(m.length));
  const runs = [];
  for (const m of s.matchAll(/\*+/g)) {
    const from = m.index;
    const to = from + m[0].length;
    const prev = s[from - 1] ?? "";
    const next = s[to] ?? "";
    const left = !SPACE.test(next) && (!PUNCT.test(next) || SPACE.test(prev) || PUNCT.test(prev));
    const right = !SPACE.test(prev) && (!PUNCT.test(prev) || SPACE.test(next) || PUNCT.test(next));
    const afterPath = prev === "/" && (SPACE.test(next) || PUNCT.test(next));
    const beforePath = next === "/" && /[\s([{"',;:/]/.test(prev);
    const inPath = prev === "/" && /[/.]/.test(next);
    runs.push({ from, to, size: to - from, opens: left && !afterPath, closes: right && !beforePath && !inPath });
  }
  for (let c = 0; c < runs.length; c++) {
    const closer = runs[c];
    for (let o = c - 1; o >= 0 && closer.closes && closer.from < closer.to; o--) {
      const opener = runs[o];
      if (!opener.opens || opener.from === opener.to) continue;
      // CommonMark's rule of three
      if ((opener.closes || closer.opens) && (opener.size + closer.size) % 3 === 0 && (opener.size % 3 || closer.size % 3)) continue;
      const n = Math.min(2, opener.to - opener.from, closer.to - closer.from);
      opener.to -= n;
      closer.from += n;
      // a run between the two pairs with nothing outside them
      for (let k = o + 1; k < c; k++) runs[k].opens = false;
      if (opener.from < opener.to) o++;
    }
  }
  return new Set(runs.flatMap((r) => Array.from({ length: r.to - r.from }, (_, k) => r.from + k)));
}

function plain(s) {
  return s
    .replace(/\*\*|__|~~/g, "")
    .replace(/(^|[^\w*])[*_](?=\S)/g, "$1")
    .replace(/(\S)[*_](?=[^\w*]|$)/g, "$1");
}

export function inlineMarkdown(text, options = {}) {
  const parked = [];
  text = text.replace(PARK_RE, (m, c) => {
    if (c === undefined) return m;
    parked.push(c);
    return String.fromCharCode(PRIVATE + parked.length - 1);
  });
  const stars = textStars(text);
  if (stars.size) {
    // parked as one character, like an escaped star
    parked.push("*");
    const star = String.fromCharCode(PRIVATE + parked.length - 1);
    text = text.replace(/\*/g, (m, i) => (stars.has(i) ? star : m));
  }
  const unpark = (s) => s.replace(/[\uE000-\uF8FF]/g, (c) => parked[c.charCodeAt(0) - PRIVATE] ?? c);
  // the same text with its escapes written back, for a nested parse
  const escaped = (s) => s.replace(/[\uE000-\uF8FF]/g, (c) => (c.charCodeAt(0) - PRIVATE < parked.length ? `\\${unpark(c)}` : c));
  const parts = [];
  const pushText = (s) => {
    if (s) parts.push(...protectInline(decodeEntities(unpark(plain(s))), options));
  };
  let last = 0;
  // A copy per call: a link's text is parsed by a nested call, which would reset a shared lastIndex.
  const re = new RegExp(INLINE_RE);
  let m;
  while ((m = re.exec(text))) {
    const g = m.groups;
    // a comment, a script: not shown, and guarded by edits.mjs
    if (g.comment || g.tag) options.hidden?.push(...hiddenIn(m[0]));
    if (g.tag && !HTML_INLINE.has(g.tagName.toLowerCase())) continue; // <name> is a placeholder
    pushText(text.slice(last, m.index));
    last = m.index + m[0].length;
    if (g.code) parts.push({ protect: g.codeText.replace(/\s+/g, " ").trim() });
    else if (g.image) {
      if (g.imageUrl) parts.push({ protect: unpark(g.imageUrl), hidden: true });
    } else if (g.refImage) {
      parts.push({ protect: `[${escaped(g.refImageLabel || g.refAlt).toLowerCase()}]`, hidden: true });
    } else if (g.link) {
      parts.push(...inlineMarkdown(escaped(g.linkText), options));
      if (g.linkUrl) parts.push({ protect: unpark(g.linkUrl), hidden: true });
    } else if (g.refLink) {
      // the label ties the link to its definition: guarded like an address, hidden like one
      parts.push(...inlineMarkdown(escaped(g.refText), options));
      parts.push({ protect: `[${escaped(g.refLabel || g.refText).toLowerCase()}]`, hidden: true });
    }
    else if (g.autolink) parts.push({ protect: g.autoUrl });
    else if (g.tag && g.tagName.toLowerCase() === "br") parts.push(" ");
  }
  pushText(text.slice(last));
  return parts;
}

export function slugger() {
  const seen = new Map();
  return (text) => {
    let s = text
      .toLowerCase()
      .replace(/[^\p{L}\p{N}\s_-]/gu, "")
      .trim()
      .replace(/\s/g, "-");
    const n = seen.get(s) || 0;
    seen.set(s, n + 1);
    return n ? `${s}-${n}` : s;
  };
}

const FENCE = /^\s*(`{3,}|~{3,})/;
const ATX = /^\s{0,3}(#{1,6})(?:\s+(.*?))?\s*#*\s*$/;
const SETEXT = /^\s{0,3}(=+|-+)\s*$/;
const BREAK = /^\s{0,3}([-*_])(?:\s*\1){2,}\s*$/;
// [1] the marker, [2] the spaces after it (the item's text starts after them), [3] a task box, [4] the text
const ITEM = /^(\s*(?:[-*+]|\d{1,9}[.)]))(\s+)(?:(\[[ xX]\])\s+)?(.*)$/;
const QUOTE = /^\s{0,3}>\s?(.*)$/;
const REFDEF = /^\s{0,3}\[[^\]]+\]:\s*<?(\S+?)>?(?:\s+.*)?$/;
const TABLE_SEP = /^\s*\|?\s*:?-+:?\s*(?:\|\s*:?-+:?\s*)*\|?\s*$/;
const HTML_LINE = /^\s*(?:<\/?[a-zA-Z][^>]*>\s*)+$/;

// The column after a run of characters; a tab advances to the next multiple of 4, as in CommonMark.
function columnAfter(s) {
  let n = 0;
  for (const ch of s) n += ch === "\t" ? 4 - (n % 4) : 1;
  return n;
}
// The column a line's text starts at.
const indentOf = (line) => columnAfter(line.match(/^[ \t]*/)[0]);
// The line with its first `column` columns of indentation taken off (a tab split across the cut leaves
// its remaining columns as spaces); a line indented less is returned as it is.
function fromColumn(line, column) {
  if (!column || indentOf(line) < column) return line;
  let n = 0;
  let k = 0;
  while (n < column) n += line[k++] === "\t" ? 4 - (n % 4) : 1;
  return " ".repeat(n - column) + line.slice(k);
}

// GFM: the backslash of an escaped pipe goes before the cell is parsed, in a code span too
const cells = (line) =>
  line
    .trim()
    .replace(/^\|/, "")
    .replace(/(?<!\\)\|$/, "")
    .split(/(?<!\\)\|/)
    .map((c) => c.trim().replace(/\\\|/g, "|"));

// options: lineOffset (the source line of the first line, minus one), section / top (fixed, for
// OpenAPI descriptions), sub (the tag of a paragraph, "p" by default), statusCodes (inline.mjs),
// hidden (the list a quote adds its comments and HTML lines to)
export function markdownAdapter(source, options = {}) {
  const { lineOffset = 0, statusCodes = false, hidden = [] } = options;
  const fixedSection = options.section;
  const lines = source.split(/\r?\n/);
  const slug = slugger();
  const raw = []; // { kind, sub, section, level?, line, endLine, text[] }
  const extraTokens = [];
  let section = fixedSection ?? "";
  let cur = null; // the open paragraph, list item or quote
  let prevBlank = true;
  // the columns the text of each open list item starts at, outer to inner; a line that starts a block
  // left of an item's text ends that item. lists: the kind of list each of them is in, by the last
  // character of its marker: "-", "*", "+", "." or ")"
  const items = [];
  const lists = [];
  const endItemsRightOf = (column) => {
    while (items.length && items[items.length - 1] > column) items.pop();
    lists.length = items.length;
  };

  const close = () => (cur = null);
  const open = (kind, sub, i, text) => {
    cur = { kind, sub, section, line: i + 1 + lineOffset, endLine: i + 1 + lineOffset, nest: String(items.length), text: [text] };
    raw.push(cur);
    return cur;
  };
  const heading = (level, text, i, endLine) => {
    close();
    const h = open("heading", `h${level}`, i, text);
    h.level = level;
    if (endLine) h.endLine = endLine;
    if (fixedSection === undefined) {
      section = slug(plain(text.replace(/`/g, "")));
      h.section = section;
    }
    close();
  };

  let i = 0;
  if (fixedSection === undefined && /^---\s*$/.test(lines[0] ?? "")) {
    const end = lines.findIndex((l, k) => k > 0 && /^(?:---|\.\.\.)\s*$/.test(l));
    if (end > 0) i = end + 1;
  }
  for (; i < lines.length; i++) {
    const line = lines[i];
    // after a blank line, or with no paragraph a line could continue, a line ends the items it is left of
    if (line.trim() && (prevBlank || !cur)) endItemsRightOf(indentOf(line));
    // code is indented from the text of the list item it sits in, or from the margin outside a list
    let base = items.length ? items[items.length - 1] : 0;
    const fence = FENCE.exec(line);
    if (fence && indentOf(line) <= base + 3) {
      close();
      endItemsRightOf(indentOf(line));
      base = items.length ? items[items.length - 1] : 0;
      const mark = fence[1];
      let k = i + 1;
      while (k < lines.length && !new RegExp(`^\\s{0,${base + 3}}${mark[0] === "`" ? "`" : "~"}{${mark.length},}\\s*$`).test(lines[k])) k++;
      i = k;
      prevBlank = false;
      continue;
    }
    if (/^\s*<!--/.test(line) && !/-->\s*\S/.test(line)) {
      close();
      endItemsRightOf(indentOf(line));
      let k = i;
      while (k < lines.length && !lines[k].includes("-->")) k++;
      hidden.push(lines.slice(i, k + 1).join(" ").replace(/\s+/g, " ").trim());
      i = k;
      continue;
    }
    if (!line.trim()) {
      close();
      prevBlank = true;
      continue;
    }
    if ((prevBlank || !cur) && indentOf(line) >= base + 4) {
      // indented code (it cannot continue a paragraph, but follows any other block): this line and
      // every following line indented as far, or blank
      while (i + 1 < lines.length && (!lines[i + 1].trim() || indentOf(lines[i + 1]) >= base + 4)) i++;
      continue;
    }
    const wasBlank = prevBlank;
    prevBlank = false;
    // inside a list item, a heading, an underline, a break, a quote or a definition is indented from the
    // item's text, as code is
    const rel = fromColumn(line, base);
    let m;
    if ((m = ATX.exec(rel))) {
      endItemsRightOf(indentOf(line));
      heading(m[1].length, m[2] ?? "", i);
      continue;
    }
    // a paragraph of a list item has its setext heading too, underlined within the item's text
    const inItem = cur && cur.sub === "li" && items.length && indentOf(line) >= items[items.length - 1];
    if (cur && (cur.sub === "p" || inItem) && cur.kind === "prose" && (m = SETEXT.exec(rel))) {
      const p = raw.pop();
      cur = null;
      // a setext heading keeps the lines of its text, which can be more than one
      heading(m[1][0] === "=" ? 1 : 2, p.text.join(" "), p.line - 1 - lineOffset, p.endLine);
      continue;
    }
    if (BREAK.test(rel)) {
      close();
      endItemsRightOf(indentOf(line));
      continue;
    }
    if ((m = REFDEF.exec(rel))) {
      close();
      endItemsRightOf(indentOf(line));
      extraTokens.push(m[1]);
      continue;
    }
    if (line.includes("|") && TABLE_SEP.test(lines[i + 1] ?? "") && (lines[i + 1] ?? "").includes("-")) {
      close();
      endItemsRightOf(indentOf(line));
      for (const c of cells(line)) if (c) open("prose", "cell", i, c);
      close();
      i++;
      while (i + 1 < lines.length && lines[i + 1].includes("|") && lines[i + 1].trim()) {
        i++;
        for (const c of cells(lines[i])) if (c) open("prose", "cell", i, c);
        close();
      }
      continue;
    }
    // CommonMark: a numbered list interrupts a paragraph, a list item's too, only when it starts with 1, so
    // a wrapped line that starts with "401." stays part of the sentence; the next item of a numbered
    // list that is open has any number
    const inParagraph = cur && cur.kind === "prose" && cur.text[0];
    const startsList = (marker) => {
      const outer = items.findIndex((column) => column > indentOf(line));
      return !/^\s*\d/.test(marker) || /^\s*0*1[.)]/.test(marker) || (outer >= 0 && lists[outer] === marker.at(-1));
    };
    if ((m = ITEM.exec(line)) && (!inParagraph || startsList(m[1]))) {
      close();
      // a sibling or an outer item ends the items whose text starts right of its marker
      endItemsRightOf(indentOf(line));
      const marker = columnAfter(m[1]);
      if (columnAfter(m[1] + m[2]) - marker >= 5) {
        // CommonMark: five spaces or more after the marker start indented code; the item's text column
        // is one space after the marker, and the lines indented 4 from there are code too
        items.push(marker + 1);
        lists.push(m[1].at(-1));
        continue;
      }
      // edits.mjs guards the marker and the task box: neither is in the text
      // the column the item's text starts at: the marker and the spaces after it, not a task box
      items.push(columnAfter(m[1] + m[2]));
      lists.push(m[1].at(-1));
      open("prose", "li", i, m[4]).marker = [m[1].trim(), m[3]].filter(Boolean).join(" ");
      continue;
    }
    if (QUOTE.test(rel)) {
      // a quote holds Markdown of its own (code, lists, quotes): its lines without the ">" are parsed
      // as a text of their own, whose paragraphs are [blockquote]
      close();
      endItemsRightOf(indentOf(line));
      const inner = [];
      let k = i;
      for (let q; k < lines.length && (q = QUOTE.exec(fromColumn(lines[k], base))); k++) inner.push(q[1]);
      const quoted = markdownAdapter(inner.join("\n"), { lineOffset: i + lineOffset, section, top: "", sub: "blockquote", statusCodes, hidden });
      for (const b of quoted.blocks) raw.push({ ...b, nest: `${items.length}>${b.nest}`, quoted: true });
      extraTokens.push(...quoted.extraTokens);
      i = k - 1;
      continue;
    }
    if (HTML_LINE.test(line)) {
      close();
      endItemsRightOf(indentOf(line));
      hidden.push(line.trim());
      continue;
    }
    if (cur && (cur.sub === "li" ? !wasBlank : true)) {
      cur.text.push(line.trim());
      cur.endLine = i + 1 + lineOffset;
      continue;
    }
    if (items.length) {
      // a further paragraph of a list item (the line is not left of its text): its own [li] block
      open("prose", "li", i, line.trim());
      continue;
    }
    open("prose", options.sub ?? "p", i, line.trim());
  }

  // The level the text is split on for the judge: the highest heading level that occurs twice,
  // otherwise the highest present (a single title over everything).
  const levels = raw.filter((b) => b.kind === "heading" && !b.quoted).map((b) => b.level);
  const counts = new Map();
  levels.forEach((l) => counts.set(l, (counts.get(l) || 0) + 1));
  const twice = [...counts].filter(([, n]) => n >= 2).map(([l]) => l);
  const splitLevel = twice.length ? Math.min(...twice) : levels.length ? Math.min(...levels) : 0;

  let top = options.top ?? "";
  const blocks = raw.map((b) => {
    // a block of a quote is parsed already; a heading in a quote starts no section
    if (b.quoted) return { kind: b.kind, sub: b.sub, section: b.section, top, line: b.line, endLine: b.endLine, marker: b.marker, nest: b.nest, parts: b.parts };
    if (options.top === undefined && b.kind === "heading" && b.level <= splitLevel) top = b.section;
    return {
      kind: b.kind,
      sub: b.sub,
      section: b.section,
      top,
      line: b.line,
      endLine: b.endLine,
      marker: b.marker,
      nest: b.nest,
      parts: inlineMarkdown(b.text.join(" "), { statusCodes, hidden }),
    };
  });
  // a block without text (a row of badges, an image) is dropped later (finalize): its addresses stay
  // guarded; the blocks of a quote are in quoted.extraTokens already
  for (const { parts } of blocks.filter((_, k) => !raw[k].quoted))
    if (parts.every((p) => (typeof p === "string" ? !p.trim() : p.hidden))) extraTokens.push(...parts.filter((p) => p.hidden).map((p) => p.protect));
  return { blocks, extraTokens, emptySection: "text", form: { ...characterReferences(source), hidden } };
}
