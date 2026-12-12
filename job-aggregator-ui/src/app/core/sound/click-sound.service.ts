import { DOCUMENT } from '@angular/common';
import { Injectable, inject, signal } from '@angular/core';

const STORAGE_KEY = 'job-aggregator.sound';
const CLICKABLE =
  'button, a[href], [role="button"], [role="option"], [role="tab"], [role="menuitem"], summary';
/** Minimum gap between two sounds, so a fast double tap does not stack into a buzz. */
const MIN_GAP_MS = 60;
const SOUND_URL = '/sounds/click.wav';
const VOLUME = 0.6;

/**
 * A click sound (public/sounds/click.wav) on every click of a button or link, played with Web Audio (no
 * extra library). Add `data-no-sound` to an element to keep it silent.
 */
@Injectable({ providedIn: 'root' })
export class ClickSoundService {
  private readonly document = inject(DOCUMENT);
  private readonly on = signal(this.initial());
  readonly enabled = this.on.asReadonly();

  private ctx?: AudioContext;
  private lastAt = 0;
  private decoded?: Promise<AudioBuffer | undefined>;
  private started = false;

  /** Starts listening for clicks. Safe to call more than once. */
  start(): void {
    if (this.started) return;
    this.started = true;
    this.document.addEventListener('click', (event) => this.onClick(event), true);
  }

  setEnabled(value: boolean): void {
    this.on.set(value);
    try {
      localStorage.setItem(STORAGE_KEY, value ? 'on' : 'off');
    } catch {
      /* Storage may be unavailable; the choice then lasts for this session only. */
    }
    if (value) this.play();
  }

  private onClick(event: Event): void {
    if (!this.on() || !(event.target instanceof Element)) return;
    const target = event.target.closest<HTMLElement>(CLICKABLE);
    if (!target || target.closest('[data-no-sound]')) return;
    if (target.hasAttribute('disabled') || target.getAttribute('aria-disabled') === 'true') return;
    this.play();
  }

  private play(): void {
    const now = performance.now();
    if (now - this.lastAt < MIN_GAP_MS) return;
    this.lastAt = now;
    const ctx = this.context();
    if (!ctx) return;
    if (ctx.state === 'suspended') void ctx.resume();
    void this.buffer(ctx).then((buffer) => {
      if (!buffer) return;
      const source = ctx.createBufferSource();
      const gain = ctx.createGain();
      source.buffer = buffer;
      gain.gain.value = VOLUME;
      source.connect(gain).connect(ctx.destination);
      source.onended = () => {
        source.disconnect();
        gain.disconnect();
      };
      source.start();
    });
  }

  /** Downloads and decodes the sound once; later clicks reuse it. */
  private buffer(ctx: AudioContext): Promise<AudioBuffer | undefined> {
    this.decoded ??= fetch(SOUND_URL)
      .then((response) => (response.ok ? response.arrayBuffer() : Promise.reject(response.status)))
      .then((data) => ctx.decodeAudioData(data))
      .catch(() => {
        // Retry on the next click instead of staying silent for the whole session.
        this.decoded = undefined;
        return undefined;
      });
    return this.decoded;
  }
  private context(): AudioContext | undefined {
    if (this.ctx) return this.ctx;
    const Ctor =
      window.AudioContext ??
      (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
    if (!Ctor) return undefined;
    try {
      // Created inside a click, so the browser allows it to play.
      this.ctx = new Ctor({ latencyHint: 'interactive' });
    } catch {
      return undefined;
    }
    return this.ctx;
  }

  private initial(): boolean {
    try {
      return localStorage.getItem(STORAGE_KEY) !== 'off';
    } catch {
      return true;
    }
  }
}
