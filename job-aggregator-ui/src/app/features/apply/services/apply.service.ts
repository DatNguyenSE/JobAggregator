import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, switchMap } from 'rxjs';
import { API_BASE_URL } from '../../../core/config/api.config';

export interface CvInfo {
  fileName: string;
  sizeBytes: number;
  uploadedAt: string;
}

export interface CvState {
  configured: boolean;
  cv: CvInfo | null;
  maxBytes: number;
}

interface CvUpload {
  uploadUrl: string;
  key: string;
  expiresAt: string;
  maxBytes: number;
  contentType: string;
}

export interface ApplyTemplate {
  body: string | null;
  variables: string[];
}

export interface GmailStatus {
  configured: boolean;
  connected: boolean;
  email: string | null;
  needsReconnect: boolean;
}

/** Codes the server uses for what is still missing before an application can be sent. */
export type ApplyNeed =
  | 'full_name'
  | 'cv'
  | 'template'
  | 'gmail'
  | 'gmail_reconnect'
  | 'contact_email'
  | 'not_configured';

export interface ApplyPreview {
  from: string | null;
  to: string | null;
  subject: string;
  body: string;
  cvFileName: string | null;
  cvSizeBytes: number | null;
  missing: ApplyNeed[];
  sentToday: number;
  dailyLimit: number;
}

export interface ApplySend {
  to: string;
  subject: string;
  body: string;
}

/** Apply by email: the CV, the cover letter template, the Gmail permission, and sending per job. */
@Injectable({ providedIn: 'root' })
export class ApplyService {
  private readonly http = inject(HttpClient);
  private readonly api = inject(API_BASE_URL);

  getCv(): Observable<CvState> {
    return this.http.get<CvState>(`${this.api}account/cv`);
  }

  /** Uploads the PDF straight to storage with a signed URL, then asks the server to check and keep it. */
  uploadCv(file: File): Observable<{ cv: CvInfo }> {
    return this.http.post<CvUpload>(`${this.api}account/cv/upload-url`, {}).pipe(
      switchMap((upload) =>
        // Not an application API URL, so no access token is attached to it.
        this.http
          .put(upload.uploadUrl, file, { headers: { 'Content-Type': upload.contentType } })
          .pipe(
            switchMap(() =>
              this.http.post<{ cv: CvInfo }>(`${this.api}account/cv`, {
                key: upload.key,
                fileName: file.name,
              }),
            ),
          ),
      ),
    );
  }

  getTemplate(): Observable<ApplyTemplate> {
    return this.http.get<ApplyTemplate>(`${this.api}account/apply-template`);
  }

  saveTemplate(body: string): Observable<ApplyTemplate> {
    return this.http.put<ApplyTemplate>(`${this.api}account/apply-template`, { body });
  }

  getGmail(): Observable<GmailStatus> {
    return this.http.get<GmailStatus>(`${this.api}account/gmail`);
  }

  /** The Google consent page to send the browser to. */
  connectGmail(): Observable<{ authorizeUrl: string }> {
    return this.http.post<{ authorizeUrl: string }>(`${this.api}account/gmail/connect`, {});
  }

  disconnectGmail(): Observable<GmailStatus> {
    return this.http.post<GmailStatus>(`${this.api}account/gmail/disconnect`, {});
  }

  preview(jobId: string): Observable<ApplyPreview> {
    return this.http.post<ApplyPreview>(
      `${this.api}jobs/${encodeURIComponent(jobId)}/apply/preview`,
      {},
    );
  }

  send(jobId: string, mail: ApplySend): Observable<{ messageId: string; status: 'applied' }> {
    return this.http.post<{ messageId: string; status: 'applied' }>(
      `${this.api}jobs/${encodeURIComponent(jobId)}/apply`,
      mail,
    );
  }
}

/** Variables a cover letter can use, with the label shown on the insert chips. */
export const TEMPLATE_VARIABLES = [
  { token: '{{ho_ten}}', label: 'Họ tên' },
  { token: '{{ten_cong_ty}}', label: 'Tên công ty' },
  { token: '{{vi_tri}}', label: 'Vị trí' },
] as const;

/** Every setting lives on the profile's "Ứng tuyển qua email" tab. */
export const APPLY_SETTINGS_LINK = { path: '/profile', queryParams: { tab: 'apply' } } as const;

/** What each missing setting means, and whether the user fixes it on the apply tab (`link`). */
export const APPLY_NEEDS: Record<ApplyNeed, { text: string; link?: boolean; blocks: boolean }> = {
  not_configured: { text: 'Hệ thống chưa bật gửi email ứng tuyển.', blocks: true },
  full_name: { text: 'Chưa có họ tên khi ứng tuyển.', link: true, blocks: true },
  cv: { text: 'Chưa tải CV lên.', link: true, blocks: true },
  gmail: { text: 'Chưa kết nối Gmail.', link: true, blocks: true },
  gmail_reconnect: { text: 'Gmail cần được kết nối lại.', link: true, blocks: true },
  template: {
    text: 'Chưa có mẫu thư, hãy tự viết nội dung bên dưới.',
    link: true,
    blocks: false,
  },
  contact_email: { text: 'Bài không ghi email nhận hồ sơ, hãy nhập ở ô Đến.', blocks: false },
};

/** 1536000 -> "1,5 MB", 20480 -> "20 KB". */
export function formatBytes(bytes: number): string {
  if (bytes >= 1024 * 1024) return `${(bytes / 1024 / 1024).toFixed(1).replace('.', ',')} MB`;
  return `${Math.max(1, Math.round(bytes / 1024))} KB`;
}
