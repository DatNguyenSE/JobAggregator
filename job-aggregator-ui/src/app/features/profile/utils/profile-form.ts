import { foldText } from '../../../shared/utils/text';

/** What the API stores. List-like fields are one comma-separated string. */
export interface ProfilePayload {
  desiredJobTitle: string;
  skills: string;
  experienceMonths: number | null;
  province: string;
  district: string;
  preferredShifts: string;
  salaryMinVnd: number | null;
  salaryMaxVnd: number | null;
  salaryPeriod: string;
}

/** "Giao tiếp, Excel; excel" -> ['Giao tiếp', 'Excel']. Splits on comma, semicolon and new line. */
export function splitList(text: string | null | undefined): string[] {
  const seen = new Set<string>();
  const items: string[] = [];
  for (const part of (text ?? '').split(/[,;\n]/)) {
    const item = part.trim();
    const key = foldText(item);
    if (!key || seen.has(key)) continue;
    seen.add(key);
    items.push(item);
  }
  return items;
}

export function joinList(items: readonly string[]): string {
  return items.join(', ');
}

/** Total months from the two inputs. Null when both are empty. */
export function toTotalMonths(years: number | null, months: number | null): number | null {
  const y = Number.isFinite(years) ? Math.max(0, Math.trunc(years as number)) : null;
  const m = Number.isFinite(months) ? Math.max(0, Math.trunc(months as number)) : null;
  if (y === null && m === null) return null;
  return (y ?? 0) * 12 + (m ?? 0);
}

export function toYearsMonths(total: number | null): {
  years: number | null;
  months: number | null;
} {
  if (total === null || !Number.isFinite(total) || total < 0) return { years: null, months: null };
  return { years: Math.floor(total / 12), months: total % 12 };
}

/** "2 năm 3 tháng", "8 tháng", "3 năm". Empty string for null or 0 ("chưa có kinh nghiệm"). */
export function describeExperience(total: number | null): string {
  if (!total) return '';
  const { years, months } = toYearsMonths(total);
  return [years ? `${years} năm` : '', months ? `${months} tháng` : ''].filter(Boolean).join(' ');
}

/** 8000000 -> "8.000.000 ₫", written out in full with Vietnamese digit grouping. */
export function formatVnd(amount: number): string {
  return `${Math.trunc(amount).toLocaleString('vi-VN')} ₫`;
}

/** 12_000_000 -> "12 triệu", 1_500_000 -> "1,5 triệu", 25_000 -> "25k", 500 -> "500đ". */
export function compactVnd(amount: number): string {
  const trim = (value: number) => String(Math.round(value * 10) / 10).replace('.', ',');
  if (amount >= 1_000_000) return `${trim(amount / 1_000_000)} triệu`;
  if (amount >= 1_000) return `${trim(amount / 1_000)}k`;
  return `${amount}đ`;
}

/** "10 triệu – 15 triệu/tháng", "Từ 30k/giờ", "Đến 20 triệu/tháng". Null when no amount is set. */
export function describeSalary(
  min: number | null,
  max: number | null,
  period: string,
): string | null {
  const unit = period === 'hour' ? '/giờ' : period === 'month' ? '/tháng' : '';
  if (min !== null && max !== null) return `${compactVnd(min)} – ${compactVnd(max)}${unit}`;
  if (min !== null) return `Từ ${compactVnd(min)}${unit}`;
  if (max !== null) return `Đến ${compactVnd(max)}${unit}`;
  return null;
}

export interface Completeness {
  /** 0 to 100. */
  percent: number;
  /** Names of the parts still empty, in the order the form shows them. */
  missing: string[];
}

/** How much of the profile is filled in. The weights favour what matching needs most. */
export function completeness(profile: ProfilePayload): Completeness {
  const parts: { label: string; weight: number; done: boolean }[] = [
    { label: 'Nghề mong muốn', weight: 30, done: profile.desiredJobTitle.trim() !== '' },
    { label: 'Kỹ năng', weight: 15, done: splitList(profile.skills).length > 0 },
    { label: 'Kinh nghiệm', weight: 10, done: profile.experienceMonths !== null },
    { label: 'Ca làm', weight: 10, done: splitList(profile.preferredShifts).length > 0 },
    { label: 'Khu vực', weight: 20, done: profile.province.trim() !== '' },
    {
      label: 'Mức lương',
      weight: 15,
      done: profile.salaryMinVnd !== null || profile.salaryMaxVnd !== null,
    },
  ];
  return {
    percent: parts.filter((p) => p.done).reduce((sum, p) => sum + p.weight, 0),
    missing: parts.filter((p) => !p.done).map((p) => p.label),
  };
}
