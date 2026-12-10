import { foldText } from '../../../shared/utils/text';

/** What the form edits and the API stores. Skills and shifts are one comma-separated string each. */
export interface ProfilePayload {
  /** Labels from the shared occupation catalog. */
  desiredOccupations: string[];
  skills: string;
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

/** True when the profile has anything the home filter could use. */
export function hasProfileData(profile: ProfilePayload): boolean {
  return (
    profile.desiredOccupations.length > 0 ||
    splitList(profile.skills).length > 0 ||
    profile.province.trim() !== '' ||
    splitList(profile.preferredShifts).length > 0 ||
    profile.salaryMinVnd !== null ||
    profile.salaryMaxVnd !== null
  );
}

export interface Completeness {
  /** 0 to 100. */
  percent: number;
  /** Names of the parts still empty, in the order the form shows them. */
  missing: string[];
}

/** How much of the profile is filled in. Nothing is required; this only shows progress. */
export function completeness(profile: ProfilePayload): Completeness {
  const parts: { label: string; weight: number; done: boolean }[] = [
    { label: 'Ngành nghề', weight: 30, done: profile.desiredOccupations.length > 0 },
    { label: 'Kỹ năng', weight: 15, done: splitList(profile.skills).length > 0 },
    { label: 'Khu vực', weight: 25, done: profile.province.trim() !== '' },
    { label: 'Ca làm', weight: 15, done: splitList(profile.preferredShifts).length > 0 },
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
