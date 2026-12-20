import { DOCUMENT } from '@angular/common';
import { Injectable, effect, inject, signal } from '@angular/core';

export type Theme = 'light' | 'dark';

const STORAGE_KEY = 'job-aggregator.theme';
const THEME_COLOR: Record<Theme, string> = { light: '#f4f6f8', dark: '#0d1117' };

/** Light/dark preference. Falls back to the OS setting until the user picks one. */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly current = signal<Theme>(this.initial());
  readonly theme = this.current.asReadonly();

  constructor() {
    effect(() => {
      const theme = this.current();
      this.document.documentElement.dataset['theme'] = theme;
      this.document
        .querySelector('meta[name="theme-color"]')
        ?.setAttribute('content', THEME_COLOR[theme]);
    });
  }

  /**
   * Switches theme. With `origin` (the clicked button), the new theme spreads from that point
   * across the page as a growing circle, using the View Transitions API when available.
   */
  toggle(origin?: HTMLElement): void {
    const next: Theme = this.current() === 'dark' ? 'light' : 'dark';
    const doc = this.document;
    const apply = () => {
      this.current.set(next);
      // Apply now: the transition snapshots the page right after this callback returns.
      doc.documentElement.dataset['theme'] = next;
    };
    const start = (doc as Document & { startViewTransition?: (cb: () => void) => ViewTransition })
      .startViewTransition;
    if (origin && start && this.canAnimate()) {
      const rect = origin.getBoundingClientRect();
      const x = rect.left + rect.width / 2;
      const y = rect.top + rect.height / 2;
      const radius = Math.hypot(
        Math.max(x, window.innerWidth - x),
        Math.max(y, window.innerHeight - y),
      );
      const root = doc.documentElement;
      // Component transitions (background, color) would otherwise run inside the snapshot and
      // add repaint work on every element during the reveal.
      root.classList.add('theme-switching');
      const transition = start.call(doc, apply);
      transition.ready
        .then(() => {
          root.animate(
            { clipPath: [`circle(0px at ${x}px ${y}px)`, `circle(${radius}px at ${x}px ${y}px)`] },
            {
              duration: window.innerWidth < 640 ? 420 : 600,
              easing: 'cubic-bezier(0.4, 0, 0.2, 1)',
              pseudoElement: '::view-transition-new(root)',
            },
          );
        })
        .catch(() => undefined);
      transition.finished.finally(() => root.classList.remove('theme-switching'));
    } else {
      apply();
    }
    this.save(next);
  }

  /** The reveal is skipped for reduced-motion users and weak devices, where a full-page snapshot can stutter. */
  private canAnimate(): boolean {
    if (
      typeof matchMedia === 'function' &&
      matchMedia('(prefers-reduced-motion: reduce)').matches
    ) {
      return false;
    }
    const nav = navigator as Navigator & { deviceMemory?: number };
    if (nav.deviceMemory !== undefined && nav.deviceMemory <= 2) return false;
    return (nav.hardwareConcurrency ?? 8) > 2;
  }
  private save(next: Theme): void {
    try {
      localStorage.setItem(STORAGE_KEY, next);
    } catch {
      /* Storage may be unavailable; the choice then lasts for this session only. */
    }
  }

  private initial(): Theme {
    try {
      const saved = localStorage.getItem(STORAGE_KEY);
      if (saved === 'light' || saved === 'dark') return saved;
    } catch {
      /* Fall through to the OS preference. */
    }
    return typeof matchMedia === 'function' && matchMedia('(prefers-color-scheme: dark)').matches
      ? 'dark'
      : 'light';
  }
}
