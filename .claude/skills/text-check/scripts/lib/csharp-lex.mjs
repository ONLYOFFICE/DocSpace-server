// The parts of C# source that are not code: comments, doc comments, strings and characters. The .cs
// adapter reads its texts from them, so commented-out code is no text and a // inside a string starts no
// comment; edits.mjs compares the form of the file by them (csharpForm).

const NEWLINE = /[\r\n\u0085\u2028\u2029]/;
const ESCAPED = /\\(?:['"\\0abefnrtv]|u[0-9a-fA-F]{4}|U[0-9a-fA-F]{8}|x[0-9a-fA-F]{1,4})/y;

const matchAt = (re, s, i) => {
  re.lastIndex = i;
  return re.exec(s);
};

// source → { tokens: [{ kind, from, to, … }], errors }, in the order of the source. kind: "doc" (a line
// that starts with exactly three slashes), "comment", "string" (interpolated, verbatim, raw: how it is
// written; the strings inside its holes belong to it), "char", "directive" (#if, #region …, whose text
// is no code). errors: what the compiler would refuse, without positions.
export function lexCsharp(source) {
  const tokens = [];
  const errors = [];
  const lineEnd = (i) => {
    while (i < source.length && !NEWLINE.test(source[i])) i++;
    return i;
  };
  const blockCommentEnd = (i) => {
    const end = source.indexOf("*/", i + 2);
    if (end < 0) errors.push("a /* comment is not closed");
    return end < 0 ? source.length : end + 2;
  };
  const escapeEnd = (i) => {
    const m = matchAt(ESCAPED, source, i);
    if (m) return i + m[0].length;
    errors.push(`${source.slice(i, i + 2).trim()} is no escape sequence`);
    return i + (NEWLINE.test(source[i + 1] ?? "\n") ? 1 : 2);
  };
  const charEnd = (i) => {
    for (i++; i < source.length && !NEWLINE.test(source[i]); )
      if (source[i] === "'") return i + 1;
      else i = source[i] === "\\" ? escapeEnd(i) : i + 1;
    errors.push("a character literal is not closed");
    return i;
  };
  const runAt = (i, ch) => {
    let n = 0;
    while (source[i + n] === ch) n++;
    return n;
  };
  // The text of a raw string of several lines: its closing quotes stand on a line of their own, and every
  // line of the text starts with the white space before them.
  const rawLines = (text) => {
    const lines = text.split(/\r\n|[\r\n\u0085\u2028\u2029]/).slice(1);
    const indent = lines.pop() ?? "";
    if (indent.trim()) errors.push("the closing quotes of a raw string literal are not on a line of their own");
    else if (!lines.length) errors.push("a raw string literal of several lines holds no line");
    else if (lines.some((l) => !(l.trim() ? l.startsWith(indent) : l.startsWith(indent) || indent.startsWith(l)))) errors.push("a line of a raw string literal starts left of its closing quotes");
  };
  const STRING = /(?:\$+@?|@\$?)?"/y;
  // The string that starts at i, or null: { to, interpolated, verbatim, raw }.
  const stringAt = (i) => {
    const m = matchAt(STRING, source, i);
    if (!m) return null;
    const dollars = (m[0].match(/\$/g) || []).length;
    const verbatim = m[0].includes("@");
    const start = i + m[0].length - 1;
    const quotes = runAt(start, '"');
    const raw = !verbatim && quotes >= 3;
    const token = { interpolated: dollars > 0, verbatim, raw: raw ? quotes : 0 };
    let k = start + (raw ? quotes : 1);
    // a raw string whose text starts on the line of its quotes ends on that line
    const oneLine = !verbatim && !(raw && !source.slice(k, lineEnd(k)).trim());
    while (k < source.length) {
      const ch = source[k];
      if (oneLine && NEWLINE.test(ch)) break;
      if (ch === '"') {
        const n = runAt(k, '"');
        if (raw && n >= quotes) {
          if (n > quotes) errors.push("a raw string literal holds as many quotes in a row as it starts with");
          if (!oneLine) rawLines(source.slice(start + quotes, k));
          return { ...token, to: k + n };
        }
        if (raw) k += n;
        else if (verbatim && n > 1) k += 2;
        else return { ...token, to: k + 1 };
      } else if (ch === "\\" && !raw && !verbatim) k = escapeEnd(k);
      else if (ch === "{" && dollars) {
        const n = runAt(k, "{");
        // $"{{" is a brace; in a raw string as many braces as dollars open a hole
        if (raw ? n >= dollars : n % 2) k = holeEnd(k + n, raw ? dollars : 1);
        else k += n;
      } else k++;
    }
    errors.push("a string literal is not closed");
    return { ...token, to: k };
  };
  // The end of an interpolation hole whose code starts at i, past its closing braces.
  const holeEnd = (i, braces) => {
    let depth = 0;
    while (i < source.length) {
      const s = stringAt(i);
      if (s) i = s.to;
      else if (source[i] === "'") i = charEnd(i);
      else if (source.startsWith("/*", i)) i = blockCommentEnd(i);
      else if (source.startsWith("::", i)) i += 2;
      else if (!depth && source[i] === ":") {
        // a format clause: text up to the closing brace
        while (i < source.length && source[i] !== "}" && !NEWLINE.test(source[i])) i++;
        if (source[i] !== "}") break;
      } else if (!depth && source[i] === "}") return i + braces;
      else {
        if ("([{".includes(source[i])) depth++;
        else if (")]}".includes(source[i])) depth--;
        i++;
      }
    }
    errors.push("an interpolation is not closed");
    return i;
  };

  let atLineStart = true;
  for (let i = 0; i < source.length; ) {
    const ch = source[i];
    const add = (kind, to, more = {}) => {
      tokens.push({ kind, from: i, ...more, to });
      i = to;
      atLineStart = false;
    };
    let s;
    if (NEWLINE.test(ch)) {
      atLineStart = true;
      i++;
    } else if (/\s/.test(ch)) i++;
    else if (atLineStart && ch === "#") add("directive", lineEnd(i));
    else if (source.startsWith("//", i)) add(atLineStart && runAt(i, "/") === 3 ? "doc" : "comment", lineEnd(i));
    else if (source.startsWith("/*", i)) add("comment", blockCommentEnd(i));
    else if (ch === "'") add("char", charEnd(i));
    else if ((s = stringAt(i))) add("string", s.to, s);
    else {
      atLineStart = false;
      i++;
    }
  }
  return { tokens, errors };
}

const ENTITY = /&(?:amp|lt|gt|quot|apos|#(\d+)|#x([0-9a-fA-F]+));/y;
const OPEN = /<([\p{L}_][\p{L}\p{N}_:.-]*)((?:\s+[\p{L}_][\p{L}\p{N}_:.-]*\s*=\s*(?:"[^"<]*"|'[^'<]*'))*)\s*(\/?)>/uy;
const CLOSE = /<\/([\p{L}_][\p{L}\p{N}_:.-]*)\s*>/uy;
const isXmlChar = (cp) => cp === 9 || cp === 10 || cp === 13 || (cp >= 0x20 && cp <= 0xd7ff) || (cp >= 0xe000 && cp <= 0xfffd) || (cp >= 0x10000 && cp <= 0x10ffff);

// What makes the text of a doc comment something else than XML: one entry per place.
export function docErrors(xml) {
  const errors = [];
  const open = [];
  const entity = (s, i) => {
    const m = matchAt(ENTITY, s, i);
    const code = m && (m[1] ? Number(m[1]) : m[2] ? parseInt(m[2], 16) : 32);
    if (!m || !isXmlChar(code)) errors.push("an & that starts no XML entity (write &amp;)");
  };
  for (let i = 0; i < xml.length; ) {
    const section = [["<!--", "-->"], ["<![CDATA[", "]]>"], ["<?", "?>"]].find(([from]) => xml.startsWith(from, i));
    let m;
    if (section) {
      const [from, to] = section;
      const end = xml.indexOf(to, i + from.length);
      if (end < 0) errors.push(`${from} is not closed`);
      i = end < 0 ? xml.length : end + to.length;
    } else if ((m = matchAt(OPEN, xml, i))) {
      const names = [...m[2].matchAll(/([^\s=]+)\s*=\s*(?:"[^"]*"|'[^']*')/g)].map((a) => a[1]);
      if (new Set(names).size < names.length) errors.push(`<${m[1]}> repeats an attribute`);
      for (let k = m[2].indexOf("&"); k >= 0; k = m[2].indexOf("&", k + 1)) entity(m[2], k);
      if (!m[3]) open.push(m[1]);
      i += m[0].length;
    } else if ((m = matchAt(CLOSE, xml, i))) {
      const at = open.lastIndexOf(m[1]);
      if (at < 0) errors.push(`</${m[1]}> closes nothing`);
      else for (const name of open.splice(at).slice(1)) errors.push(`<${name}> is not closed`);
      i += m[0].length;
    } else {
      if (xml[i] === "<") errors.push("a < that starts no tag (write &lt;)");
      else if (xml[i] === "&") entity(xml, i);
      else if (xml.startsWith("]]>", i)) errors.push("a ]]> in the text (write ]]&gt;)");
      const cp = xml.codePointAt(i);
      if (!isXmlChar(cp)) errors.push("a character XML does not allow");
      i += cp > 0xffff ? 2 : 1;
    }
  }
  for (const name of open) errors.push(`<${name}> is not closed`);
  return errors;
}

// A piece of code: a number with its fraction, a word, an operator of several characters, another character.
const CODE = /\d[\d_]*\.\d[\p{L}\p{N}_]*|[\p{L}\p{N}_@]+|>>>=|<<=|>>=|>>>|\?\?=|=>|->|::|\.\.|\+\+|--|&&|\|\||\?\?|\?\.|<<|>>|[-+*/%&|^!=<>]=|[^\s\p{L}\p{N}_@]/gu;

// The form of a .cs file, for edits.mjs: errors, docs (the text of each doc comment), and shape — the code around the texts, with every
// word of it as "w" and every literal and comment as its kind. The /// lines that follow each other are one
// "doc", so a comment may be rewrapped; the words of the code are not compared (references/formats.md).
export function csharpForm(source, { tokens, errors }) {
  const shape = [];
  const docs = [];
  const code = (from, to) => shape.push(...(source.slice(from, to).match(CODE) || []).map((t) => (/^[\p{L}\p{N}_@]/u.test(t) ? "w" : t)));
  let last = 0;
  let previous = null;
  for (const t of tokens) {
    code(last, t.from);
    const text = source.slice(t.from + 3, t.to);
    if (t.kind !== "doc") shape.push(t.interpolated ? "interpolated string" : t.kind);
    else if (previous?.kind === "doc" && /^(?:\r\n|[\r\n])[ \t]*$/.test(source.slice(last, t.from))) docs[docs.length - 1] += `\n${text}`;
    else {
      shape.push("doc");
      docs.push(text);
    }
    last = t.to;
    previous = t;
  }
  code(last, source.length);
  return { errors: [...errors, ...docs.flatMap((d, i) => docErrors(d).map((e) => `doc comment ${i + 1}: ${e}`))], docs, shape };
}
