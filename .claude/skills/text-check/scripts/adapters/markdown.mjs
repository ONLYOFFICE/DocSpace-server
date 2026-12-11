// Markdown → blocks. Headings, paragraphs, list items, block quotes and table cells; fenced and
// indented code (inside a list item too, its indentation counted from the item's content, and inside
// a quote, counted from after its ">"), front matter, HTML comments and link reference definitions
// never reach the judge.
// Inline: code spans and autolinks go into ⟦ ⟧; a link keeps its text as prose and its address as a
// hidden protected token; then the tokens of inline.mjs.

import { protectInline, decodeEntities } from "./inline.mjs";

const HTML_INLINE = new Set([
  "a", "abbr", "b", "br", "code", "del", "details", "div", "em", "i", "img", "ins", "kbd", "mark", "p",
  "q", "s", "small", "span", "strong", "sub", "summary", "sup", "u", "ul", "ol", "li", "hr", "table",
  "tr", "td", "th", "tbody", "thead", "pre", "blockquote", "h1", "h2", "h3", "h4", "h5", "h6", "picture",
  "source", "figure", "figcaption", "center", "font",
]);

const INLINE_RE = new RegExp(
  [
    String.raw`(?<code>(?<ticks>` + "`+" + String.raw`)(?<codeText>[\s\S]*?[^` + "`" + String.raw`])\k<ticks>(?!` + "`" + `))`,
    String.raw`(?<image>!\[(?<imageAlt>[^\]]*)\]\(\s*<?(?<imageUrl>[^)\s>]+)>?(?:\s+"[^"]*")?\s*\))`,
    String.raw`(?<link>\[(?<linkText>[^\]]+)\]\(\s*<?(?<linkUrl>[^)\s>]*)>?(?:\s+"[^"]*")?\s*\))`,
    String.raw`(?<refLink>\[(?<refText>[^\]]+)\]\[(?<refLabel>[^\]]*)\])`,
    String.raw`(?<autolink><(?<autoUrl>(?:https?|ftp|mailto):[^>\s]+)>)`,
    String.raw`(?<comment><!--[\s\S]*?-->)`,
    String.raw`(?<tag></?(?<tagName>[a-zA-Z][\w-]*)(?:\s[^<>]*)?/?>)`,
  ].join("|"),
  "g",
);

const ESCAPE = /\\([\\`*_{}\[\]()#+\-.!|>~<])/g;
const PRIVATE = 0xe000; // escaped characters are parked in the Private Use Area while emphasis is stripped

function plain(s) {
  return s
    .replace(/\*\*|__|~~/g, "")
    .replace(/(^|[^\w*])[*_](?=\S)/g, "$1")
    .replace(/(\S)[*_](?=[^\w*]|$)/g, "$1");
}

export function inlineMarkdown(text, options = {}) {
  const parked = [];
  text = text.replace(ESCAPE, (m, c) => {
    parked.push(c);
    return String.fromCharCode(PRIVATE + parked.length - 1);
  });
  const unpark = (s) => s.replace(/[\uE000-\uF8FF]/g, (c) => parked[c.charCodeAt(0) - PRIVATE] ?? c);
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
    if (g.tag && !HTML_INLINE.has(g.tagName.toLowerCase())) continue; // <name> is a placeholder
    pushText(text.slice(last, m.index));
    last = m.index + m[0].length;
    if (g.code) parts.push({ protect: unpark(g.codeText).replace(/\s+/g, " ").trim() });
    else if (g.image) {
      if (g.imageUrl) parts.push({ protect: unpark(g.imageUrl), hidden: true });
    } else if (g.link) {
      parts.push(...inlineMarkdown(unpark(g.linkText), options));
      if (g.linkUrl) parts.push({ protect: unpark(g.linkUrl), hidden: true });
    } else if (g.refLink) {
      // the label ties the link to its definition: guarded like an address, hidden like one
      parts.push(...inlineMarkdown(unpark(g.refText), options));
      parts.push({ protect: `[${(g.refLabel || g.refText).toLowerCase()}]`, hidden: true });
    }
    else if (g.autolink) parts.push({ protect: unpark(g.autoUrl) });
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
// [1] the marker, [2] the spaces after it (the item's text starts after them), [3] the text after a task box
const ITEM = /^(\s*(?:[-*+]|\d{1,9}[.)]))(\s+)(?:\[[ xX]\]\s+)?(.*)$/;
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

const cells = (line) =>
  line
    .trim()
    .replace(/^\|/, "")
    .replace(/(?<!\\)\|$/, "")
    .split(/(?<!\\)\|/)
    .map((c) => c.trim());

// options: lineOffset (the source line of the first line, minus one), section / top (fixed, for
// OpenAPI descriptions), sub (the tag of a paragraph, "p" by default), statusCodes (inline.mjs)
export function markdownAdapter(source, options = {}) {
  const { lineOffset = 0, statusCodes = false } = options;
  const fixedSection = options.section;
  const lines = source.split(/\r?\n/);
  const slug = slugger();
  const raw = []; // { kind, sub, section, level?, line, endLine, text[] }
  const extraTokens = [];
  let section = fixedSection ?? "";
  let cur = null; // the open paragraph, list item or quote
  let prevBlank = true;
  // the columns the text of each open list item starts at, outer to inner; a line that starts a block
  // left of an item's text ends that item
  const items = [];
  const endItemsRightOf = (column) => {
    while (items.length && items[items.length - 1] > column) items.pop();
  };

  const close = () => (cur = null);
  const open = (kind, sub, i, text) => {
    cur = { kind, sub, section, line: i + 1 + lineOffset, endLine: i + 1 + lineOffset, text: [text] };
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
      heading(m[1].length, m[2] ?? "", i);
      endItemsRightOf(indentOf(line));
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
    // CommonMark: a numbered item interrupts a paragraph only when its number is 1, so a wrapped line
    // that starts with "401." stays part of the sentence
    const inParagraph = cur && cur.kind === "prose" && cur.sub === (options.sub ?? "p");
    if ((m = ITEM.exec(line)) && !(inParagraph && /^\s*\d/.test(line) && !/^\s*0*1[.)]/.test(line))) {
      close();
      // a sibling or an outer item ends the items whose text starts right of its marker
      endItemsRightOf(indentOf(line));
      const marker = columnAfter(m[1]);
      if (columnAfter(m[1] + m[2]) - marker >= 5) {
        // CommonMark: five spaces or more after the marker start indented code; the item's text column
        // is one space after the marker, and the lines indented 4 from there are code too
        items.push(marker + 1);
        continue;
      }
      open("prose", "li", i, m[3]);
      // the column the item's text starts at: the marker and the spaces after it, not a task box
      items.push(columnAfter(m[1] + m[2]));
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
      const quoted = markdownAdapter(inner.join("\n"), { lineOffset: i + lineOffset, section, top: "", sub: "blockquote", statusCodes });
      for (const b of quoted.blocks) raw.push({ ...b, quoted: true });
      extraTokens.push(...quoted.extraTokens);
      i = k - 1;
      continue;
    }
    if (HTML_LINE.test(line)) {
      close();
      endItemsRightOf(indentOf(line));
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
    if (b.quoted) return { kind: b.kind, sub: b.sub, section: b.section, top, line: b.line, endLine: b.endLine, parts: b.parts };
    if (options.top === undefined && b.kind === "heading" && b.level <= splitLevel) top = b.section;
    return {
      kind: b.kind,
      sub: b.sub,
      section: b.section,
      top,
      line: b.line,
      endLine: b.endLine,
      parts: inlineMarkdown(b.text.join(" "), { statusCodes }),
    };
  });
  return { blocks, extraTokens, emptySection: "text" };
}
