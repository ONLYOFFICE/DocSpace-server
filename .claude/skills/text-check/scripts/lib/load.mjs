// Reads a file and extracts its blocks and protected tokens; shared by measure.mjs and edits.mjs.

import { readFileSync } from "node:fs";
import { finalize, tokens } from "./blocks.mjs";
import { detectFormat, extract } from "../adapters/index.mjs";

export function fromSource(source, format) {
  const adapted = extract(format, source);
  const blocks = finalize(adapted.blocks);
  return { source, format, adapted, blocks, tokens: tokens(blocks, adapted.extraTokens) };
}

export function load(file, format) {
  const source = readFileSync(file, "utf8").replace(/^\uFEFF/, "");
  const fmt = format || detectFormat(file, source);
  if (!fmt) return { source, format: null };
  return fromSource(source, fmt);
}
