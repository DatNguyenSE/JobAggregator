import { RunStatsDay, RunStatsTotals } from '../models/job.model';
import {
  dayBars,
  fillPercent,
  niceMax,
  shortDay,
  sourceLabel,
  stopReasonLabel,
  withShare,
} from './run-stats';

const totals = (requested: number, filled: number): RunStatsTotals => ({
  runs: 3,
  newJobs: 0,
  updatedJobs: 0,
  matchedJobs: 0,
  requestedJobs: requested,
  filledJobs: filled,
  runsReachedTarget: 0,
  failedRuns: 0,
  runningRuns: 0,
});

const day = (date: string, newJobs = 0, updatedJobs = 0): RunStatsDay => ({
  date,
  runs: 1,
  newJobs,
  updatedJobs,
  matchedJobs: newJobs + updatedJobs,
});

describe('run stats helpers', () => {
  it('rounds the axis top up to 1, 2 or 5 × 10ⁿ', () => {
    expect(niceMax(0)).toBe(1);
    expect(niceMax(1)).toBe(1);
    expect(niceMax(3)).toBe(5);
    expect(niceMax(7)).toBe(10);
    expect(niceMax(12)).toBe(20);
    expect(niceMax(150)).toBe(200);
  });

  it('reports how full the runs came back', () => {
    expect(fillPercent(totals(0, 0))).toBeNull();
    expect(fillPercent(totals(20, 5))).toBe(25);
    expect(fillPercent(totals(10, 12))).toBe(100);
  });

  it('builds bars with about seven labels, the last day always labelled', () => {
    const days = Array.from({ length: 30 }, (_, i) =>
      day(`2026-11-${String(i + 1).padStart(2, '0')}`, i),
    );
    const bars = dayBars(days, 40);
    expect(bars.length).toBe(30);
    expect(bars[29].label).toBe('30/11');
    expect(bars.filter((bar) => bar.label).length).toBeLessThanOrEqual(8);
    expect(bars[20].newPercent).toBe(50);
    expect(bars[0].summary).toBe('01/11: 1 lượt, 0 tin mới, 0 tin cập nhật');
  });

  it('labels every day of a short range', () => {
    expect(dayBars([day('2026-12-11'), day('2026-12-12')], 1).map((bar) => bar.label)).toEqual([
      '11/12',
      '12/12',
    ]);
    expect(shortDay('2026-12-05')).toBe('05/12');
  });

  it('adds each bucket’s share of the runs', () => {
    const rows = withShare([
      { name: 'facebook', runs: 3, newJobs: 9 },
      { name: 'vieclam24h', runs: 1, newJobs: 2 },
    ]);
    expect(rows.map((row) => row.percent)).toEqual([75, 25]);
    expect(withShare([])).toEqual([]);
  });

  it('names sources and stop reasons in Vietnamese', () => {
    expect(sourceLabel('facebook')).toBe('Nhóm Facebook');
    expect(sourceLabel('vieclam24h')).toBe('Vieclam24h');
    expect(stopReasonLabel('target_reached')).toBe('Đã đủ số tin yêu cầu');
    expect(stopReasonLabel('running')).toBe('Đang chạy');
    expect(stopReasonLabel('mystery')).toBe('mystery');
  });
});
