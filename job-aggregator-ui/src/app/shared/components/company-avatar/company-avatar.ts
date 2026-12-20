import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';

/** Words that start many Vietnamese company names and make poor avatar initials. */
const COMPANY_NOISE = new Set([
  'công',
  'ty',
  'cổ',
  'phần',
  'tnhh',
  'cp',
  'mtv',
  'một',
  'thành',
  'viên',
  'hộ',
  'kinh',
  'doanh',
  'dn',
  'tư',
  'nhân',
  'chi',
  'nhánh',
  'tập',
  'đoàn',
  'và',
  'thương',
  'mại',
  'dịch',
  'vụ',
  'sản',
  'xuất',
]);

/**
 * The name to print inside the fallback tile: the company name without the legal-form words that
 * start it ("Công Ty TNHH Licon" becomes "Licon"). Falls back to the full name, then to `fallback`.
 */
export function companyLabel(name: string | null | undefined, fallback = ''): string {
  const full = (name ?? '').trim().replace(/\s+/g, ' ');
  const words = full.split(' ').filter(Boolean);
  const start = words.findIndex((w) => !COMPANY_NOISE.has(w.toLowerCase()));
  return (start > 0 ? words.slice(start).join(' ') : full) || fallback.trim() || '?';
}

/** Stable hue per company so the same name always gets the same colour. */
export function companyHue(seed: string): number {
  let hash = 0;
  for (const char of seed) hash = (hash * 31 + char.charCodeAt(0)) % 360;
  return hash;
}

/**
 * Company logo when the source provides one; otherwise a coloured tile that prints the company name.
 * A logo that fails to load falls back to the tile, so a broken CDN link never leaves a gap.
 */
@Component({
  selector: 'app-company-avatar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (showLogo()) {
      <img
        class="logo-img"
        [src]="logoUrl()"
        alt=""
        loading="lazy"
        decoding="async"
        referrerpolicy="no-referrer"
        (error)="failedUrl.set(logoUrl())"
      />
    } @else {
      <span class="tile" [attr.data-len]="sizeClass()" [style.--h]="hue()" [attr.title]="label()">{{
        label()
      }}</span>
    }
  `,
  styles: `
    :host {
      display: inline-flex;
      flex: none;
      width: var(--avatar-size, 44px);
      height: var(--avatar-size, 44px);
    }
    .logo-img,
    .tile {
      width: 100%;
      height: 100%;
      border-radius: calc(var(--avatar-size, 44px) * 0.24);
      box-sizing: border-box;
    }
    .logo-img {
      padding: 3px;
      object-fit: contain;
      background: #fff;
      border: 1px solid var(--border-color);
    }
    .tile {
      display: grid;
      place-items: center;
      background: linear-gradient(135deg, hsl(var(--h) 52% 50%), hsl(calc(var(--h) + 28) 58% 38%));
      color: #fff;
      padding: 3px;
      overflow: hidden;
      font-size: calc(var(--avatar-size, 44px) * 0.3);
      font-weight: 700;
      line-height: 1.1;
      text-align: center;
      overflow-wrap: anywhere;
      text-shadow: 0 1px 1px rgb(0 0 0 / 0.2);
    }
    .tile[data-len='m'] {
      font-size: calc(var(--avatar-size, 44px) * 0.2);
    }
    .tile[data-len='l'] {
      font-size: calc(var(--avatar-size, 44px) * 0.16);
    }
    .tile[data-len='xl'] {
      font-size: calc(var(--avatar-size, 44px) * 0.135);
      font-weight: 600;
    }
  `,
})
export class CompanyAvatarComponent {
  readonly name = input<string | null | undefined>('');
  /** Printed in the tile when the company name is missing. */
  readonly fallback = input('');
  readonly logoUrl = input<string | null | undefined>(null);

  protected readonly failedUrl = signal<string | null | undefined>(null);
  protected readonly showLogo = computed(
    () => !!this.logoUrl() && this.failedUrl() !== this.logoUrl(),
  );
  protected readonly label = computed(() => companyLabel(this.name(), this.fallback()));
  /** Longer names get a smaller font so the whole name fits inside the tile. */
  protected readonly sizeClass = computed(() => {
    const length = this.label().length;
    return length <= 6 ? 's' : length <= 14 ? 'm' : length <= 26 ? 'l' : 'xl';
  });
  protected readonly hue = computed(() => companyHue(this.name() || this.fallback()));
}
