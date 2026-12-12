import { ChangeDetectionStrategy, Component } from '@angular/core';
import { JobTileSkeletonComponent } from '../../shared/components/job-tile-skeleton/job-tile-skeleton';

/**
 * The whole app in grey while the first page waits for the API (GET /me on a cold Lambda can take seconds).
 * Same grid as the signed-in shell: sidebar, top bar, then a page like Home (title, tabs, filters, job tiles),
 * so the real page slides into shapes the user already expects.
 */
@Component({
  selector: 'app-skeleton',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [JobTileSkeletonComponent],
  host: { role: 'status', 'aria-live': 'polite', 'aria-busy': 'true' },
  template: `
    <span class="visually-hidden">Đang tải GomViec…</span>
    <aside class="side" aria-hidden="true">
      <div class="brand">
        <img src="logo_mark.png" alt="" width="30" height="34" />
        <div class="brand-text">
          <span class="sk" style="width: 84px; height: 14px"></span>
          <span class="sk" style="width: 112px; height: 10px"></span>
        </div>
      </div>
      <div class="nav">
        @for (width of navWidths; track $index) {
          <div class="nav-item" [class.active]="$first">
            <span class="sk icon"></span>
            <span class="sk label" [style.width.px]="width"></span>
          </div>
        }
      </div>
      <div class="user">
        <span class="sk sk-round avatar"></span>
        <div class="user-text">
          <span class="sk" style="width: 120px; height: 12px"></span>
          <span class="sk" style="width: 48px; height: 10px"></span>
        </div>
      </div>
    </aside>
    <div class="main" aria-hidden="true">
      <div class="top">
        <span class="sk" style="width: 150px; height: 13px"></span>
        <div class="top-actions">
          <span class="sk sk-round search"></span>
          <span class="sk sk-round dot"></span>
          <span class="sk sk-round dot"></span>
          <span class="sk sk-round dot big"></span>
        </div>
      </div>
      <div class="head">
        <div class="head-text">
          <span class="sk" style="width: 240px; height: 28px"></span>
          <span class="sk" style="width: 170px; height: 13px"></span>
        </div>
        <div class="head-actions">
          <span class="sk" style="width: 176px; height: 38px"></span>
          <span class="sk" style="width: 118px; height: 38px"></span>
        </div>
      </div>
      <div class="tabs">
        <span class="sk" style="width: 44px; height: 14px"></span>
        <span class="sk" style="width: 78px; height: 14px"></span>
        <span class="sk" style="width: 104px; height: 14px"></span>
      </div>
      <div class="filters">
        @for (width of filterWidths; track $index) {
          <span class="sk sk-round" [style.width.px]="width" style="height: 32px"></span>
        }
      </div>
      <div class="grid">
        @for (n of tiles; track n) {
          <app-job-tile-skeleton />
        }
      </div>
    </div>
  `,
  styles: `
    :host {
      display: grid;
      grid-template-columns: var(--sidebar-w) minmax(0, 1fr);
      gap: 20px;
      min-height: 100vh;
      padding: 16px;
      box-sizing: border-box;
    }
    .side {
      position: sticky;
      top: 16px;
      display: flex;
      flex-direction: column;
      height: calc(100vh - 32px);
      padding: 18px 12px 12px;
      box-sizing: border-box;
      background: var(--sage);
      border: 1px solid var(--sage-strong);
      border-radius: var(--radius-lg);
      overflow: hidden;
    }
    .brand {
      display: flex;
      align-items: center;
      gap: 10px;
      padding: 0 10px 20px;
      img {
        filter: drop-shadow(0 0 0.75px rgb(0 0 0 / 0.35));
      }
    }
    .brand-text,
    .user-text,
    .head-text {
      display: flex;
      flex-direction: column;
      gap: 7px;
    }
    .nav {
      display: flex;
      flex-direction: column;
      gap: 2px;
    }
    .nav-item {
      display: flex;
      align-items: center;
      gap: 12px;
      padding: 12px;
      border: 1px solid transparent;
      border-radius: var(--radius-sm);
      &.active {
        background: var(--surface-color);
        border-color: var(--sage-strong);
      }
    }
    .icon {
      flex: none;
      width: 18px;
      height: 18px;
      border-radius: 5px;
    }
    .label {
      height: 12px;
    }
    .user {
      display: flex;
      align-items: center;
      gap: 10px;
      margin-top: auto;
      padding: 10px;
      background: var(--surface-color);
      border: 1px solid var(--sage-strong);
      border-radius: var(--radius-md);
    }
    .avatar {
      flex: none;
      width: 36px;
      height: 36px;
    }
    .main {
      display: flex;
      flex-direction: column;
      gap: 18px;
      min-width: 0;
      max-width: var(--content-max);
    }
    .top,
    .head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 16px;
    }
    .top {
      padding: 10px 0 6px;
    }
    .top-actions,
    .head-actions {
      display: flex;
      align-items: center;
      gap: 10px;
    }
    .search {
      width: 260px;
      height: 38px;
    }
    .dot {
      width: 32px;
      height: 32px;
      &.big {
        width: 40px;
        height: 40px;
      }
    }
    .tabs {
      display: flex;
      gap: 28px;
      padding-bottom: 12px;
      border-bottom: 1px solid var(--border-color);
    }
    .filters {
      display: flex;
      flex-wrap: wrap;
      gap: 8px;
    }
    .grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(300px, 1fr));
      gap: 14px;
    }
    /* Collapsed sidebar: icons only (the choice is applied before first paint, see index.html). */
    :host-context(:root[data-sidebar='collapsed']) {
      .brand-text,
      .label,
      .user-text {
        display: none;
      }
      .brand,
      .nav-item,
      .user {
        justify-content: center;
      }
      .brand {
        padding: 0 0 20px;
      }
    }
    @media (max-width: 900px) {
      :host {
        grid-template-columns: minmax(0, 1fr);
        padding: 10px;
      }
      .side,
      .search,
      .head-actions {
        display: none;
      }
    }
  `,
})
export class AppSkeletonComponent {
  protected readonly navWidths = [76, 92, 70, 96, 84, 108, 122];
  protected readonly filterWidths = [104, 104, 90, 112, 126, 120];
  protected readonly tiles = [1, 2, 3, 4, 5, 6];
}
