import { RunStatsCount, RunStatsDay, RunStatsTotals } from '../models/job.model';
import { stopReasonText } from '../stop-reason';

/** The top of a chart axis: the smallest 1, 2 or 5 × 10ⁿ that is at least `value` (never below 1). */
export function niceMax(value: number): number {
  if (!(value > 0)) return 1;
  const power = 10 ** Math.floor(Math.log10(value));
  for (const step of [1, 2, 5, 10]) {
    if (step * power >= value) return step * power;
  }
  return 10 * power;
}

/** How full the finished runs came back, 0–100, or null when no finished run asked for jobs. */
export function fillPercent(totals: RunStatsTotals): number | null {
  if (totals.requestedJobs <= 0) return null;
  return Math.round(
    (Math.min(totals.filledJobs, totals.requestedJobs) / totals.requestedJobs) * 100,
  );
}

/** One bar of the daily chart: heights in percent of the axis top, plus the label under it (or ''). */
export interface DayBar {
  day: RunStatsDay;
  newPercent: number;
  updatedPercent: number;
  label: string;
  /** "12/12: 3 lượt, 5 tin mới, 2 tin cập nhật" for the tooltip and screen readers. */
  summary: string;
}

/** "2026-12-12" -> "12/12". */
export function shortDay(date: string): string {
  const [, month, day] = date.split('-');
  return month && day ? `${day}/${month}` : date;
}

/** Bars for the daily chart. About 7 labels whatever the range, always including the last day. */
export function dayBars(daily: readonly RunStatsDay[], axisTop: number): DayBar[] {
  const every = Math.max(1, Math.ceil(daily.length / 7));
  const top = axisTop > 0 ? axisTop : 1;
  return daily.map((day, index) => {
    const fromEnd = daily.length - 1 - index;
    return {
      day,
      newPercent: (day.newJobs / top) * 100,
      updatedPercent: (day.updatedJobs / top) * 100,
      label: fromEnd % every === 0 ? shortDay(day.date) : '',
      summary:
        `${shortDay(day.date)}: ${day.runs} lượt, ${day.newJobs} tin mới, ` +
        `${day.updatedJobs} tin cập nhật`,
    };
  });
}

/** Each bucket with its share of the total runs, in percent (whole numbers). */
export function withShare(rows: readonly RunStatsCount[]): (RunStatsCount & { percent: number })[] {
  const total = rows.reduce((sum, row) => sum + row.runs, 0);
  return rows.map((row) => ({
    ...row,
    percent: total > 0 ? Math.round((row.runs / total) * 100) : 0,
  }));
}

export function sourceLabel(name: string): string {
  if (name === 'facebook') return 'Nhóm Facebook';
  if (name === 'vieclam24h') return 'Vieclam24h';
  return name;
}

/** Vietnamese text for a stop-reason bucket, including the two the API adds (running, unknown). */
export function stopReasonLabel(name: string): string {
  if (name === 'running') return 'Đang chạy';
  if (name === 'unknown') return 'Không rõ (lượt cũ)';
  return stopReasonText(name) || name;
}
