/** Shifts a user can pick. The label is what the profile stores; the code is what the search API understands. */
export const SHIFT_OPTIONS = [
  { label: 'Ca sáng', code: 'morning' },
  { label: 'Ca chiều', code: 'afternoon' },
  { label: 'Ca tối', code: 'evening' },
  { label: 'Cuối tuần', code: 'weekend' },
  { label: 'Linh hoạt', code: 'flexible' },
] as const;

/** API codes for stored shift labels. Free text from older profiles ("Giờ hành chính") has no code and is skipped. */
export function shiftCodes(labels: readonly string[]): string[] {
  const codes = labels
    .map((label) => SHIFT_OPTIONS.find((option) => option.label === label)?.code)
    .filter((code): code is (typeof SHIFT_OPTIONS)[number]['code'] => !!code);
  return [...new Set(codes)];
}
