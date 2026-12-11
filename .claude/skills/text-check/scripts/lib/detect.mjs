// The type of a text. It can be overridden (type=); a type that cannot be decided is "unknown", and
// the skill asks the user. The language is not guessed: it comes from lang= or <html lang>.

import { looksLikeStrings } from "../adapters/plain.mjs";

export const TYPES = ["explainer", "reference", "instruction", "letter", "ui-strings"];

// The type by path, then by content.
export function detectType(file, format, source, adapted) {
  const path = "/" + file.replace(/\\/g, "/");
  const base = path.split("/").pop();
  if (base === "SKILL.md") return { type: "instruction", reason: "a SKILL.md" };
  if (/\/\.claude\/(?:rules|agents)\//.test(path)) return { type: "instruction", reason: "a rule or agent file under .claude/" };
  if (/^(?:README|CONTRIBUTING)/i.test(base)) return { type: "instruction", reason: `a ${base.split(".")[0]} file` };
  if (/\/openspec\//.test(path)) return { type: "reference", reason: "an OpenSpec file" };
  if (format === "csharp" || format === "openapi") return { type: "reference", reason: "API documentation" };
  if (format === "html" && adapted.template) return { type: "explainer", reason: "an HTML page of the onboard template" };
  if (/\/(?:notify|notifications?|letters?|e-?mails?)(?:\/|[-_.])/i.test(path)) return { type: "letter", reason: "a letter template path" };
  if (format === "plain") {
    const paragraphs = source.split(/\r?\n\s*\r?\n/).filter((p) => p.trim());
    if (paragraphs.length && paragraphs.every((p) => looksLikeStrings(p.split(/\r?\n/))))
      return { type: "ui-strings", reason: "a list of short strings" };
  }
  return { type: "unknown", reason: "neither the path nor the content decides it" };
}
