import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { RunStatsResponse } from '../../models/job.model';
import {
  dayBars,
  fillPercent,
  niceMax,
  sourceLabel,
  stopReasonLabel,
  withShare,
} from '../../utils/run-stats';

/**
 * The statistics block of the run history page: headline numbers, new/updated jobs per day as a bar chart,
 * and runs by source, stop reason, Facebook group and keyword. Charts are plain HTML/CSS (no chart library);
 * each one also has a text form for screen readers.
 */
@Component({
  selector: 'app-run-stats',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DecimalPipe],
  templateUrl: './run-stats.html',
  styleUrl: './run-stats.scss',
})
export class RunStatsComponent {
  readonly stats = input.required<RunStatsResponse>();

  protected readonly totals = computed(() => this.stats().totals);
  protected readonly fill = computed(() => fillPercent(this.totals()));
  protected readonly axisTop = computed(() =>
    niceMax(Math.max(0, ...this.stats().daily.map((d) => d.newJobs + d.updatedJobs))),
  );
  protected readonly bars = computed(() => dayBars(this.stats().daily, this.axisTop()));
  protected readonly activeDays = computed(
    () => this.stats().daily.filter((d) => d.runs > 0).length,
  );
  protected readonly sources = computed(() =>
    withShare(this.stats().bySource).map((row) => ({ ...row, label: sourceLabel(row.name) })),
  );
  protected readonly reasons = computed(() =>
    withShare(this.stats().stopReasons).map((row) => ({
      ...row,
      label: stopReasonLabel(row.name),
      tone:
        row.name === 'target_reached'
          ? 'good'
          : row.name === 'failed' || row.name === 'time_limit_reached'
            ? 'bad'
            : 'warn',
    })),
  );
  protected readonly topGroups = computed(() => this.ranked(this.stats().topGroups));
  protected readonly topKeywords = computed(() => this.ranked(this.stats().topKeywords));

  /** Bars scaled to the busiest row of the list. */
  private ranked(rows: RunStatsResponse['topGroups']) {
    const most = Math.max(1, ...rows.map((row) => row.runs));
    return rows.map((row) => ({ ...row, percent: (row.runs / most) * 100 }));
  }
}
