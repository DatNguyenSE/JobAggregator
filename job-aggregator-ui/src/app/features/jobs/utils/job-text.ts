/** Characters that start a bullet in text copied from job sites. */
const INLINE_BULLET = /\s*[•●▪◦■➢►▶✔✓✅]\s*/g;
/** A bullet marker at the start of a line: "- ", "* ", "+ ", "1. ", "2) ". */
const LEADING_MARKER = /^(?:[-–—*+]|\d{1,2}[.)])\s+/;
/** " - " between sentences, where the next sentence starts with a capital letter or a digit. */
const DASH_SEPARATOR = /\s+[-–]\s+(?=[\p{Lu}\d])/u;

/**
 * Splits free text into readable list items. Handles real line breaks, bullet symbols (• ● ✔),
 * "- " or "1." markers, and old single-line text where items are only separated by " - ".
 */
export function toListItems(text?: string | null): string[] {
  const normalized = (text ?? '')
    .replace(/\r/g, '')
    .replace(/\u00A0/g, ' ')
    .replace(INLINE_BULLET, '\n');
  let lines = normalized
    .split('\n')
    .map((line) => line.trim())
    .filter(Boolean);
  if (lines.length === 1) {
    const parts = lines[0].split(DASH_SEPARATOR);
    const startsWithDash = /^[-–]\s/.test(lines[0]);
    if (parts.length >= (startsWithDash ? 2 : 3)) lines = parts;
  }
  return lines.map((line) => line.replace(LEADING_MARKER, '').trim()).filter(Boolean);
}
