import { ChangeDetectionStrategy, Component } from '@angular/core';

/**
 * A grey stand-in for a job tile (features/jobs/components/job-tile), with the same blocks in the same places:
 * logo and title, salary, location and type, occupation tags, footer. Purely decorative (aria-hidden); the page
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
        <span class="sk" style="width: 82%; height: 15px"></span>
        <span class="sk" style="width: 52%; height: 15px"></span>
        <span class="sk" style="width: 38%; height: 11px"></span>
      </div>
    </div>
    <span class="sk sk-round" style="width: 128px; height: 24px"></span>
    <div class="row">
      <span class="sk sk-round" style="width: 46%; height: 22px"></span>
      <span class="sk sk-round" style="width: 28%; height: 22px"></span>
    </div>
    <div class="row">
      <span class="sk" style="width: 34%; height: 18px"></span>
      <span class="sk" style="width: 30%; height: 18px"></span>
    </div>
    <div class="foot">
      <span class="sk" style="width: 30%; height: 11px"></span>
      <span class="sk" style="width: 18%; height: 11px"></span>
    </div>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 14px;
      padding: 18px;
      border: 1px solid var(--border-color);
      border-radius: var(--radius-lg);
      background: var(--surface-color);
      min-height: 214px;
      box-sizing: border-box;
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
    .titles {
      display: flex;
      flex: 1;
      flex-direction: column;
      gap: 7px;
      padding-top: 2px;
    }
    .row {
      display: flex;
      gap: 8px;
    }
    .foot {
      display: flex;
      justify-content: space-between;
      margin-top: auto;
      padding-top: 12px;
      border-top: 1px solid var(--border-color);
    }
  `,
})
export class JobTileSkeletonComponent {}
