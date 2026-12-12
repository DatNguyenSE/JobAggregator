import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { matchedText, stopReasonText } from '../../stop-reason';

/** What a scrape run row shows; both the usage history and the run history items have these fields. */
export interface RunRowData {
  platform: string;
  groupName: string | null;
  keyword?: string | null;
  location?: string | null;
  createdAt: string;
  status: string;
  requestedLimit: number;
  fetchedCount: number;
  insertedCount: number;
  updatedCount: number;
  matchedCount?: number;
  stopReason?: string | null;
}

const STATUS_TEXT: Record<string, string> = {
  pending: 'Đang chờ',
  scraping: 'Đang lấy tin',
  processing: 'Đang xử lý',
  complete: 'Hoàn tất',
  partial: 'Hoàn tất một phần',
  failed: 'Lỗi',
};

/**
 * One scrape run: source badge, what it scraped (group or keyword, plus area), when, what it found, why it
 * stopped and its status. Extra pills or buttons for the row go in the content slot, next to the status.
 */
@Component({
  selector: 'app-run-row',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, IconComponent],
  templateUrl: './run-row.html',
  styleUrl: './run-row.scss',
})
export class RunRowComponent {
  readonly run = input.required<RunRowData>();
  /** Time format for the row: just the hour when the list is already grouped by day. */
  readonly timeFormat = input('HH:mm');

  protected readonly facebook = computed(() => this.run().platform === 'facebook');
  protected readonly target = computed(() => {
    const run = this.run();
    if (this.facebook()) return run.groupName || 'Nhóm Facebook';
    return run.keyword ? `Từ khóa "${run.keyword}"` : 'Vieclam24h';
  });
  protected readonly detail = computed(() => {
    const run = this.run();
    if (this.facebook()) {
      return run.keyword ? `Tìm theo từ khóa "${run.keyword}"` : 'Đọc các bài mới nhất của nhóm';
    }
    return run.location ? `Vieclam24h · ${run.location}` : 'Vieclam24h · toàn quốc';
  });
  protected readonly matched = computed(() =>
    matchedText(this.run().matchedCount, this.run().requestedLimit),
  );
  protected readonly stopReason = computed(() => stopReasonText(this.run().stopReason));
  protected readonly statusText = computed(
    () => STATUS_TEXT[this.run().status] ?? this.run().status,
  );
}
