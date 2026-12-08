import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { JobPost } from '../../models/job.model';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { JobCardComponent } from '../job-card/job-card';

/** Pause between two jobs appearing, and the shorter pause used when many are waiting. */
const REVEAL_MS = 220;
const REVEAL_FAST_MS = 90;

/**
 * Jobs found by the current run. They appear one at a time, in the order the worker found them,
 * even when several arrive between two status checks.
 */
@Component({
  selector: 'app-run-results',
  standalone: true,
  imports: [IconComponent, JobCardComponent],
  templateUrl: './run-results.html',
  styleUrl: './run-results.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RunResultsComponent {
  /** Jobs found so far, in the order they were found. */
  readonly jobs = input<JobPost[]>([]);
  readonly running = input(false);
  /** Number of jobs the user asked for. 0 when unknown. */
  readonly target = input(0);
  readonly expandedJobIds = input<ReadonlySet<string>>(new Set());
  readonly viewSavedLabel = input('Xem tin đã lưu');

  readonly toggleJob = output<string>();
  readonly expandAll = output<void>();
  readonly collapseAll = output<void>();
  readonly viewSaved = output<void>();

  /** The jobs already revealed on screen. */
  protected readonly shown = signal<JobPost[]>([]);

  protected readonly skeletons = computed(() => {
    if (!this.running()) return [] as number[];
    const target = this.target();
    const remaining = target > 0 ? Math.max(0, target - this.shown().length) : 1;
    return Array.from({ length: Math.min(2, remaining) }, (_, index) => index);
  });

  protected readonly percent = computed(() => {
    const target = this.target();
    if (target <= 0) return 0;
    return Math.min(100, Math.round((this.shown().length / target) * 100));
  });

  protected readonly counter = computed(() => {
    const count = this.shown().length;
    const target = this.target();
    return target > 0 ? `${count}/${target}` : `${count}`;
  });

  protected readonly liveText = computed(() => {
    const count = this.shown().length;
    if (this.running()) return `Đã tìm thấy ${count} tin phù hợp.`;
    return count > 0 ? `Hoàn tất, ${count} tin phù hợp.` : 'Không có tin phù hợp.';
  });

  private timer?: ReturnType<typeof setTimeout>;
  private pumping = false;
  private readonly reducedMotion =
    typeof window !== 'undefined' &&
    typeof window.matchMedia === 'function' &&
    window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  constructor() {
    effect(() => {
      const all = this.jobs();
      untracked(() => this.sync(all));
    });
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  private sync(all: JobPost[]): void {
    const current = this.shown();
    const replaced =
      all.length < current.length || (current.length > 0 && all[0]?.id !== current[0].id);
    if (replaced) {
      clearTimeout(this.timer);
      this.pumping = false;
      this.shown.set([]);
    }
    if (this.reducedMotion) {
      this.shown.set(all);
      return;
    }
    if (!this.pumping) this.pump();
  }

  /** Reveals the next waiting job, then schedules the one after it. */
  private pump(): void {
    const all = this.jobs();
    const shown = this.shown();
    if (shown.length >= all.length) {
      this.pumping = false;
      return;
    }
    this.shown.set(all.slice(0, shown.length + 1));
    const waiting = all.length - shown.length - 1;
    if (waiting > 0) {
      this.pumping = true;
      this.timer = setTimeout(() => this.pump(), waiting > 6 ? REVEAL_FAST_MS : REVEAL_MS);
    } else {
      this.pumping = false;
    }
  }
}
