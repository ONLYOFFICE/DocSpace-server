// C# source → blocks: the API documentation that reaches the OpenAPI documents. XML doc comments
// (`///`: <summary>, <remarks>, <param>, <typeparam>, <returns>, <value>, <exception>, of actions, DTO
// properties and enum members) and the description strings of [SwaggerResponse(code, "…")].
// <see cref>, <see langword>, <paramref>, <typeparamref>, <c>, <code>, routes such as GET api/2.0/… and
// status codes and names in backticks go into ⟦ ⟧; <see href> and <a href> keep their text as prose and their address hidden.
// <example>, <inheritdoc>, <include> and <seealso> at the top of a comment never reach the judge, nor does
// commented-out code: an attribute or a /// line inside a comment or a string is no text.

import { protectInline, decodeEntities, hiddenIn, oneLine } from "./inline.mjs";
import { csharpForm, lexCsharp } from "../lib/csharp-lex.mjs";

const PROSE_ELEMENTS = new Set(["summary", "remarks", "param", "typeparam", "returns", "value", "exception"]);
const OPTS = { statusCodes: true };

function tokenize(xml) {
  const nodes = [];
  const re = /<!--[\s\S]*?-->|<!\[CDATA\[(?<cdata>[\s\S]*?)\]\]>|<(\/?)([A-Za-z][\w:-]*)((?:[^>"']|"[^"]*"|'[^']*')*?)(\/?)>|([^<]+)|</g;
  let m;
  while ((m = re.exec(xml))) {
    const [all, cdata, slash, tag, attrs, self, text] = m;
    if (all.startsWith("<!--")) continue; // not shown, and guarded by edits.mjs
    if (cdata !== undefined) nodes.push({ text: cdata.replace(/&/g, "&amp;").replace(/</g, "&lt;"), at: m.index });
    else if (text !== undefined || all === "<") nodes.push({ text: text ?? "<", at: m.index });
    else nodes.push({ close: !!slash, tag: tag.toLowerCase(), attrs, self: !!self, at: m.index });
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

// A link: its text, and its address hidden (shown when there is no text).
function linkParts(node) {
  const href = attr(node, "href");
  const inner = node.children.flatMap(inlineParts);
  if (href) return inner.length ? [...inner, { protect: href, hidden: true }] : [{ protect: href }];
  return inner;
}

// Text of a description: a name in backticks is a code span, on one line or wrapped, as Swagger UI shows it.
const textParts = (text) =>
  text
    .split(/(`[^`]+`)/)
    .flatMap((s, i) => (i % 2 ? [{ protect: oneLine(s.slice(1, -1)), markup: "code span" }] : s ? protectInline(s, OPTS) : []));

// Renders the inline content of an element into parts.
function inlineParts(node) {
  if (node.text !== undefined) return textParts(decodeEntities(node.text));
  switch (node.tag) {
    case "see":
    case "seealso": {
      // the text inside a reference is not shown, so it is guarded with the markup
      const name = ["cref", "langword"].find((a) => attr(node, a));
      if (name) return [{ protect: cref(attr(node, name)), markup: `<${node.tag} ${name}="${attr(node, name)}">${oneLine(textOf(node))}` }];
      return linkParts(node);
    }
    case "a":
      return linkParts(node);
    case "paramref":
    case "typeparamref":
      return [{ protect: attr(node, "name") ?? "", markup: `<${node.tag}>` }];
    case "c":
    case "code":
      return [{ protect: oneLine(textOf(node)), markup: `<${node.tag}>` }];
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

const NOT_A_NAME = new Set(["public", "private", "protected", "internal", "static", "async", "virtual", "override", "abstract", "sealed", "partial", "new", "extern", "unsafe", "readonly", "required", "ref", "const", "event", "delegate", "implicit", "explicit"]);

// The member a comment or an attribute belongs to: the name in the first declaration after `at`. `code` is the
// source without its comments, directives and literals (csharpAdapter).
function memberAfter(code, at) {
  const space = () => {
    while (at < code.length && /\s/.test(code[at])) at++;
  };
  // the attributes before the declaration
  for (space(); code[at] === "["; space()) {
    let depth = 0;
    do depth += code[at] === "[" ? 1 : code[at] === "]" ? -1 : 0;
    while (++at < code.length && depth > 0);
  }
  // the declaration to its body, its value or its end, without what stands in its brackets
  let head = "";
  let round = 0;
  let square = 0;
  let angle = 0;
  for (; at < code.length; at++) {
    const ch = code[at];
    if (ch === "(") head += round++ || square || angle ? "" : "(";
    else if (ch === ")") round--;
    else if (round) continue;
    else if (ch === "[") square++;
    else if (ch === "]") square--;
    else if (square) continue;
    else if (ch === "<") angle++;
    else if (ch === ">") angle--;
    else if (angle) continue;
    else if ("{};=,".includes(ch)) break;
    else head += ch;
  }
  if (/\boperator\b/.test(head)) return "operator";
  const type = /\b(?:class|record\s+struct|record\s+class|record|struct|interface|enum)\s+(\w+)/.exec(head.replace(/\bwhere\b[\s\S]*/, ""));
  if (type) return type[1];
  // "public (int a, string b) Pair": the bracket after a modifier is a tuple, not the parameters
  const method = [...head.matchAll(/(\w+)\s*\(/g)].find((m) => !NOT_A_NAME.has(m[1]));
  return method?.[1] ?? /(\w+)\W*$/.exec(head)?.[1] ?? "";
}

// The place of the [ that is open at `at`, or -1: of an attribute list, not of an array in it.
function openBracket(code, at) {
  let closed = 0;
  let i = at;
  while (--i >= 0) {
    if (code[i] === "]") closed++;
    else if (code[i] === "[" && closed-- === 0) break;
  }
  return i;
}

// The text of a string literal: its token of lexCsharp says how it is written.
function literalText(literal, { verbatim, raw }) {
  if (raw) return literal.slice(raw, -raw);
  if (verbatim) return literal.slice(2, -1).replace(/""/g, '"');
  return literal.slice(1, -1).replace(/\\(?:u([0-9a-fA-F]{4})|U([0-9a-fA-F]{8})|x([0-9a-fA-F]{1,4})|(.))/g, (m, u, U, x, c) => {
    if (c) return { n: "\n", t: "\t" }[c] ?? (/[0abefrv]/.test(c) ? "" : c);
    const code = parseInt(u ?? U ?? x, 16);
    return code > 0x10ffff ? m : String.fromCodePoint(code);
  });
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
    const member = memberAfter(code, i ? (lineBreaks[i - 1] ?? source.length) + 1 : 0);
    const xml = content.join("\n");
    const lineAt = (offset) => start + 1 + (xml.slice(0, offset).match(/\n/g) || []).length;
    for (const el of tokenize(xml).children) {
      if (!el.tag || !PROSE_ELEMENTS.has(el.tag)) continue;
      const name = attr(el, "name") ?? (attr(el, "cref") ? cref(attr(el, "cref")) : undefined);
      const sub = name ? `${el.tag} ${name}` : el.tag;
      for (const b of elementBlocks(el, sub, el.end ?? xml.length)) {
        blocks.push({ kind: "prose", sub: b.sub, section: member, top: member, line: lineAt(b.from), endLine: lineAt(b.to), parts: b.parts });
      }
    }
    i--;
  }

  const hidden = [];
  const described = new Set();
  const strings = new Map(lexed.tokens.filter((t) => t.kind === "string" && !t.interpolated).map((t) => [t.from, t]));
  for (const m of code.matchAll(/\bSwaggerResponse\s*\(([^,()"]+),\s*(?=")/g)) {
    const literal = strings.get(m.index + m[0].length);
    if (!literal) continue;
    const line = (source.slice(0, m.index).match(/\n/g) || []).length;
    const text = literalText(source.slice(literal.from, literal.to), literal);
    if (!text.trim()) continue;
    described.add(literal);
    hidden.push(...hiddenIn(text));
    const member = memberAfter(code, openBracket(code, m.index));
    blocks.push({
      kind: "prose",
      sub: `response ${m[1].replace(/\s+/g, "")}`,
      section: member,
      top: member,
      line: line + 1,
      endLine: line + 1 + (source.slice(m.index, literal.to).match(/\n/g) || []).length,
      parts: textParts(text),
    });
  }

  blocks.sort((a, b) => a.line - b.line);
  const form = csharpForm(source, lexed);
  // the comments, directives, strings and characters of the code: no text of the file, so an edit may not change them
  const kept = lexed.tokens.filter((t) => t.kind !== "doc" && !described.has(t)).map((t) => source.slice(t.from, t.to));
  return { blocks, extraTokens: [], emptySection: "file", form: { ...form, hidden: [...form.docs.flatMap(hiddenIn), ...hidden, ...kept] } };
}
