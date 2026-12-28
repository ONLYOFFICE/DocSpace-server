// Inline tokens that are not prose, found in running text of any format but HTML: they go to the
// judge in ⟦ ⟧ and --protect guards them. Markup-specific tokens (code spans, <see cref>, link
// addresses) are taken out by the adapters before this runs.

// Inline HTML tags that may appear in Markdown or XML comments. An angle-bracket word that is none of
// them is a placeholder such as <name>.
const HTML_TAGS = new Set([
  "a", "abbr", "b", "br", "code", "del", "details", "div", "em", "i", "img", "ins", "kbd", "mark", "p",
  "q", "s", "small", "span", "strong", "sub", "summary", "sup", "u", "ul", "ol", "li", "hr", "table",
  "tr", "td", "th", "pre", "blockquote", "h1", "h2", "h3", "h4", "h5", "h6", "para", "see", "c",
  "paramref", "typeparamref", "list", "item", "term", "description", "value", "returns", "remarks",
  "param", "typeparam", "example", "exception", "inheritdoc", "seealso", "include",
]);

const PATTERNS = [
  // a route with its verb: GET api/2.0/files/{id}
  { name: "route", re: String.raw`\b(?:GET|POST|PUT|DELETE|PATCH|HEAD|OPTIONS)\s+/?[\w{}.~-]+(?:/[\w{}.~:-]*)+` },
  // a URL; trailing punctuation belongs to the sentence
  { name: "url", re: String.raw`\b(?:https?|ftp|wss?)://[^\s<>"'\]\)]*[^\s<>"'\]\).,;:!?]` },
  // placeholders: {{name}}, ${VAR}, {0}, {0:N2}, {name}, %s, %1$s, $VAR, <name>
  { name: "placeholder", re: String.raw`\{\{[^{}\n]+\}\}|\$\{[\p{L}_][\w.]*\}|\{\d+(?::[^{}\n]*)?\}|\{[\p{L}_][\w.-]*\}|%(?:\d+\$)?[sdifx]\b|\$[A-Z_][A-Z0-9_]{1,}\b|<[\p{L}_][\p{L}\p{N}_-]*>` },
  // a path: a leading / . ~ or a drive, or two separators, or a file name with an extension in it
  { name: "path", re: String.raw`(?:[A-Za-z]:[\\/]|\.{1,2}[\\/]|~[\\/]|(?<![\w/])/)[\w.@{}*~-]+(?:[\\/][\w.@{}*~-]+)*[\\/]?|\b[\w.@-]+(?:[\\/][\w.@{}*-]+){2,}[\\/]?|\b[\w.@-]+[\\/][\w@{}*-]*\.[A-Za-z][\w]{0,7}\b` },
  // a bare file name with a known extension
  { name: "file", re: String.raw`\b[\w-]+(?:\.[\w-]+)*\.(?:md|mjs|cjs|js|ts|tsx|jsx|cs|csproj|slnx?|json|ya?ml|py|sh|ps1|html?|txt|xml|resx|props|config|ini|toml)\b` },
  // normative words of a specification
  { name: "normative", re: String.raw`\b(?:MUST|SHALL|SHOULD|MAY)(?: NOT)?\b` },
];

// HTTP status codes count as ⟦ ⟧ in API documentation only.
const STATUS = { name: "status", re: String.raw`\b[1-5]\d{2}\b(?![.,]\d)` };

function compile(statusCodes) {
  const list = statusCodes ? [...PATTERNS, STATUS] : PATTERNS;
  return new RegExp(list.map((p) => `(${p.re})`).join("|"), "gu");
}
const RE_PLAIN = compile(false);
const RE_API = compile(true);

// text → parts: strings and { protect } tokens
export function protectInline(text, { statusCodes = false } = {}) {
  const re = new RegExp(statusCodes ? RE_API : RE_PLAIN);
  const parts = [];
  let last = 0;
  let m;
  while ((m = re.exec(text))) {
    const tag = /^<([\p{L}_][\p{L}\p{N}_-]*)>$/u.exec(m[0]);
    if (tag && HTML_TAGS.has(tag[1].toLowerCase())) continue;
    // punctuation that ends the sentence is not part of a path or a route ("…/backup.log.")
    const token = m[0].replace(/[.,;:!?]+$/, "");
    if (!token) continue;
    if (m.index > last) parts.push(text.slice(last, m.index));
    parts.push({ protect: token });
    last = m.index + token.length;
  }
  if (last < text.length) parts.push(text.slice(last));
  return parts;
}

// Applies protectInline to the string parts of an array that may already hold tokens.
export function protectParts(parts, options) {
  return parts.flatMap((p) => (typeof p === "string" ? protectInline(p, options) : [p]));
}

const ENT = { nbsp: " ", amp: "&", lt: "<", gt: ">", quot: '"', apos: "'", mdash: "—", ndash: "–", laquo: "«", raquo: "»", hellip: "…", rarr: "→", larr: "←", middot: "·", bull: "•", thinsp: " ", ldquo: "“", rdquo: "”", lsquo: "‘", rsquo: "’" };
// A numeric reference past U+10FFFF is no character: it stays as written.
const fromRef = (m, cp) => (cp <= 0x10ffff ? String.fromCodePoint(cp) : m);
export const decodeEntities = (s) =>
  s.replace(/&(#x?[0-9a-f]+|[a-z]+);/gi, (m, e) =>
    e[0] === "#" ? fromRef(m, e[1] === "x" || e[1] === "X" ? parseInt(e.slice(2), 16) : +e.slice(1)) : ENT[e.toLowerCase()] ?? m,
  );

// The names decodeEntities leaves alone, but a browser shows as a character.
const MORE_ENT = "AMP LT GT QUOT copy COPY reg REG trade euro pound yen cent curren sect para deg plusmn times divide frac12 frac14 frac34 sup1 sup2 sup3 micro not iexcl iquest ordf ordm acute cedil macr uml shy ensp emsp hairsp numsp zwj zwnj lrm rlm sbquo bdquo lsaquo rsaquo dagger Dagger permil prime Prime uarr darr harr lArr rArr hArr minus lowast le ge ne equiv asymp infin radic sum prod part int check cross starf phone hyphen dash horbar lbrace rbrace lbrack rbrack lpar rpar lowbar num percnt dollar excl quest colon semi comma period sol bsol vert verbar ast plus equals commat Hat grave tilde NewLine Tab".split(" ");
const LETTER_ENT = /^[A-Za-z]{1,2}(?:acute|grave|circ|tilde|uml|cedil|ring|slash|caron|lig|breve|ogon|macr|dot)$/;
const isEntity = (name) => name in ENT || MORE_ENT.includes(name) || LETTER_ENT.test(name);
// A number that is a character: no control character but a tab or a line break, and no half of a pair.
const isCharacter = (n) => n <= 0x10ffff && (n >= 32 || n === 9 || n === 10 || n === 13) && n !== 127 && !(n >= 0xd800 && n <= 0xdfff);

// The character references of a text, for the `form` of a file (edits.mjs), one entry per place:
//   references  the ones that are a character
//   unknown     "&word;" of no name known here: text, such as "AT&T;", a reference of another name, or a
//               reference an edit broke
//   errors      a number that is no character, or a number or a known name without its semicolon
export function characterReferences(source) {
  const found = { references: [], unknown: [], errors: [] };
  for (const [ref, name, semicolon] of source.matchAll(/&(#x[0-9a-f]+|#\d+|[a-z][a-z0-9]*)(;?)/gi)) {
    const number = name[0] === "#" ? (/^#x/i.test(name) ? parseInt(name.slice(2), 16) : Number(name.slice(1))) : null;
    const known = number === null ? isEntity(name) : isCharacter(number);
    // "&nbspthe": a name of decodeEntities run into the next word
    if (!semicolon && (known || number !== null || Object.keys(ENT).some((k) => k.length > 3 && name.startsWith(k)))) found.errors.push(`${ref} has no semicolon`);
    else if (semicolon && known) found.references.push(ref);
    else if (semicolon && number === null) found.unknown.push(ref);
    else if (semicolon) found.errors.push(`${ref} is no character`);
  }
  return found;
}

export const oneLine = (s) => s.replace(/\s+/g, " ").trim();
// The parts of a marked-up text a reader does not see: comments, instructions, and elements such as
// <script>. For the `form` of a file: an edit may not change them, add one or take one away.
const HIDDEN = /<!--[\s\S]*?(?:-->|$)|<\?[\s\S]*?(?:\?>|$)|<(script|style|template|noscript|iframe|svg|head)(?=[\s/>])[\s\S]*?(?:<\/\1\s*>|$)/gi;
export const hiddenIn = (text) => (text.match(HIDDEN) || []).map(oneLine);
