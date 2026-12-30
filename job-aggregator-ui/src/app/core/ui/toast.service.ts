import { Injectable, signal } from '@angular/core';

export type ToastTone = 'success' | 'error' | 'info' | 'warning';

export interface Toast {
  id: number;
  tone: ToastTone;
  title: string;
  message?: string;
}

/** Short confirmation that an action finished ("Đã lưu hồ sơ"), shown in the corner and gone by itself. */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private nextId = 1;
  private readonly items = signal<readonly Toast[]>([]);
  readonly toasts = this.items.asReadonly();

  success(title: string, message?: string): void {
    this.show('success', title, message);
  }

  error(title: string, message?: string): void {
    this.show('error', title, message, 8000);
  }

  info(title: string, message?: string): void {
    this.show('info', title, message);
  }

  warning(title: string, message?: string): void {
    this.show('warning', title, message, 7000);
  }

  dismiss(id: number): void {
    this.items.update((list) => list.filter((toast) => toast.id !== id));
  }

  private show(tone: ToastTone, title: string, message?: string, duration = 4500): void {
    const id = this.nextId++;
    // Keep at most three on screen; the oldest goes first.
    this.items.update((list) => [...list.slice(-2), { id, tone, title, message }]);
    setTimeout(() => this.dismiss(id), duration);
  }
}
