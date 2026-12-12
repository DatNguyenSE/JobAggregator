const VIETNAM_OFFSET_MS = 7 * 3_600_000; // Vietnam has no daylight saving.

/** The Vietnam-time calendar day (yyyy-MM-dd) of an ISO timestamp. */
export function vietnamDate(iso: string): string {
  const time = Date.parse(iso);
  return Number.isNaN(time)
    ? iso.slice(0, 10)
    : new Date(time + VIETNAM_OFFSET_MS).toISOString().slice(0, 10);
}

/** "Hôm nay", "Hôm qua" or "Thứ Sáu, 05/12/2026" for a yyyy-MM-dd day in Vietnam time. */
export function vietnamDayLabel(date: string, now = Date.now()): string {
  const today = new Date(now + VIETNAM_OFFSET_MS).toISOString().slice(0, 10);
  const diff = Math.round((Date.parse(today) - Date.parse(date)) / 86_400_000);
  if (diff === 0) return 'Hôm nay';
  if (diff === 1) return 'Hôm qua';
  const parsed = new Date(`${date}T00:00:00Z`);
  const weekday = new Intl.DateTimeFormat('vi-VN', { weekday: 'long', timeZone: 'UTC' }).format(
    parsed,
  );
  const [year, month, day] = date.split('-');
  return `${weekday.charAt(0).toUpperCase()}${weekday.slice(1)}, ${day}/${month}/${year}`;
}

/** Items grouped by their Vietnam day, newest day first, keeping the order inside each day. */
export function groupByVietnamDay<T extends { createdAt: string }>(
  items: readonly T[],
): { date: string; items: T[] }[] {
  const groups = new Map<string, T[]>();
  for (const item of items) {
    const date = vietnamDate(item.createdAt);
    const list = groups.get(date);
    if (list) list.push(item);
    else groups.set(date, [item]);
  }
  return [...groups.entries()]
    .sort(([a], [b]) => (a < b ? 1 : a > b ? -1 : 0))
    .map(([date, list]) => ({ date, items: list }));
}
