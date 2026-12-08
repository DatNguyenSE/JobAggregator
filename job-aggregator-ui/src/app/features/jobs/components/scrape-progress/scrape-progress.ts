import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { JobSearchResponse, ScrapeBreakdown } from '../../models/job.model';
import { stopReasonText } from '../../stop-reason';

const REJECT_LABELS: readonly [keyof ScrapeBreakdown, string][] = [
  ['notRecruitment', 'không phải tin tuyển dụng'],
  ['outsideKeyword', 'ngoài từ khóa'],
  ['outsideWindow', 'ngoài cửa sổ ngày'],
  ['tooOld', 'quá tuổi tối đa'],
  ['outsideExperience', 'ngoài kinh nghiệm hoặc cấp bậc'],
  ['expired', 'đã hết hạn'],
  ['failed', 'lỗi xử lý'],
];

const ACTIVE = ['pending', 'scraping', 'processing'];

/** Extra lines about a scrape run: progress while running, outcome and reasons when finished. */
@Component({
  selector: 'app-scrape-progress',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './scrape-progress.html',
  styleUrl: './scrape-progress.scss',
})
export class ScrapeProgressComponent {
  readonly response = input<JobSearchResponse | null>(null);

  /** Progress line while the run is active; empty when counters are missing (old display stays). */
  readonly progressText = computed(() => {
    const r = this.response();
    if (!r || !ACTIVE.includes(r.status)) return '';
    if (typeof r.matchedCount !== 'number' || !r.targetCount) return '';
    let text = `Đã tìm ${r.matchedCount}/${r.targetCount} tin phù hợp`;
    if (typeof r.examinedCount === 'number') {
      text +=
        typeof r.readCount === 'number'
          ? `, đã xét ${r.examinedCount}/${r.readCount} bài`
          : `, đã xét ${r.examinedCount} bài`;
    }
    return text;
  });

  /** Final outcome line: enough matches, or a shortfall with the stop reason and rejection causes. */
  readonly resultText = computed(() => {
    const r = this.response();
    if (!r || ACTIVE.includes(r.status) || !r.stopReason) return '';
    const b = r.breakdown ?? {};
    if (r.stopReason === 'target_reached') {
      const target = r.targetCount ?? r.matchedCount;
      if (typeof target !== 'number') return '';
      return `Đã đủ ${target} tin phù hợp: ${b.new ?? 0} mới, ${b.updated ?? 0} cập nhật, ${b.unchanged ?? 0} đã có`;
    }
    if (typeof r.matchedCount !== 'number' || !r.targetCount) return '';
    const reason = stopReasonText(r.stopReason);
    const causes = REJECT_LABELS.filter(([key]) => (b[key] ?? 0) > 0).map(
      ([key, label]) => `${b[key]} ${label}`,
    );
    let text = `Chỉ có ${r.matchedCount}/${r.targetCount} tin phù hợp`;
    if (reason) text += `. ${reason}`;
    if (causes.length) text += `. Đã loại: ${causes.join(', ')}`;
    return text;
  });

  /** Jobs saved to the catalog that fall outside this run's criteria. */
  readonly storedExtra = computed(() => {
    const r = this.response();
    if (!r || ACTIVE.includes(r.status)) return 0;
    const b = r.breakdown;
    return b ? (b.expired ?? 0) + (b.outsideKeyword ?? 0) + (b.outsideExperience ?? 0) : 0;
  });
}
