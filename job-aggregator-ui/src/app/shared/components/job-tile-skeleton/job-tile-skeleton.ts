import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * A grey stand-in for a job tile (features/jobs/components/job-tile), with the same blocks in the same places:
 * logo and title, pay, location and terms, occupation tags, footer. Purely decorative (aria-hidden); the page
 * around it announces that it is loading.
 */
@Component({
  selector: 'app-job-tile-skeleton',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
  template: `
    <div class="head">
      <span class="sk logo"></span>
      <div class="titles">
        <span class="sk" style="width: 88%; height: 15px"></span>
        <span class="sk" style="width: 56%; height: 15px"></span>
        <span class="sk" style="width: 42%; height: 11px; margin-top: 4px"></span>
      </div>
    </div>
    <span class="sk" style="width: 112px; height: 16px"></span>
    <div class="lines">
      <span class="sk" style="width: 58%; height: 12px"></span>
      <span class="sk" style="width: 44%; height: 12px"></span>
    </div>
    <div class="end">
      <div class="row">
        <span class="sk" style="width: 76px; height: 20px"></span>
        <span class="sk" style="width: 64px; height: 20px"></span>
      </div>
      <div class="foot">
        <span class="sk" style="width: 38%; height: 11px"></span>
        <span class="sk sk-round" style="width: 78px; height: 20px"></span>
      </div>
    </div>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 16px;
      /* Height of a typical tile: two-line title, pay, two lines of terms, tags, footer. */
      min-height: 284px;
      box-sizing: border-box;
      padding: 18px 16px 14px;
      border: 1px solid var(--border-color);
      border-radius: var(--radius-lg);
      background: var(--surface-color);
    }
    .head {
      display: flex;
      gap: 12px;
    }
    .logo {
      flex: none;
      width: 48px;
      height: 48px;
      border-radius: var(--radius-md);
    }
    .titles,
    .lines {
      display: flex;
      flex: 1;
      flex-direction: column;
      gap: 8px;
    }
    .titles {
      padding-top: 3px;
    }
    .end {
      display: flex;
      flex-direction: column;
      gap: 12px;
      margin-top: auto;
    }
    .row {
      display: flex;
      gap: 6px;
    }
    .foot {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding-top: 12px;
      border-top: 1px solid var(--border-color);
    }
    @media (max-width: 640px) {
      :host {
        padding: 16px 16px 12px;
      }
    }
  `,
})
export class JobTileSkeletonComponent {}
