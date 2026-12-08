const STOP_REASON_TEXT: Record<string, string> = {
  target_reached: 'Đã đủ số tin yêu cầu',
  source_exhausted: 'Nguồn không còn tin phù hợp',
  read_cap_reached: 'Đã đọc tối đa số bài cho phép',
  time_limit_reached: 'Hết thời gian xử lý, có thể xử lý lại',
  failed: 'Có lỗi khi xử lý',
};

/** Vietnamese text for a run's stop reason; empty when the reason is missing or unknown. */
export function stopReasonText(reason: string | null | undefined): string {
  return reason ? (STOP_REASON_TEXT[reason] ?? '') : '';
}

/** "7/10 tin phù hợp", or empty for older runs without a matched count. */
export function matchedText(matched: number | null | undefined, requested: number): string {
  return typeof matched === 'number' ? `${matched}/${requested} tin phù hợp` : '';
}
