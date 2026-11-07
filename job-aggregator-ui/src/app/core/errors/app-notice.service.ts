import { Injectable, signal } from '@angular/core';
@Injectable({ providedIn: 'root' })
export class AppNotice {
  private readonly value = signal('');
  readonly message = this.value.asReadonly();
  show(): void {
    this.value.set('Ứng dụng gặp lỗi không mong đợi. Vui lòng tải lại trang.');
  }
  dismiss(): void {
    this.value.set('');
  }
}
