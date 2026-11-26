import { Component, Input, OnChanges, OnDestroy } from '@angular/core';
import { toDataURL } from 'qrcode';

@Component({
  selector: 'app-totp-qr',
  template: `
    @if (image) {
      <p>Mở Google Authenticator → nhấn dấu + → Quét mã QR.</p>
      <img [src]="image" width="256" height="256" alt="Mã QR thiết lập ứng dụng xác thực" />
      <p>Sau khi thêm tài khoản, nhập mã 6 số từ ứng dụng để xác nhận.</p>
    } @else if (failed) {
      <p>Không tạo được mã QR. Bạn có thể dùng khóa nhập tay bên dưới.</p>
    } @else {
      <p>Đang tạo mã QR…</p>
    }
  `,
  styles: `
    :host {
      display: block;
    }
    img {
      display: block;
      max-width: 100%;
      height: auto;
      background: white;
    }
    p {
      line-height: 1.6;
    }
  `,
})
export class TotpQrComponent implements OnChanges, OnDestroy {
  @Input({ required: true }) setupUri = '';
  image = '';
  failed = false;
  private revision = 0;
  async ngOnChanges(): Promise<void> {
    const revision = ++this.revision;
    this.image = '';
    this.failed = false;
    if (!this.setupUri) return;
    try {
      // Encode locally: never send the provisioning secret to a QR image service.
      const image = await toDataURL(this.setupUri, {
        width: 256,
        margin: 4,
        errorCorrectionLevel: 'M',
        color: { dark: '#000000', light: '#ffffff' },
      });
      if (revision === this.revision) this.image = image;
    } catch {
      if (revision === this.revision) this.failed = true;
    }
  }
  ngOnDestroy(): void {
    this.revision++;
    this.image = '';
    this.setupUri = '';
  }
}
