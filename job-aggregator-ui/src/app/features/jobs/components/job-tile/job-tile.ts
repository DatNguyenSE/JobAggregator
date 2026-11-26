import { Component, computed, input } from '@angular/core';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { JobPost } from '../../models/job.model';
import { formatPosted, formatSalary } from '../../utils/job-format';

/** Words that start many Vietnamese company names and make poor avatar initials. */
const COMPANY_NOISE = new Set([
  'công',
  'ty',
  'cổ',
  'phần',
  'tnhh',
  'cp',
  'mtv',
  'một',
  'thành',
  'viên',
  'hộ',
  'kinh',
  'doanh',
  'dn',
  'tư',
  'nhân',
  'chi',
  'nhánh',
  'tập',
  'đoàn',
]);

/** Compact job card for browsing the stored job catalog. */
@Component({
  selector: 'app-job-tile',
  imports: [IconComponent],
  templateUrl: './job-tile.html',
  styleUrl: './job-tile.scss',
})
export class JobTileComponent {
  readonly job = input.required<JobPost>();

  readonly isFacebook = computed(() => this.job().platform?.toLowerCase() === 'facebook');
  readonly sourceLabel = computed(() => (this.isFacebook() ? 'Nhóm Facebook' : 'Vieclam24h'));

  readonly initial = computed(() => {
    const { employerName, title } = this.job();
    const word = (employerName ?? '')
      .split(/\s+/)
      .find((w) => w && !COMPANY_NOISE.has(w.toLowerCase()));
    return (word ?? title ?? '?').trim().charAt(0).toUpperCase() || '?';
  });

  /** Stable hue per employer so the same company always gets the same avatar colour. */
  readonly hue = computed(() => {
    const seed = this.job().employerName || this.job().title || '';
    let hash = 0;
    for (const char of seed) hash = (hash * 31 + char.charCodeAt(0)) % 360;
    return hash;
  });

  readonly salary = computed(() => formatSalary(this.job().salaryInfo));
  readonly posted = computed(() => formatPosted(this.job().postedDate));
  readonly tags = computed(() => (this.job().roles ?? []).filter(Boolean).slice(0, 3));
  readonly experience = computed(() => {
    const value = this.job().experience?.trim();
    return value && !/^không yêu cầu$/i.test(value) ? value : '';
  });
}
