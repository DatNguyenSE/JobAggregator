const relativeTime = new Intl.RelativeTimeFormat('vi', { numeric: 'auto' });
const absoluteDate = new Intl.DateTimeFormat('vi-VN', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
});

const MONEY_UNIT = '(?:triệu|tr|tỷ|nghìn|ngàn|k|m|đ|đồng|vnđ|vnd|usd|\\$|đô)';
/** One amount or range with its unit: "từ 8-10 triệu/tháng", "22k - 23k / h", "Up to 29M gross/tháng". */
const MONEY = new RegExp(
  `(?:(?:từ|up\\s*to|upto|lên đến|đến|tới|trên)\\s+)?` +
    `\\d[\\d.,]*\\+?\\s*(?:${MONEY_UNIT})?(?:\\s*[-–—~]\\s*\\d[\\d.,]*\\+?)?\\s*${MONEY_UNIT}(?![\\p{L}\\d])` +
    `(?:\\s*(?:gross|net))?(?:\\s*\\/\\s*(?:tháng|giờ|tiếng|h|ngày|ca|năm))?`,
  'iu',
);
const NEGOTIABLE = /thỏa thuận|thương lượng|cạnh tranh/i;

export interface ParsedSalary {
  /** The main amount to show prominently, e.g. "8 - 10 triệu/tháng". Empty when none is stated. */
  headline: string;
  /** Other pay items (allowances, bonuses, other roles), one short line each. */
  extras: string[];
  /** Every non-empty line of the original text, for the detail page. */
  lines: string[];
}

const PROBATION = /thử việc|học việc|đào tạo|probation|training/i;
const OFFICIAL = /chính thức|official|sau thử việc|sau khi (?:thử việc|nhận việc)/i;

/**
 * Splits free-text pay information, as written in Facebook posts, into one headline amount and the
 * remaining items. Lines, ";" , " + " and ", " each start a new item. The headline prefers the
 * official salary over a probation or training rate, then any other amount, then the first amount.
 */
export function parseSalary(raw?: string | null): ParsedSalary {
  const lines = (raw ?? '')
    .replace(/\r/g, '')
    .split('\n')
    .map((line) => line.trim())
    .filter(Boolean);
  const items: Array<{ text: string; context: string }> = [];
  let context = '';
  for (const line of lines) {
    for (const piece of line.split(/\s*;\s*|\s+\+\s+|,\s+/)) {
      const text = piece.trim();
      if (!text || /^[^\p{L}\d]*$/u.test(text)) continue;
      // A line such as "Lương chính thức:" names the group of lines that follow it.
      if (text.endsWith(':') && !MONEY.test(text)) {
        context = text;
        continue;
      }
      items.push({ text, context });
    }
  }
  const kind = (item: { text: string; context: string }): 'official' | 'probation' | 'other' => {
    const own = `${item.text.split(MONEY)[0]}`;
    if (OFFICIAL.test(own)) return 'official';
    if (PROBATION.test(own)) return 'probation';
    if (OFFICIAL.test(item.context)) return 'official';
    if (PROBATION.test(item.context)) return 'probation';
    return 'other';
  };
  const paid = items.filter((item) => MONEY.test(item.text));
  const chosen =
    paid.find((item) => kind(item) === 'official') ??
    paid.find((item) => kind(item) === 'other') ??
    paid[0];
  if (chosen) {
    const amount = MONEY.exec(chosen.text)![0].replace(/\s+/g, ' ').trim();
    return {
      headline: amount.charAt(0).toUpperCase() + amount.slice(1),
      extras: items.filter((item) => item !== chosen).map((item) => item.text),
      lines,
    };
  }
  const negotiable = items.find((item) => NEGOTIABLE.test(item.text));
  if (negotiable) {
    return {
      headline: 'Thỏa thuận',
      extras: items.filter((item) => item !== negotiable).map((item) => item.text),
      lines,
    };
  }
  return { headline: '', extras: items.map((item) => item.text), lines };
}
/** Vieclam24h stores salary as raw VND ("8000000 - 10000000 VNĐ"); show it as "8 - 10 triệu". */
export function formatSalary(raw?: string): string {
  const text = (raw ?? '').trim();
  if (!text) return '';
  const match = /^(\d+)\s*-\s*(\d+)\s*VN[ĐD]$/i.exec(text);
  if (!match) return parseSalary(text).headline || shorten(text, 40);
  const [min, max] = [Number(match[1]), Number(match[2])];
  const million = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 1 });
  const toMillion = (value: number) => million.format(value / 1_000_000);
  if (!min && !max) return 'Thỏa thuận';
  if (!min) return `Đến ${toMillion(max)} triệu`;
  if (!max) return `Từ ${toMillion(min)} triệu`;
  return `${toMillion(min)} - ${toMillion(max)} triệu`;
}

/** Cuts text to `max` characters with an ellipsis. */
export function shorten(text: string, max: number): string {
  const clean = text.trim();
  return clean.length > max ? `${clean.slice(0, max - 1).trimEnd()}…` : clean;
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

export interface ExpiryInfo {
  /** "Còn 12 ngày", "Chưa rõ hạn (ước tính: 12 ngày)", "Đã hết hạn", "Có thể đã hết tuyển". */
  text: string;
  /**
   * `text` sized for a badge. An estimate is only the posting date plus a default, so the badge says just
   * "Chưa rõ hạn" and leaves the estimate to `text`; every other state is the same as `text`.
   */
  short: string;
  /** open: more than 3 days left. soon: 3 days or less. estimated: open but the deadline is only an estimate. expired: past. */
  state: 'open' | 'soon' | 'estimated' | 'expired';
}

/** Describes how long a job still accepts applications. Estimated deadlines are worded as estimates. */
export function describeExpiry(
  expiresAt?: string | null,
  estimated = false,
  now = new Date(),
): ExpiryInfo | null {
  if (!expiresAt) return null;
  const deadline = new Date(expiresAt);
  if (Number.isNaN(deadline.getTime())) return null;
  const remaining = deadline.getTime() - now.getTime();
  if (remaining < 0) {
    const text = estimated ? 'Có thể đã hết tuyển' : 'Đã hết hạn';
    return { text, short: text, state: 'expired' };
  }
  const days = Math.max(1, Math.ceil(remaining / 86_400_000));
  if (estimated) {
    return {
      text: `Chưa rõ hạn (ước tính: ${days} ngày)`,
      short: 'Chưa rõ hạn',
      state: 'estimated',
    };
  }
  const text = `Còn ${days} ngày`;
  return { text, short: text, state: days <= 3 ? 'soon' : 'open' };
}
