// OpenAPI document (JSON or YAML) → blocks: every `summary` and `description`. A summary is a short
// label ([heading], outside the prose metrics); a description is CommonMark and goes through the
// Markdown adapter. The section of a block is its operation (`GET /api/2.0/files`) or its component
// (`schema FileDto`); the text is split for the judge by operation. The document is
// generated, so the skill reports on it and never edits it.
//
// YAML is read by a line-based extractor of summary and description values (plain, quoted and block
// scalars), not a full YAML parser: Node has none built in and the skill installs nothing. Not read right: a
// value on the line after its key, an indentation indicator (|2), anchors and aliases, flow maps
// ({ description: … }).

import { markdownAdapter, inlineMarkdown } from "./markdown.mjs";

const VERBS = new Set(["get", "put", "post", "delete", "options", "head", "patch", "trace"]);
const OPTS = { statusCodes: true };

export function isOpenApi(source) {
  return /^\s*\{[\s\S]{0,400}?"(?:openapi|swagger)"\s*:/.test(source) || /^(?:openapi|swagger)\s*:/m.test(source.slice(0, 4000));
}

function sectionOf(path) {
  if (path[0] === "paths" && path.length > 1) {
    const verb = path[2];
    return verb && VERBS.has(verb) ? `${verb.toUpperCase()} ${path[1]}` : path[1];
  }
  if (path[0] === "components" && path.length > 2) {
    const kind = { schemas: "schema", parameters: "parameter", responses: "response", requestBodies: "request body", securitySchemes: "security scheme" }[path[1]] ?? path[1];
    return `${kind} ${path[2]}`;
  }
  if (path[0] === "webhooks" && path.length > 1) return `webhook ${path[1]}`;
  return path[0] ?? "";
}

function subOf(path, names) {
  for (let i = path.length - 1; i >= 0; i--) {
    if (path[i] === "properties" && path[i + 1] !== undefined) return `property ${path[i + 1]}`;
    if (path[i] === "responses" && path[i + 1] !== undefined && /^\d|default/.test(path[i + 1])) return `response ${path[i + 1]}`;
    if (path[i] === "parameters") return names?.param ? `param ${names.param}` : "param";
    if (path[i] === "requestBody") return "request body";
  }
  return "description";
}

function toBlocks(entries) {
  const blocks = [];
  for (const e of entries) {
    const section = sectionOf(e.path);
    if (e.key === "summary") {
      blocks.push({ kind: "heading", sub: "summary", section, top: section, line: e.line, endLine: e.line, parts: inlineMarkdown(e.value.replace(/\s+/g, " "), OPTS) });
      continue;
    }
    const { blocks: inner } = markdownAdapter(e.value, { section, top: section, sub: subOf(e.path, e.names), lineOffset: (e.line ?? 1) - 1, statusCodes: true });
    for (const b of inner) {
      // A JSON string is one line of the file, whatever line breaks its value holds.
      if (e.line == null || e.oneLine) b.line = b.endLine = e.line ?? null;
      blocks.push(b);
    }
  }
  return blocks;
}

// --- JSON ---------------------------------------------------------------------------------------

// The line of every string `summary` and `description` value, by its path joined with "\0". One pass
// over the source: searching for the value's text would find an equal text earlier in the file, and
// the walk below visits integer-like keys ("200") in ascending order, not in the order of the file.
function jsonValueLines(source) {
  const lines = new Map();
  let i = 0;
  let line = 1;
  const skip = () => {
    for (; i < source.length && /[\s\uFEFF]/.test(source[i]); i++) if (source[i] === "\n") line++;
  };
  // A JSON string has no raw line break, so reading one never moves `line`.
  const string = () => {
    const start = i++;
    for (; source[i] !== '"'; i++) if (source[i] === "\\") i++;
    i++;
    return JSON.parse(source.slice(start, i));
  };
  const value = (path) => {
    skip();
    const c = source[i];
    if (c === "{" || c === "[") {
      const object = c === "{";
      i++;
      for (let n = 0; ; n++) {
        skip();
        if (source[i] === (object ? "}" : "]")) break;
        let key = String(n);
        if (object) {
          key = string();
          skip();
          i++; // the colon
          skip();
          if ((key === "summary" || key === "description") && source[i] === '"') lines.set([...path, key].join("\0"), line);
        }
        value([...path, key]);
        skip();
        if (source[i] === ",") i++;
      }
      i++;
    } else if (c === '"') string();
    else while (i < source.length && !/[\s,\]}]/.test(source[i])) i++;
  };
  value([]);
  return lines;
}

function jsonEntries(source) {
  const doc = JSON.parse(source.replace(/^\uFEFF/, ""));
  const lines = jsonValueLines(source);
  const entries = [];
  const walk = (node, path, names) => {
    if (Array.isArray(node)) {
      node.forEach((v, i) => walk(v, [...path, String(i)], names));
      return;
    }
    if (!node || typeof node !== "object") return;
    const here = path[path.length - 2] === "parameters" && typeof node.name === "string" ? { ...names, param: node.name } : names;
    for (const [k, v] of Object.entries(node)) {
      if ((k === "summary" || k === "description") && typeof v === "string") {
        entries.push({ path, key: k, value: v, line: lines.get([...path, k].join("\0")) ?? null, oneLine: true, names: here });
      } else walk(v, [...path, k], here);
    }
  };
  walk(doc, [], {});
  return entries;
}

// --- YAML ---------------------------------------------------------------------------------------

const KEY = /^("(?:[^"\\]|\\.)*"|'(?:[^']|'')*'|[^\s#'"\-?:][^:#]*?|-[^\s][^:#]*?)\s*:(?:\s+(.*))?$/;

const indentOf = (l) => l.match(/^ */)[0].length;
const unquoteKey = (k) =>
  k[0] === '"' ? k.slice(1, -1).replace(/\\(.)/g, "$1") : k[0] === "'" ? k.slice(1, -1).replace(/''/g, "'") : k.trim();

function unescapeDouble(s) {
  return s.replace(/\\(x[0-9a-fA-F]{2}|u[0-9a-fA-F]{4}|U[0-9a-fA-F]{8}|.)/g, (m, c) => {
    if (/^[xuU]/.test(c) && c.length > 1) return String.fromCodePoint(parseInt(c.slice(1), 16));
    return { n: "\n", t: "\t", r: "\r", 0: "\0", " ": " ", "/": "/", '"': '"', "\\": "\\", N: "\u0085", _: "\u00A0" }[c] ?? c;
  });
}

// Folds the lines of a flow scalar: a single line break becomes a space, an empty line a newline.
function foldFlow(lines) {
  let out = "";
  let pendingBreaks = 0;
  lines.forEach((l, k) => {
    const t = k === 0 ? l.trimEnd() : l.trim();
    if (!t) {
      pendingBreaks++;
      return;
    }
    if (out) out += pendingBreaks ? "\n".repeat(pendingBreaks) : " ";
    pendingBreaks = 0;
    out += t;
  });
  return out;
}

// The index of the quote that closes a flow scalar opened by `q`, or -1: a backslash escapes the next
// character in a double-quoted scalar, a doubled quote is a quote in a single-quoted one.
function closingQuote(s, q) {
  for (let k = 0; k < s.length; k++) {
    if (q === '"' && s[k] === "\\") k++;
    else if (s[k] === q) {
      if (q === "'" && s[k + 1] === "'") k++;
      else return k;
    }
  }
  return -1;
}

// Reads the scalar that starts on line i after `key:` → { text, end } (end: the last line it uses).
function readScalar(lines, i, keyIndent, value) {
  if (/^[|>]/.test(value)) {
    const literal = value[0] === "|";
    const body = [];
    let end = i;
    let blockIndent = null;
    for (let k = i + 1; k < lines.length; k++) {
      const l = lines[k];
      if (l.trim() && indentOf(l) <= keyIndent) break;
      if (l.trim() && blockIndent === null) blockIndent = indentOf(l);
      body.push(l);
      end = k;
    }
    while (body.length && !body[body.length - 1].trim()) {
      body.pop();
      end--;
    }
    const stripped = body.map((l) => l.slice(blockIndent ?? 0));
    if (literal) return { text: stripped.join("\n"), end };
    let text = "";
    stripped.forEach((l, k) => {
      if (k === 0) text = l;
      else if (!l.trim()) text += "\n";
      else text += text.endsWith("\n") || /^\s/.test(l) ? l : " " + l;
    });
    return { text, end };
  }
  if (value[0] === '"' || value[0] === "'") {
    const q = value[0];
    const collected = [value.slice(1)];
    let end = i;
    while (closingQuote(collected.join("\n"), q) < 0 && end + 1 < lines.length) collected.push(lines[++end]);
    const joined = collected.join("\n");
    const close = closingQuote(joined, q);
    let inner = joined.slice(0, close < 0 ? joined.length : close);
    if (q === '"') {
      inner = inner.replace(/\\\n\s*/g, "");
      return { text: unescapeDouble(foldFlow(inner.split("\n"))), end };
    }
    return { text: foldFlow(inner.split("\n")).replace(/''/g, "'"), end };
  }
  const collected = [value.replace(/\s+#.*$/, "")];
  let end = i;
  for (let k = i + 1; k < lines.length; k++) {
    const l = lines[k];
    if (l.trim() && indentOf(l) <= keyIndent) break;
    if (l.trim() && KEY.test(l.trim())) break;
    collected.push(l);
    end = k;
  }
  while (collected.length > 1 && !collected[collected.length - 1].trim()) {
    collected.pop();
    end--;
  }
  return { text: foldFlow(collected), end };
}

function yamlEntries(source) {
  const lines = source.replace(/^\uFEFF/, "").split(/\r?\n/);
  // { indent, key, param? }: a child of `parameters` (a list item, or a named one of `components`) has
  // `param` = { name }, filled when its `name:` is read
  const stack = [];
  const frame = (indent, key) => (stack[stack.length - 1]?.key === "parameters" ? { indent, key, param: {} } : { indent, key });
  const entries = [];
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    if (!line.trim() || /^\s*#/.test(line) || /^(?:---|\.\.\.)\s*$/.test(line)) continue;
    let indent = indentOf(line);
    let rest = line.slice(indent);
    while (/^-(?:\s|$)/.test(rest)) {
      while (stack.length && stack[stack.length - 1].indent >= indent) stack.pop();
      stack.push(frame(indent, "[]"));
      const after = rest.slice(1);
      const gap = after.match(/^ */)[0].length;
      indent += 1 + gap;
      rest = after.slice(gap);
    }
    while (stack.length && stack[stack.length - 1].indent >= indent) stack.pop();
    const m = KEY.exec(rest);
    if (!m) continue;
    const key = unquoteKey(m[1]);
    const value = (m[2] ?? "").trim();
    if (!value || /^[&!][^\s]*$/.test(value)) {
      stack.push(frame(indent, key));
      continue;
    }
    const path = stack.map((s) => s.key);
    const top = stack[stack.length - 1];
    if (key === "summary" || key === "description") {
      const { text, end } = readScalar(lines, i, indent, value);
      // the innermost parameter: `name:` may come after the description, so it is read at the end
      const param = stack.findLast((s) => s.param)?.param;
      entries.push({ path, key, value: text, line: i + 1, param });
      i = end;
    } else if (key === "name" && top?.param) {
      const { text, end } = readScalar(lines, i, indent, value);
      top.param.name = text;
      i = end;
    } else if (/^[|>]/.test(value) || ((value[0] === '"' || value[0] === "'") && closingQuote(value.slice(1), value[0]) < 0)) {
      i = readScalar(lines, i, indent, value).end;
    }
  }
  return entries.map(({ param, ...e }) => ({ ...e, names: param?.name ? { param: param.name } : {} }));
}

export function openapiAdapter(source) {
  const json = /^\s*[{[]/.test(source.replace(/^\uFEFF/, ""));
  const entries = json ? jsonEntries(source) : yamlEntries(source);
  return { blocks: toBlocks(entries), extraTokens: [], emptySection: "document" };
}
