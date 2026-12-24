// C# source → blocks: the API documentation that reaches the OpenAPI documents. XML doc comments
// (`///`: <summary>, <remarks>, <param>, <typeparam>, <returns>, <value>, <exception>, of actions, DTO
// properties and enum members) and the description strings of [SwaggerResponse(code, "…")].
// <see cref>, <see langword>, <paramref>, <typeparamref>, <c>, <code>, routes such as GET api/2.0/… and
// status codes go into ⟦ ⟧; <see href> keeps its text as prose and its address hidden.
// <example>, <inheritdoc>, <include> and <seealso> at the top of a comment never reach the judge, nor does
// commented-out code: an attribute or a /// line inside a comment or a string is no text.

import { protectInline, decodeEntities, hiddenIn } from "./inline.mjs";
import { csharpForm, lexCsharp } from "../lib/csharp-lex.mjs";

const PROSE_ELEMENTS = new Set(["summary", "remarks", "param", "typeparam", "returns", "value", "exception"]);
const OPTS = { statusCodes: true };

function tokenize(xml) {
  const nodes = [];
  const re = /<(\/?)([A-Za-z][\w:-]*)((?:[^>"']|"[^"]*"|'[^']*')*?)(\/?)>|([^<]+)|</g;
  let m;
  while ((m = re.exec(xml))) {
    if (m[5] !== undefined || m[0] === "<") nodes.push({ text: m[5] ?? "<", at: m.index });
    else nodes.push({ close: !!m[1], tag: m[2].toLowerCase(), attrs: m[3], self: !!m[4], at: m.index });
  }
  const root = { tag: "#root", children: [] };
  const stack = [root];
  for (const n of nodes) {
    const top = stack[stack.length - 1];
    if (n.text !== undefined) top.children.push(n);
    else if (n.close) {
      const i = stack.map((s) => s.tag).lastIndexOf(n.tag);
      if (i > 0) {
        // where the element's content ends: its closing tag (an element left open ends with its parent)
        stack[i].end = n.at;
        stack.length = i;
      }
    } else {
      const el = { tag: n.tag, attrs: n.attrs, children: [], at: n.at };
      top.children.push(el);
      if (!n.self && n.tag !== "br") stack.push(el);
    }
  }
  return root;
}

const attr = (el, name) => el.attrs?.match(new RegExp(`\\b${name}\\s*=\\s*"([^"]*)"`))?.[1] ?? el.attrs?.match(new RegExp(`\\b${name}\\s*=\\s*'([^']*)'`))?.[1];
const textOf = (n) => (n.text !== undefined ? decodeEntities(n.text) : n.children.map(textOf).join(""));
const cref = (s) => s.replace(/^[TMPFEN]:/, "");

// Renders the inline content of an element into parts.
function inlineParts(node) {
  if (node.text !== undefined) return protectInline(decodeEntities(node.text), OPTS);
  switch (node.tag) {
    case "see":
    case "seealso": {
      const c = attr(node, "cref") ?? attr(node, "langword");
      if (c) return [{ protect: cref(c) }];
      const href = attr(node, "href");
      const inner = node.children.flatMap(inlineParts);
      if (href) return inner.length ? [...inner, { protect: href, hidden: true }] : [{ protect: href }];
      return inner;
    }
    case "paramref":
    case "typeparamref":
      return [{ protect: attr(node, "name") ?? "" }];
    case "c":
    case "code":
      return [{ protect: textOf(node).replace(/\s+/g, " ").trim() }];
    case "br":
      return [" "];
    default:
      return node.children.flatMap(inlineParts);
  }
}

// Splits the content of a top-level element into blocks: <para> starts a new block, each <item> of a
// <list> is an [li].
function elementBlocks(el, sub, at) {
  const out = [];
  let parts = [];
  let start = el.at;
  const flush = (end) => {
    if (parts.some((p) => (typeof p === "string" ? p.trim() : true))) out.push({ sub, parts, from: start, to: end });
    parts = [];
  };
  for (const c of el.children) {
    if (c.tag === "para") {
      flush(c.at);
      out.push(...elementBlocks(c, sub, c.end ?? at));
      start = c.at;
    } else if (c.tag === "list") {
      flush(c.at);
      for (const item of c.children.filter((x) => x.tag === "item" || x.tag === "listheader")) {
        const term = item.children.find((x) => x.tag === "term");
        const desc = item.children.find((x) => x.tag === "description");
        const p = term && desc ? [...inlineParts(term), " — ", ...inlineParts(desc)] : item.children.flatMap(inlineParts);
        out.push({ sub: "li", parts: p, from: item.at, to: item.end ?? c.end ?? at });
      }
      start = c.at;
    } else {
      if (!parts.length && c.text !== undefined && !c.text.trim()) continue;
      if (!parts.length) start = c.at;
      parts.push(...inlineParts(c));
    }
  }
  flush(at);
  return out;
}

// The member a comment or an attribute belongs to: the first declaration below it.
function memberAfter(lines, i) {
  let depth = 0;
  for (; i < lines.length; i++) {
    const t = lines[i].trim();
    const bare = t.replace(/@?"(?:[^"\\]|\\.|"")*"/g, '""');
    if (depth > 0 || (t.startsWith("[") && !t.startsWith("[]"))) {
      for (const ch of bare) depth += ch === "[" ? 1 : ch === "]" ? -1 : 0;
      if (depth < 0) depth = 0;
      continue;
    }
    if (!t || t.startsWith("//") || t.startsWith("#")) continue;
    let m;
    if ((m = /\b(?:class|record|struct|interface|enum)\s+(\w+)/.exec(bare))) return m[1];
    if ((m = /(\w+)\s*(?:<[^>]*>)?\s*\(/.exec(bare))) return m[1];
    if ((m = /(\w+)\s*(?:\{|=>)/.exec(bare))) return m[1];
    if ((m = /^(\w+)\s*(?:=|,|$)/.exec(bare))) return m[1];
    if ((m = /(\w+)\s*[;=]/.exec(bare))) return m[1];
    return "";
  }
  return "";
}

// The text of a string literal: its token of lexCsharp says how it is written.
function literalText(literal, { verbatim, raw }) {
  if (raw) return literal.slice(raw, -raw);
  if (verbatim) return literal.slice(2, -1).replace(/""/g, '"');
  return literal.slice(1, -1).replace(/\\(u[0-9a-fA-F]{4}|.)/g, (m, c) =>
    c[0] === "u" && c.length === 5 ? String.fromCharCode(parseInt(c.slice(1), 16)) : { n: "\n", t: "\t", r: "", 0: "" }[c] ?? c,
  );
}

export function csharpAdapter(source) {
  const lines = source.split(/\r?\n/);
  const blocks = [];
  const lexed = lexCsharp(source);
  const lineBreaks = [...source.matchAll(/\n/g)].map((b) => b.index);
  const docLines = new Set();
  // the source with its comments as spaces and its literals as quotes, every character at its place
  let code = "";
  let line = 0;
  for (const t of lexed.tokens) {
    while (line < lineBreaks.length && lineBreaks[line] < t.from) line++;
    if (t.kind === "doc") docLines.add(line);
    code += source.slice(code.length, t.from) + (t.kind === "string" || t.kind === "char" ? '"' : " ").repeat(t.to - t.from);
  }
  code += source.slice(code.length);

  for (let i = 0; i < lines.length; i++) {
    if (!docLines.has(i)) continue;
    const start = i;
    const content = [];
    while (docLines.has(i)) {
      content.push(lines[i].replace(/^\s*\/\/\/ ?/, ""));
      i++;
    }
    const member = memberAfter(lines, i);
    const xml = content.join("\n");
    const lineAt = (offset) => start + 1 + (xml.slice(0, offset).match(/\n/g) || []).length;
    for (const el of tokenize(xml).children) {
      if (!el.tag || !PROSE_ELEMENTS.has(el.tag)) continue;
      const name = attr(el, "name") ?? (attr(el, "cref") ? cref(attr(el, "cref")) : undefined);
      const sub = name ? `${el.tag} ${name}` : el.tag;
      const end = xml.indexOf(`</${el.tag}`, el.at);
      for (const b of elementBlocks(el, sub, end < 0 ? xml.length : end)) {
        blocks.push({ kind: "prose", sub: b.sub, section: member, top: member, line: lineAt(b.from), endLine: lineAt(b.to), parts: b.parts });
      }
    }
    i--;
  }

  const hidden = [];
  const described = new Set();
  const strings = new Map(lexed.tokens.filter((t) => t.kind === "string" && !t.interpolated).map((t) => [t.from, t]));
  for (const m of code.matchAll(/\bSwaggerResponse\s*\(\s*([^,()"]+?)\s*,\s*(?=")/g)) {
    const literal = strings.get(m.index + m[0].length);
    if (!literal) continue;
    const line = (source.slice(0, m.index).match(/\n/g) || []).length;
    const text = literalText(source.slice(literal.from, literal.to), literal);
    if (!text.trim()) continue;
    described.add(literal);
    hidden.push(...hiddenIn(text));
    const member = memberAfter(lines, line);
    blocks.push({
      kind: "prose",
      sub: `response ${m[1].replace(/\s+/g, "")}`,
      section: member,
      top: member,
      line: line + 1,
      endLine: line + 1 + (source.slice(m.index, literal.to).match(/\n/g) || []).length,
      parts: protectInline(text, OPTS),
    });
  }

  blocks.sort((a, b) => a.line - b.line);
  const form = csharpForm(source, lexed);
  // the comments, directives, strings and characters of the code: no text of the file, so an edit may not change them
  const kept = lexed.tokens.filter((t) => t.kind !== "doc" && !described.has(t)).map((t) => source.slice(t.from, t.to));
  return { blocks, extraTokens: [], emptySection: "file", form: { ...form, hidden: [...form.docs.flatMap(hiddenIn), ...hidden, ...kept] } };
}
