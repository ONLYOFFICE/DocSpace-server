// Language-neutral metrics: sentences and words come from Intl.Segmenter (ICU), so a text in any
// language gets the same checks and the script holds no word lists. The numbers are those of the
// onboard skill's naturalness.mjs, computed the same way. They measure; they never decide.

let sentSeg, wordSeg;
const sentences = (t) => [...sentSeg.segment(t)].map((s) => s.segment.trim()).filter((s) => /\p{L}/u.test(s));
const words = (t) => [...wordSeg.segment(t)].filter((w) => w.isWordLike).map((w) => w.segment.toLowerCase());

const mean = (a) => (a.length ? a.reduce((x, y) => x + y, 0) / a.length : 0);
const cv = (a) => {
  const m = mean(a);
  return a.length > 1 && m ? Math.sqrt(mean(a.map((x) => (x - m) ** 2))) / m : 0;
};

// MTLD threshold 0.72: the standard parameter of the method (McCarthy and Jarvis, 2010).
export const MTLD_THRESHOLD = 0.72;
function mtld(tokens, threshold = MTLD_THRESHOLD) {
  const pass = (toks) => {
    let factors = 0, types = new Set(), count = 0;
    for (const t of toks) {
      count++;
      types.add(t);
      if (types.size / count <= threshold) {
        factors++;
        types = new Set();
        count = 0;
      }
    }
    if (count) factors += (1 - types.size / count) / (1 - threshold);
    return factors ? toks.length / factors : toks.length;
  };
  return (pass(tokens) + pass([...tokens].reverse())) / 2;
}
const r1 = (x) => Math.round(x * 10) / 10;
const r2 = (x) => Math.round(x * 100) / 100;

export function wordCount(text, lang) {
  const seg = new Intl.Segmenter(lang, { granularity: "word" });
  return [...seg.segment(text)].filter((w) => w.isWordLike).length;
}

// blocks: finalized blocks; lang: a BCP 47 code or "und"; options.template: the onboard template's
// structure rules apply; options.inlineStyles: the count of style= attributes of an HTML page.
export function measure(blocks, lang, { template = false, inlineStyles = 0 } = {}) {
  sentSeg = new Intl.Segmenter(lang, { granularity: "sentence" });
  wordSeg = new Intl.Segmenter(lang, { granularity: "word" });

  const prose = blocks.filter((b) => b.kind === "prose");
  const proseText = prose.map((b) => b.metricText);
  const sents = proseText.flatMap(sentences);
  const sentLens = sents.map((s) => words(s).length).filter((n) => n > 0);
  const allWords = proseText.flatMap(words);
  const contentWords = allWords.filter((w) => w !== "uistr");
  const blockLens = prose.map((b) => words(b.metricText).length).filter((n) => n > 2);
  const labelWords = blocks.filter((b) => b.kind !== "prose").flatMap((b) => words(b.metricText)).length;

  // repeated 3-grams within sentences
  const grams = new Map();
  for (const s of sents) {
    const w = words(s);
    for (let i = 0; i + 3 <= w.length; i++) {
      const g = w.slice(i, i + 3);
      if (g.includes("uistr")) continue;
      const k = g.join(" ");
      grams.set(k, (grams.get(k) || 0) + 1);
    }
  }
  const repeats = [...grams].filter(([, n]) => n >= 3).sort((a, b) => b[1] - a[1]).slice(0, 10);

  // sentence openers; words under 4 letters (articles, prepositions) open sentences in any language
  const openers = new Map();
  for (const s of sents) {
    const w = words(s)[0];
    if (w && w !== "uistr" && [...w].length >= 4) openers.set(w, (openers.get(w) || 0) + 1);
  }
  const topOpeners = [...openers].filter(([, n]) => n >= 3).sort((a, b) => b[1] - a[1]).slice(0, 6);

  const per100 = (re) => r1(((proseText.join(" ").match(re) || []).length * 100) / Math.max(1, allWords.length));

  // Structure. The template rules (callout, caption, loose paragraphs) are the onboard template's own
  // and apply only to a page that uses it; the rest apply to any text, without a ⚠.
  const structure = [];
  if (template) {
    for (const b of prose) {
      const n = sentences(b.metricText).length - (b.lead && /[.!?]$/.test(b.lead) ? 1 : 0);
      if (b.sub === "callout" && n > 2) structure.push({ rule: "callout over 2 sentences", n, text: b.text });
      if (b.sub === "caption" && n > 1) structure.push({ rule: "caption over 1 sentence", n, text: b.text });
    }
    const bySection = new Map();
    for (const b of prose.filter((b) => b.direct && (b.sub === "p" || b.sub === "loose"))) bySection.set(b.section, (bySection.get(b.section) || 0) + 1);
    for (const [sec, n] of bySection) if (n > 1) structure.push({ rule: "more than one loose paragraph in a section", n, text: `#${sec}` });
  }
  for (const b of blocks.filter((b) => b.kind === "heading")) {
    if (/\?\s*$/.test(b.text)) structure.push({ rule: "question heading", text: b.text, line: b.line });
    const ws = b.text.split(/\s+/).filter((w) => /^\p{Script=Latin}{4,}/u.test(w));
    if (ws.length >= 3 && ws.every((w) => /^\p{Lu}/u.test(w))) structure.push({ rule: "Title Case heading", text: b.text, line: b.line });
  }
  if (inlineStyles) structure.push({ rule: "inline style attributes", n: inlineStyles, text: "" });
  for (const b of blocks.filter((b) => /\p{Extended_Pictographic}/u.test(b.text))) structure.push({ rule: "emoji in text", text: b.text, line: b.line });
  for (const b of prose.filter((b) => /!/.test(b.metricText))) structure.push({ rule: "exclamation mark in prose", text: b.text, line: b.line });

  const metrics = {
    lang,
    proseWords: allWords.length,
    labelWords,
    proseShare: r2(allWords.length / Math.max(1, allWords.length + labelWords)),
    sentences: sentLens.length,
    sentenceMean: r1(mean(sentLens)),
    sentenceCV: r2(cv(sentLens)),
    blockCV: r2(cv(blockLens)),
    lix: Math.round(mean(sentLens) + (100 * contentWords.filter((w) => [...w].length > 6).length) / Math.max(1, contentWords.length)),
    mtld: Math.round(mtld(contentWords)),
    topOpenerShare: r2((topOpeners[0]?.[1] || 0) / Math.max(1, sents.length)),
    dashPer100: per100(/\s[—–]\s/g),
    colonPer100: per100(/:/g),
    repeated3grams: repeats.length,
    structureIssues: structure.length,
  };

  const longest = [...sents]
    .sort((a, b) => words(b).length - words(a).length)
    .slice(0, 5)
    .map((s) => ({ words: words(s).length, text: s.replace(/uistr/g, "⟦…⟧") }));

  return { metrics, structure, topOpeners, repeats, longest, sentenceCount: sents.length };
}
