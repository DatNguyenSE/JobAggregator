import { Injectable, signal } from '@angular/core';
@Injectable({ providedIn: 'root' })
export class AppNotice {
  private readonly value = signal('');
  readonly message = this.value.asReadonly();
  show(): void {
    this.value.set(
      'Một phần ứng dụng vừa gặp lỗi. Tải lại trang để tiếp tục, dữ liệu đã lưu không bị mất.',
    );
  }
  dismiss(): void {
    this.value.set('');
  }
}
