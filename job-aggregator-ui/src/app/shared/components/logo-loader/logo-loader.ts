import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Width-to-height ratio of the logo's viewBox (314 x 360). */
const ASPECT = 360 / 314;

/**
 * Loading indicator built from the three-layer GomViec mark. The layers drop in from above,
 * bottom layer first, then middle, then top; the whole mark then fades out and the cycle repeats.
 * The geometry is mirrored in the boot splash in src/index.html, so keep the two in step.
 */
@Component({
  selector: 'app-logo-loader',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<svg
      [attr.width]="size()"
      [attr.height]="height()"
      viewBox="0 0 314 360"
      aria-hidden="true"
      focusable="false"
    >
      <path class="layer layer-base" d="M26 254 157 332 288 254" />
      <path class="layer layer-mid" d="M26 173 157 251 288 173" />
      <g class="layer layer-top">
        <path class="top-edge" d="M157 18 295 97 157 175 18 97Z" />
        <path class="top-fill" d="M157 18 295 97 157 175 18 97Z" />
      </g>
    </svg>
    @if (label()) {
      <p class="label" role="status">
        {{ label()
        }}<span class="dots" aria-hidden="true"><span>.</span><span>.</span><span>.</span></span>
      </p>
    }`,
  styleUrl: './logo-loader.scss',
})
export class LogoLoaderComponent {
  /**
   * Text under the mark. The animated dots are appended, so leave them out. An empty string
   * shows the mark alone; the caller then owns the text and its role="status".
   */
  readonly label = input('Đang tải');
  /** Width of the mark in pixels. */
  readonly size = input(56);
  protected readonly height = computed(() => Math.round(this.size() * ASPECT));
}
