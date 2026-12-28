// Format → adapter. The format comes from --format, else from the file: its extension, and for JSON
// and YAML whether it is an OpenAPI document.

import { htmlAdapter } from "./html.mjs";
import { markdownAdapter } from "./markdown.mjs";
import { plainAdapter } from "./plain.mjs";
import { csharpAdapter } from "./csharp.mjs";
import { openapiAdapter, isOpenApi } from "./openapi.mjs";

export const FORMATS = ["markdown", "plain", "html", "csharp", "openapi"];

const ADAPTERS = {
  markdown: markdownAdapter,
  plain: plainAdapter,
  html: htmlAdapter,
  csharp: csharpAdapter,
  openapi: openapiAdapter,
};

// Formats the skill reports on but never edits.
export const REPORT_ONLY = new Set(["openapi"]);

export function detectFormat(file, source) {
  const ext = (file.match(/\.([^./\\]+)$/)?.[1] ?? "").toLowerCase();
  if (["md", "markdown", "mdx"].includes(ext)) return "markdown";
  if (["html", "htm"].includes(ext)) return "html";
  if (ext === "cs") return "csharp";
  if (["json", "yaml", "yml"].includes(ext)) return isOpenApi(source) ? "openapi" : null;
  if (["txt", "text", ""].includes(ext)) return "plain";
  return null;
}

export function extract(format, source) {
  const adapter = ADAPTERS[format];
  if (!adapter) throw new Error(`unknown format ${format}`);
  return adapter(source);
}
