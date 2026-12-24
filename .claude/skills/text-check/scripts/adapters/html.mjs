// HTML → blocks. A port of the parser of the onboard skill's naturalness.mjs (client repository), kept
// in step with it so that an onboard page gives the same blocks, the same plain text and the same
// protected tokens. Two additions, neither of which the onboard template uses: source lines
// for the --map output and edits.mjs, and <label> as a short label like <button>.

import { characterReferences, decodeEntities as decode, oneLine } from "./inline.mjs";

const VOID = new Set(["img", "br", "hr", "meta", "link", "input", "source", "wbr", "col", "area"]);
const SKIP_TAGS = new Set(["style", "script", "svg", "head", "title", "nav", "noscript", "template", "footer"]);
const LABEL_CLS = ["fact", "role-tag", "pill", "actor", "kicker", "sec-num", "bar", "who", "row-title", "t", "d", "dot", "ar", "toc-title"];
const PROSE_TAGS = new Set(["p", "li", "figcaption", "td", "th", "dd", "dt", "blockquote"]);
const PROSE_CLS = ["callout", "note", "panel-intro", "sub", "lead"];
const PROTECT_CLS = ["ui", "ui-text"];
const PROTECT_TAGS = new Set(["code", "kbd"]);
const INLINE = new Set(["a", "b", "strong", "em", "i", "u", "span", "sup", "sub", "mark", "abbr", "q", "s", "br", "time", "code", "kbd"]);
const LABEL_TAGS = new Set(["button", "label"]);

// Classes only the onboard template carries. A page with one of them is an onboard page: the template's
// structure rules apply to it (callout, caption, loose paragraphs) and its type is explainer.
export const TEMPLATE_MARKERS = ["callout", "panel-intro", "kicker", "sec-num", "role-tag", "toc-title"];

function lineIndex(text) {
  const starts = [0];
  for (let i = 0; i < text.length; i++) if (text[i] === "\n") starts.push(i + 1);
  return (pos) => {
    let lo = 0, hi = starts.length - 1;
    while (lo < hi) {
      const mid = (lo + hi + 1) >> 1;
      if (starts[mid] <= pos) lo = mid;
      else hi = mid - 1;
    }
    return lo + 1;
  };
}

function parse(source) {
  // The comments and declarations are removed as naturalness.mjs removes them; `shift` maps a
  // position in the stripped text back to the source, for the line numbers.
  const removed = [];
  const hidden = [];
  let html = "";
  let last = 0;
  for (const m of source.matchAll(/<!--[\s\S]*?-->/g)) {
    html += source.slice(last, m.index);
    removed.push([html.length, m[0].length]);
    hidden.push(oneLine(m[0]));
    last = m.index + m[0].length;
  }
  html += source.slice(last);
  const stripped = html;
  html = "";
  last = 0;
  const removed2 = [];
  for (const m of stripped.matchAll(/<![^>]*>|<\?[^>]*>/g)) {
    html += stripped.slice(last, m.index);
    removed2.push([html.length, m[0].length]);
    hidden.push(oneLine(m[0]));
    last = m.index + m[0].length;
  }
  html += stripped.slice(last);
  const back = (list) => (pos) => {
    let p = pos;
    for (const [at, len] of list) if (at <= pos) p += len;
    return p;
  };
  const toSource = (pos) => back(removed)(back(removed2)(pos));

  const root = { tag: "#root", cls: [], children: [] };
  const stack = [root];
  // tags without their pair, for edits.mjs: an omitted </p> is one of them, before an edit and after it
  const errors = [];
  const leftOpen = (nodes) => nodes.forEach((n) => errors.push(`<${n.tag}> is not closed`));
  const re = /<(\/?)([a-zA-Z][\w-]*)((?:[^>"']|"[^"]*"|'[^']*')*)>|([^<]+)|</g;
  let m;
  while ((m = re.exec(html))) {
    const top = stack[stack.length - 1];
    if (m[4] !== undefined || m[0] === "<") {
      // end: the source offset after the last character of the text that is not white space, so a
      // comment after the text is left out (one inside it is in)
      const raw = m[4] ?? "<";
      if (m[4] === undefined && /[a-zA-Z/]/.test(html[re.lastIndex] ?? "")) errors.push("a < that starts no whole tag");
      const tail = Math.max(raw.trimEnd().length, 1);
      top.children.push({ text: decode(raw), pos: toSource(m.index), end: toSource(m.index + tail - 1) + 1 });
      continue;
    }
    const [, close, rawTag, attrs] = m;
    const tag = rawTag.toLowerCase();
    if (close) {
      const i = stack.map((n) => n.tag).lastIndexOf(tag);
      if (i > 0) {
        leftOpen(stack.slice(i + 1));
        stack.length = i;
      } else errors.push(`</${tag}> closes nothing`);
      continue;
    }
    if (SKIP_TAGS.has(tag) && !attrs.endsWith("/")) {
      const end = html.toLowerCase().indexOf(`</${tag}`, re.lastIndex);
      re.lastIndex = end < 0 ? html.length : html.indexOf(">", end) + 1;
      hidden.push(oneLine(html.slice(m.index, re.lastIndex)));
      continue;
    }
    const cls = (attrs.match(/class\s*=\s*"([^"]*)"/)?.[1] ?? "").split(/\s+/).filter(Boolean);
    const node = { tag, cls, attrs, children: [], pos: toSource(m.index) };
    top.children.push(node);
    if (!VOID.has(tag) && !attrs.endsWith("/")) stack.push(node);
  }
  leftOpen(stack.slice(1));
  const { errors: broken, references, unknown } = characterReferences(html);
  Object.assign(root, { errors: [...errors, ...broken], references, unknown });
  root.hidden = hidden;
  return root;
}

const textOf = (n) => (n.text !== undefined ? n.text : n.children.map(textOf).join(""));
const has = (n, list) => n.cls?.some((c) => list.includes(c));

// What the parser removes from the text: comments and declarations.
const REMOVED = /<!--[\s\S]*?-->|<![^>]*>|<\?[^>]*>/g;

function blocksOf(root, lineOf, source) {
  const blocks = [];
  // The lines that hold a block's text (textLines, lib/blocks.mjs): each run of text between the
  // comments in it, from its first character to its last. A comment or a tag on a line of its own is
  // not among them.
  const holds = (b, from, to) => {
    b.textLines ??= new Set();
    const seg = source.slice(from, to);
    const runs = [];
    let last = 0;
    for (const m of seg.matchAll(REMOVED)) {
      runs.push([last, m.index]);
      last = m.index + m[0].length;
    }
    runs.push([last, seg.length]);
    for (const [a, z] of runs) {
      const s = seg.slice(a, z);
      const i = s.search(/\S/);
      if (i < 0) continue;
      const lastChar = from + a + s.trimEnd().length - 1;
      for (let l = lineOf(from + a + i); l <= lineOf(lastChar); l++) b.textLines.add(l);
    }
  };
  let section = "";
  // `node` is passed exactly where naturalness.mjs passes it (direct and lead depend on it); `at` is
  // the source position for the line number only.
  const open = (kind, sub, node, at = node) => {
    const b = { kind, sub, section, parts: [], direct: node?.parentTag === "section" };
    if (at?.pos !== undefined) b.line = lineOf(at.pos);
    const first = node?.children.find((c) => c.text === undefined || c.text.trim());
    if (first && (first.tag === "b" || first.tag === "strong")) b.lead = textOf(first).trim();
    blocks.push(b);
    return b;
  };
  function walk(node, block, parentTag) {
    if (node.text !== undefined) {
      if (!node.text.trim()) {
        block?.parts.push(" ");
        return;
      }
      const b = block ?? open("prose", "loose", undefined, node);
      b.parts.push(node.text);
      b.endLine = lineOf(node.end - 1);
      holds(b, node.pos, node.end);
      return;
    }
    node.parentTag = parentTag;
    if (has(node, ["toc"])) return;
    if (node.tag === "section") section = node.attrs.match(/id\s*=\s*"([^"]*)"/)?.[1] ?? "";
    if (node.tag === "img") {
      const alt = node.attrs.match(/alt\s*=\s*"([^"]*)"/)?.[1] ?? "";
      if (alt) open("alt", "img", undefined, node).parts.push(decode(alt));
      return;
    }
    if (has(node, PROTECT_CLS) || PROTECT_TAGS.has(node.tag)) {
      const b = block ?? open("prose", "loose", undefined, node);
      b.parts.push({ protect: textOf(node).replace(/\s+/g, " ").trim() });
      // the token's text is the block's: every line it is on, as for the text around it
      const texts = (n) => (n.text !== undefined ? [n] : n.children.flatMap(texts));
      for (const t of texts(node)) {
        holds(b, t.pos, t.end);
        b.endLine = Math.max(b.endLine ?? b.line ?? 0, lineOf(t.end - 1));
      }
      return;
    }
    let own = block;
    if (/^h[1-6]$/.test(node.tag)) own = open("heading", node.tag, node);
    else if (has(node, LABEL_CLS) || LABEL_TAGS.has(node.tag) || (node.tag === "small" && parentTag !== "div-fbody"))
      own = open("label", node.cls[0] || node.tag, node);
    else if (has(node, PROSE_CLS) || PROSE_TAGS.has(node.tag))
      own = open("prose", PROSE_CLS.find((c) => node.cls.includes(c)) || { figcaption: "caption", td: "cell", th: "cell" }[node.tag] || node.tag, node);
    else if (!block && node.tag !== "#root" && node.children.some((c) => c.text?.trim())) own = open("prose", "loose", node);
    const tagKey = node.tag === "div" && node.cls.includes("fbody") ? "div-fbody" : node.tag;
    const loose = own && own !== block && own.sub === "loose";
    for (const c of node.children) walk(c, loose && c.text === undefined && !INLINE.has(c.tag) ? null : own, tagKey);
  }
  walk(root, null, "");
  for (const b of blocks) b.top = b.section;
  return blocks;
}

function usesTemplate(root) {
  const seen = (n) => has(n, TEMPLATE_MARKERS) || (n.children || []).some(seen);
  return seen(root);
}

export function htmlAdapter(source) {
  const root = parse(source);
  const blocks = blocksOf(root, lineIndex(source), source);
  return {
    blocks,
    extraTokens: [],
    emptySection: "hero",
    form: { errors: root.errors, references: root.references, unknown: root.unknown, hidden: root.hidden },
    template: usesTemplate(root),
    declaredLang: (source.match(/<html[^>]*\slang\s*=\s*"([^"]+)"/i) || [])[1],
    inlineStyles: (source.match(/<[a-z][^>]*\sstyle\s*=/gi) || []).length,
  };
}
