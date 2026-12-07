/**
 * Sample data for the admin overview chart. The backend has no statistics endpoint yet, so the
 * chart renders this series and labels it "Dữ liệu mẫu". Replace it with an API call when one exists.
 */
export interface ScrapeTrendPoint {
  label: string;
  vieclam24h: number;
  facebook: number;
}

export const SEEDED_SCRAPE_TREND: readonly ScrapeTrendPoint[] = [
  { label: 'T2', vieclam24h: 120, facebook: 64 },
  { label: 'T3', vieclam24h: 148, facebook: 82 },
  { label: 'T4', vieclam24h: 96, facebook: 71 },
  { label: 'T5', vieclam24h: 172, facebook: 95 },
  { label: 'T6', vieclam24h: 205, facebook: 118 },
  { label: 'T7', vieclam24h: 88, facebook: 46 },
  { label: 'CN', vieclam24h: 52, facebook: 31 },
];
