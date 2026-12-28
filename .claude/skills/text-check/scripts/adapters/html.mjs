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

// The attributes of a tag by name: { value, at, length, raw }, `at` the place of the attribute in `attrs`, `raw` the
// length of its value as written, at its end. The value is in quotes of either kind or in none; the first of two of one name counts.
function attributes(attrs) {
  const out = new Map();
  for (const m of attrs.matchAll(/([^\s"'>/=]+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'>]+)))?/g)) {
    const name = m[1].toLowerCase();
    if (!out.has(name)) out.set(name, { value: m[2] ?? m[3] ?? m[4] ?? "", at: m.index, length: m[0].length, raw: m[0].length - (m[0].match(/^[^=]*=\s*/)?.[0] ?? m[0]).length });
  }
  return out;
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
  // the place of each alt value in the source, with its quotes, and the source of every tag, without that
  // value; a plain emphasis tag is left out: an edit may add or take away a pair of them
  const alts = [];
  const tags = [];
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
    const tagSource = [toSource(m.index), toSource(re.lastIndex - 1) + 1];
    if (!/^<\/?(?:b|em|i|strong)\s*>$/i.test(m[0])) tags.push(source.slice(...tagSource));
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
      // an element with no closing tag, or with one that is cut off, goes to the end of the file
      const closed = end < 0 ? -1 : html.indexOf(">", end);
      re.lastIndex = closed < 0 ? html.length : closed + 1;
      hidden.push(oneLine(html.slice(m.index, re.lastIndex)));
      continue;
    }
    const named = attributes(attrs);
    const cls = (named.get("class")?.value ?? "").split(/\s+/).filter(Boolean);
    const node = { tag, cls, attrs: named, children: [], pos: toSource(m.index) };
    const alt = tag === "img" && named.get("alt");
    if (alt) {
      const from = m.index + 1 + rawTag.length + alt.at;
      node.alt = { text: decode(alt.value), pos: toSource(from), end: toSource(from + alt.length - 1) + 1 };
      if (alt.raw) {
        const value = toSource(from + alt.length - alt.raw);
        alts.push([value, node.alt.end]);
        tags[tags.length - 1] = source.slice(tagSource[0], value) + source.slice(node.alt.end, tagSource[1]);
      }
    }
    top.children.push(node);
    if (!VOID.has(tag) && !attrs.endsWith("/")) stack.push(node);
  }
  leftOpen(stack.slice(1));
  const { errors: broken, references, unknown } = characterReferences(html);
  Object.assign(root, { errors: [...errors, ...broken], references, unknown });
  root.hidden = hidden;
  // for edits.mjs: the alt values and their places, the file without them, and the tags without them
  root.alts = alts.map(([from, to]) => source.slice(from, to));
  root.aroundAlts = [0, ...alts.map(([, to]) => to)].map((from, i) => source.slice(from, alts[i]?.[0])).join("");
  root.altPlaces = alts;
  root.shape = tags;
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
    if (node.tag === "section") section = node.attrs.get("id")?.value ?? "";
    if (node.tag === "img") {
      if (node.alt?.text) {
        const b = open("alt", "img", undefined, node.alt);
        b.parts.push(node.alt.text);
        b.endLine = lineOf(node.alt.end - 1);
      }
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
    form: { errors: root.errors, references: root.references, unknown: root.unknown, hidden: root.hidden, alts: root.alts, aroundAlts: root.aroundAlts, shape: root.shape, altPlaces: root.altPlaces },
    template: usesTemplate(root),
    declaredLang: attributes(source.match(/<html(\s[^>]*)>/i)?.[1] ?? "").get("lang")?.value || undefined,
    inlineStyles: (source.match(/<[a-z][^>]*\sstyle\s*=/gi) || []).length,
  };
}
