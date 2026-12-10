import { foldText as key } from '../../../shared/utils/text';

/**
 * The one occupation label closest in meaning to the job. A catalog label such as
 * "Bán hàng - Kinh doanh" is split into its parts ("bán hàng", "kinh doanh"); the label whose
 * parts appear most often as whole phrases in the title and roles wins. Ties and no match keep
 * the source order, which already puts the most relevant label first.
 */
export function primaryOccupation(
  occupations: readonly string[] | null | undefined,
  context: readonly (string | null | undefined)[],
): string | null {
  const labels = (occupations ?? []).filter((label) => label?.trim());
  if (labels.length <= 1) return labels[0] ?? null;

  const haystack = ` ${key(context.filter(Boolean).join(' '))} `;
  let best = labels[0];
  let bestScore = 0;
  for (const label of labels) {
    const parts = label
      .split(/\s[-–]\s|[,/]/)
      .map(key)
      .filter(Boolean);
    const score = parts.filter((part) => haystack.includes(` ${part} `)).length;
    if (score > bestScore) {
      best = label;
      bestScore = score;
    }
  }
  return best;
}
