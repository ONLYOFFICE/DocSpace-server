# Formats: what is extracted and how a quote maps back to the source

The judge quotes the plain text (`--text`); `edits.mjs` edits the source file. Between the two sits
you: for every edit, find the quote in the source with the `--map` file (the block's `line` and
`endLine`), and write `was` and `became` as they stand in the source — markup, line breaks and
comment prefixes included. `edits.mjs` refuses a `was` that is not in the file exactly once or that
reaches past the source lines of one block (`line` to `endLine`), so a quote mapped to the wrong
place, or to code on lines of its own, is caught, not applied. The check is by line: code or markup
that shares a line with the block's text (a `typeof(…)` in a `[SwaggerResponse]`) is guarded only by the protected tokens, the block's tag and the form of the file
(below, for C# and HTML), so keep `was` to the words.

Keep each `was` small: the sentence or clause the finding is about, widened only until it is unique
in the file. A deletion still needs a non-empty `became` — take a neighbouring word into both sides.

In every format a number is guarded with its sign and all its parts (`-1`, `4.1.0`, `50%`). A number
written in another way (`1000` to `1,000`, `5` to `five`) comes back `protect`.

## Markdown (`.md`, `.markdown`, `.mdx`)

Extracted: headings (`[heading]`, short labels), paragraphs `[p]`, list items `[li]`, block quotes
`[blockquote]`, table cells `[cell]`. Skipped: front matter, fenced and indented code (in a list item,
indented from the item's text; in a quote, from after the `>`), HTML comments, link reference
definitions, HTML-only lines. A quote is read as Markdown of its own: its paragraphs are
`[blockquote]`, its list items `[li]`.

- `⟦ ⟧`: code spans, autolinks `<https://…>`, bare URLs and paths, placeholders (`{0}`, `{{name}}`,
  `%s`, `$VAR`, `${VAR}`, `<name>`), routes (`GET api/2.0/…`), `MUST`/`SHALL`/`SHOULD`/`MAY`.
- A link `[text](address)` shows only `text`; the address is protected but hidden. Keep the
  `[`…`](address)` around the words in `became`. An image shows nothing, and its address is protected
  too; a badge `[![alt](image)](address)` protects both. The label of `[text][label]`, `[label][]` and, when
  the file defines it, `[label]` is protected like an address, and so are the `href` and `src` of a tag.
- The markup of a `⟦ ⟧` string is guarded with it: a code span stays a code span.
- A list marker with its number and a task box (`2.`, `- [x]`) are not in the plain text; an edit that
  changes one comes back `protect`. A wrapped line that starts with a number and a full stop (`401. …`)
  is part of the sentence, unless it is the next item of a numbered list.
- The nesting is markup too: an indentation that moves an item or its paragraph to another level, or a
  `>` added or removed, comes back `protect`. Rewrapping the lines of one block is fine.
- A comment, an HTML-only line, a code block, a line such as `---` between texts, a `<script>` or a `<style>` that an edit adds, removes or changes comes back
  `protect` or `outside`, a script or a style of several lines included, and so does a broken character reference (`&nbsp;` to `&nbs;`). A new `AT&T;` is text.
  Three things are read as text: the words inside other elements (`<svg>`, `<template>`), and, as in CommonMark,
  what follows a blank line in a comment, or in a `<script>` or a `<style>`, that starts in the middle of a line,
  and what stands left of the item's text in one that starts a list item, its end `-->` too.
- The words of a heading come back `protect` when a link of the file leads to it (`](#its-words)`) or when it
  is an OpenSpec name (`### Requirement: …`, `#### Scenario: …`). Not seen: a link from another file, a link in
  another case or percent-encoded, a link to a heading in a quote or to one with an emoji, a link or a character
  reference in it, and that the next heading of the same words takes over the link. Search for the anchor before
  you reword a heading.
- Not noticed: an emphasis removed or left half (`**the room**` to `the room`, `*now*` to `now*`), a `~~`
  removed, an HTML tag that lost its pair (`<b>`), a hard line break removed, a line break put into an address in
  `<…>`, a blank line between two blocks removed. Check the markup of each
  `became` yourself.
- A footnote `[^1]: …` is a paragraph, and so is a line `[label]: …` with more than an address and a title.
  A title on the line after its address is read as text.
- A backslash inside a code span is a character of the code: keep it.
- Emphasis markers (`**`, `_`) and escapes are removed in the plain text; put them back in `became`
  where the rewrite keeps the emphasized words. The stars of a path or a glob (`rules/**`, `*.cs`) are text.
- A paragraph wrapped over several source lines is one block: `was` spans the lines as they are, and
  `became` may be one line or wrapped the same way — follow the file.

## Plain text (`.txt`, no extension, pasted text)

Paragraphs split on blank lines; a line that starts like a list item is an `[li]`. A paragraph whose
lines are all short strings becomes one `[str]` per line. `⟦ ⟧` as in Markdown, without the Markdown
markup. The plain text and the source match almost word for word.

- The lines are the markup: an edit stays within one line — `was` and `became` without a line
  break — and keeps the list marker with its number (`-`, `2.`), or it comes back `protect`. Rewrite
  a wrapped paragraph line by line, one edit per line. A full stop added to a UI string is fine.

## HTML (`.html`, `.htm`)

The parser of the onboard skill's `naturalness.mjs`, with the same blocks and tags: headings,
`button`, `label`, `small` and the template's label classes are labels; `p`, `li`, `td`, `th`, `dd`,
`dt`, `figcaption`, `blockquote` and the template's prose classes are prose. Elements with the class
`ui` or `ui-text`, and `code` and `kbd`, are `⟦ ⟧`.

- Replace the text between the tags; keep the markup around every `⟦ ⟧` string intact.
- Every tag stays as it is, with its attributes: an edit that changes, adds or removes one comes back
  `protect`. Two things can change: an `alt` text, and a pair of `<b>`, `<em>`, `<i>` or `<strong>` without
  attributes, which an edit can add or take away.
- An `alt` text is a value: an edit that ends it early (its own quote, or a space in a value without quotes)
  comes back `protect`.
- A line inside a block that holds none of its text — a comment or a tag on a line of its own — is
  not the block's: an edit that reaches it comes back `outside`.
- An edit that leaves a tag open, adds a closing tag without its pair or a `<` that starts no whole tag
  comes back `protect`.
- So does an edit that changes, adds or removes a comment or a skipped element (`<script>`, `<style>`,
  `<svg>` …), or breaks a character reference: `&nbsp;` to `&nbs;` or `&nbsp`. The script knows the common
  names; for another one write the character itself. Not noticed: a reference that lost its `&` (`nbsp;`), one of an uncommon name that lost its semicolon.
- Not read right: a `<!--` inside a script hides the page text up to the next `-->`, as in `naturalness.mjs`.
- On a page of the onboard template the scanner also reports the template's structure rules (callout
  over two sentences, caption over one, a second loose paragraph in a section). They are rules of
  that template: they count only on such a page, and only a fix within one block can be applied. Two
  paragraphs made one, or one removed, is refused (`outside`, `protect` or `rejected`): report it.

## C# (`.cs`): API documentation in the source

Extracted: the `///` doc comments — `<summary>`, `<remarks>`, `<param>`, `<typeparam>`, `<returns>`,
`<value>`, `<exception>` of actions, DTO properties and enum members — and the description string
of every `[SwaggerResponse(code, "…")]`. Each block is tagged with its element (`[param fileId]`,
`[response 404]`) and the section is the member below it. Commented-out code and the content of
strings are not read: an attribute or a `///` line inside `//`, `////`, `/* */` or a string is no text.
A description of `[SwaggerResponse]` that is not one literal is not read as a whole: of `"a" + "b"` only the
first literal, of a constant nothing, and the report does not say so. Check such a text by hand.

- `⟦ ⟧`: `<see cref>` (the name without its `T:`/`M:` prefix), `<see langword>`, `<paramref>`,
  `<typeparamref>`, `<c>`, `<code>`, names in backticks, routes, status codes. `<see href="…">text</see>` and
  `<a href="…">text</a>` show `text` and hide the address. In `became`, write the same XML element back, not the
  bare name or another element: `<paramref name="id"/>` changed to `<c>id</c>` comes back `protect`.
- A comment wraps over several `///` lines. `was` and `became` keep the prefix and the indentation of
  every line (`        /// `); rewrap `became` to the width of the lines around it.
- A doc comment is XML: write `&` as `&amp;` and `<` as `&lt;`, and close every tag.
- A `[SwaggerResponse]` string is a C# literal: escape `"` as `\"` (or `""` in a verbatim `@"…"`).
  A raw `"""…"""` takes `"` as it is, but not next to its closing quotes.
- An edit that breaks either comes back `protect`: a line without its `///`, a comment that is no longer
  XML, an open or cut literal, an unknown escape, a change of the code around the texts, its comments
  and its other strings included. Only the words of that code are not compared: `typeof(A)` changed to
  `typeof(B)` passes. A `<!-- -->` or a `<script>` added to a doc comment or to a `[SwaggerResponse]`
  string, or changed there, comes back `protect` too.
- `<example>`, `<inheritdoc>`, `<include>` and `<seealso>` at the top of a comment are not read.

## OpenAPI document (`.json`, `.yaml`, `.yml` with an `openapi` or `swagger` key)

The skill does not take OpenAPI documents for now: a request about one goes to `openapi-desc-opt`
(`SKILL.md`). The adapter is kept for a later version.

Every `summary` (a `[heading]` label) and `description` (CommonMark, read like Markdown and tagged
`[description]`, `[param name]`, `[response 200]`, `[property name]`, `[request body]`). The section
is the operation (`GET /api/2.0/files`) or the component (`schema FileDto`); a long document is split
for the judge by operation. vacuum's findings about descriptions and summaries are added to the
report.

**Report only.** The document is generated: an edit would vanish at the next generation, and
`edits.mjs` refuses it. To fix a finding, look for its source — the C# doc comment or the
`[SwaggerResponse]` string with the same words (a search for a distinctive phrase of the quote in
`*.cs` files is a text search, not a symbol search) — and name it in the report. Editing that source
is a run of this skill on the `.cs` file, not part of this one.
