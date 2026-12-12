import { JobPost } from '../models/job.model';

/** Placeholders a required email subject may hold (see ApplyContact on the server). */
export const SUBJECT_PLACEHOLDERS: Record<string, string> = {
  '{{ho_ten}}': 'Họ tên của bạn',
  '{{vi_tri}}': 'Vị trí ứng tuyển',
};

export interface SubjectPart {
  text: string;
  /** True for a part the applicant fills in, such as their name. */
  slot: boolean;
}

/** A required subject split into plain text and the parts to fill in, for display. */
export function subjectParts(subject: string | null | undefined): SubjectPart[] {
  if (!subject) return [];
  return subject
    .split(/(\{\{(?:ho_ten|vi_tri)\}\})/)
    .filter((part) => part !== '')
    .map((part) =>
      part in SUBJECT_PLACEHOLDERS
        ? { text: SUBJECT_PLACEHOLDERS[part], slot: true }
        : { text: part, slot: false },
    );
}

export interface PhoneNumber {
  /** As shown to the user, e.g. 0339 432 783. */
  display: string;
  /** Digits only, starting with 0, for tel: and Zalo links. */
  digits: string;
}

const VIETNAM_PHONE = /(?<![\d+])(?:\+?84|0)(?:[\s.-]?\d){9}(?!\d)/g;

/**
 * The Vietnamese phone numbers in a contact text, once each. Recruiters usually mean the same number for calls
 * and Zalo, so every number gets both links.
 */
export function phoneNumbers(text: string | null | undefined): PhoneNumber[] {
  const found = new Map<string, PhoneNumber>();
  for (const match of (text ?? '').matchAll(VIETNAM_PHONE)) {
    let digits = match[0].replace(/\D/g, '');
    if (digits.startsWith('84')) digits = '0' + digits.slice(2);
    if (digits.length !== 10 || found.has(digits)) continue;
    found.set(digits, {
      display: `${digits.slice(0, 4)} ${digits.slice(4, 7)} ${digits.slice(7)}`,
      digits,
    });
  }
  return [...found.values()];
}

/** The source page to apply on: Vieclam24h jobs are applied for there, Facebook posts say how in the text. */
export function applySourceUrl(job: Pick<JobPost, 'platform' | 'sourceUrl'>): string | null {
  const url = job.sourceUrl?.trim();
  return job.platform?.toLowerCase() !== 'facebook' && url && url !== '#' ? url : null;
}

/** True when the job says anything about how to apply. */
export function hasApplyInfo(job: JobPost | null | undefined): boolean {
  if (!job) return false;
  return Boolean(
    job.contactEmail?.trim() ||
    job.applySubject?.trim() ||
    job.applyNote?.trim() ||
    job.contactPhone?.trim() ||
    applySourceUrl(job),
  );
}

/** Opens a chat with the number in Zalo (app or web). */
export function zaloUrl(phone: PhoneNumber): string {
  return `https://zalo.me/${phone.digits}`;
}
