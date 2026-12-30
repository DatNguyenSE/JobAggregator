import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';

@Component({
  selector: 'app-not-found',
  imports: [RouterLink, IconComponent, StatePanelComponent],
  template: `
    <main class="nf">
      <p class="nf-code" aria-hidden="true">404</p>
      <app-state-panel
        size="page"
        icon="searchX"
        tone="info"
        heading="Không tìm thấy trang này"
        message="Đường dẫn có thể đã bị gõ sai, hoặc trang đã được chuyển đi nơi khác."
        [hints]="[]"
      >
        <a routerLink="/" class="btn btn-primary btn-lg">
          <app-icon name="home" [size]="18" />Về trang chủ
        </a>
        <button type="button" class="btn btn-secondary btn-lg" (click)="back()">
          <app-icon name="arrowLeft" [size]="18" />Quay lại trang trước
        </button>
      </app-state-panel>
    </main>
  `,
  styles: `
    .nf {
      position: relative;
      display: grid;
      place-items: center;
      min-height: calc(100vh - 120px);
      padding: 24px;
      overflow: hidden;
    }
    .nf-code {
      position: absolute;
      top: 50%;
      left: 50%;
      margin: 0;
      transform: translate(-50%, -58%);
      color: var(--primary-light);
      font-size: clamp(9rem, 26vw, 18rem);
      font-weight: 800;
      letter-spacing: -0.06em;
      line-height: 1;
      pointer-events: none;
      user-select: none;
    }
    app-state-panel {
      position: relative;
    }
  `,
})
export class NotFoundPage {
  back(): void {
    history.back();
  }
}
