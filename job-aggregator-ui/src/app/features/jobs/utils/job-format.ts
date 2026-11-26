const relativeTime = new Intl.RelativeTimeFormat('vi', { numeric: 'auto' });
const absoluteDate = new Intl.DateTimeFormat('vi-VN', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
});

/** Vieclam24h stores salary as raw VND ("8000000 - 10000000 VNĐ"); show it as "8 - 10 triệu". */
export function formatSalary(raw?: string): string {
  const text = (raw ?? '').trim();
  if (!text) return '';
  const match = /^(\d+)\s*-\s*(\d+)\s*VN[ĐD]$/i.exec(text);
  if (!match) return text;
  const [min, max] = [Number(match[1]), Number(match[2])];
  const million = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 1 });
  const toMillion = (value: number) => million.format(value / 1_000_000);
  if (!min && !max) return 'Thỏa thuận';
  if (!min) return `Đến ${toMillion(max)} triệu`;
  if (!max) return `Từ ${toMillion(min)} triệu`;
  return `${toMillion(min)} - ${toMillion(max)} triệu`;
}

/** "hôm nay", "hôm qua", "3 ngày trước" for recent posts, otherwise a plain date. */
export function formatPosted(value?: string, now = new Date()): string {
  if (!value) return '';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '';
  const days = Math.round((date.getTime() - now.getTime()) / 86_400_000);
  if (days > 0 || days < -30) return absoluteDate.format(date);
  return relativeTime.format(days, 'day');
}
