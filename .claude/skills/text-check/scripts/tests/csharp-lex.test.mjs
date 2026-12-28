// The C# lexer behind the .cs adapter and the form check of edits.mjs.

import { test } from "node:test";
import assert from "node:assert/strict";
import { lexCsharp, docErrors } from "../lib/csharp-lex.mjs";

const lex = (source) => lexCsharp(source).tokens.map((t) => [t.kind, source.slice(t.from, t.to)]);
const errors = (source) => lexCsharp(source).errors;

test("lexer: comments, strings of every form and characters", () => {
  const cases = [
    ['a("x // y") // z', [["string", '"x // y"'], ["comment", "// z"]]],
    ['a("\\"/*") /* "b" */ c', [["string", '"\\"/*"'], ["comment", '/* "b" */']]],
    ["/// doc\n//// no\n//no", [["doc", "/// doc"], ["comment", "//// no"], ["comment", "//no"]]],
    ['@"C:\\" + @"a""b"', [["string", '@"C:\\"'], ["string", '@"a""b"']]],
    ["'\"' + '\\'' + 'a'", [["char", "'\"'"], ["char", "'\\''"], ["char", "'a'"]]],
    ['"""a "b" // c""" + 1', [["string", '"""a "b" // c"""']]],
    ['$"{a["k"]} {(b ? "}" : \'}\')} {{" + c', [["string", '$"{a["k"]} {(b ? "}" : \'}\')} {{"']]],
    ['$@"C:\\{a:HH"":""mm}""" + 1', [["string", '$@"C:\\{a:HH"":""mm}"""']]],
    ['$$"""{x} {{a + "b"}} "c" """ + 1', [["string", '$$"""{x} {{a + "b"}} "c" """']]],
    ["#region Don't \"x\n\"a\"", [["directive", "#region Don't \"x"], ["string", '"a"']]],
  ];
  for (const [source, expected] of cases) {
    assert.deepEqual(lex(source), expected, source);
    assert.deepEqual(errors(source), [], source);
  }
});

test("lexer: a literal or a comment left open and an unknown escape are errors", () => {
  for (const source of ['"a', '"a\n"', '@"a', '"""a""', "/* a", "'a", '"\\d"', '"\\u12"', '$"{a', '$"a']) assert.equal(errors(source).length > 0, true, source);
  assert.deepEqual(errors('"\\u0041\\x4\\0\\e\\\\\\n"'), []);
});

test("doc comment: what is not XML is an error, one per place", () => {
  for (const ok of ["a", "<a/>", "<a b=\"1\" c='2'>x &amp; &#8212; &#x41;</a>", "<!-- a --> <![CDATA[a & <b]]>", 'a > "b" it\'s']) assert.deepEqual(docErrors(ok), [], ok);
  for (const bad of ["a & b", "&nbsp;", "a < b", "<a>", "</a>", "<a><b></a></b>", "<a b=1/>", '<a b="1" b="2"/>', '<a b="<"/>', "<!-- a", "a ]]> b", "&#0;"]) assert.notEqual(docErrors(bad).length, 0, bad);
  assert.equal(docErrors("a & b & c").length, 2);
});
