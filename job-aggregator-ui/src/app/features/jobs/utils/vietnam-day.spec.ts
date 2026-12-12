import { groupByVietnamDay, vietnamDate, vietnamDayLabel } from './vietnam-day';

describe('Vietnam day helpers', () => {
  it('uses Vietnam time (UTC+7) for the calendar day', () => {
    expect(vietnamDate('2026-12-11T16:59:00Z')).toBe('2026-12-11');
    expect(vietnamDate('2026-12-11T17:00:00Z')).toBe('2026-12-12');
  });

  it('labels today, yesterday and older days', () => {
    const now = Date.parse('2026-12-12T05:00:00Z');
    expect(vietnamDayLabel('2026-12-12', now)).toBe('Hôm nay');
    expect(vietnamDayLabel('2026-12-11', now)).toBe('Hôm qua');
    expect(vietnamDayLabel('2026-12-05', now)).toContain('05/12/2026');
  });

  it('groups newest day first and keeps the order inside a day', () => {
    const groups = groupByVietnamDay([
      { id: 'a', createdAt: '2026-12-12T03:00:00Z' },
      { id: 'b', createdAt: '2026-12-12T01:00:00Z' },
      { id: 'c', createdAt: '2026-12-10T03:00:00Z' },
    ]);
    expect(groups.map((g) => g.date)).toEqual(['2026-12-12', '2026-12-10']);
    expect(groups[0].items.map((i) => i.id)).toEqual(['a', 'b']);
  });
});
