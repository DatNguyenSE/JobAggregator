const FACEBOOK_HISTORY_KEY = 'job-aggregator.facebook-group-urls';
const MAX_HISTORY_ITEMS = 10;

export const FACEBOOK_URL_ERROR =
  'Nhập URL nhóm Facebook hợp lệ, ví dụ https://www.facebook.com/groups/123456789/ hoặc https://www.facebook.com/groups/ten-nhom/ (hoặc chỉ id số của nhóm)';

export const FACEBOOK_SHARE_LINK_ERROR =
  'Hãy dán địa chỉ nhóm thật (facebook.com/groups/...), không phải link chia sẻ.';

const FACEBOOK_HOSTS = [
  'facebook.com',
  'www.facebook.com',
  'm.facebook.com',
  'web.facebook.com',
  'mbasic.facebook.com',
];
const LINK_START = /^(https?:\/\/|(?:www\.|m\.|web\.|mbasic\.)?facebook\.com)/i;
const SCHEMELESS_START = /^(?:www\.|m\.|web\.|mbasic\.)?facebook\.com/i;

/**
 * Pulls the first Facebook-looking link out of free text (or a bare numeric id),
 * trims trailing punctuation and adds https:// when the scheme is missing.
 */
export function extractFacebookLink(value: string): string | null {
  const text = value.trim();
  if (!text) return null;
  let token: string | undefined;
  if (/\s/.test(text)) {
    token = text.split(/\s+/).find((part) => LINK_START.test(part));
  } else {
    token = text;
  }
  if (!token) return null;
  token = token.replace(/[.,;:!?)"']+$/, '');
  if (!token) return null;
  return SCHEMELESS_START.test(token) ? 'https://' + token : token;
}

function parseFacebookUrl(value: string): URL | null {
  const link = extractFacebookLink(value);
  if (!link) return null;
  try {
    const url = new URL(link);
    if (
      url.protocol !== 'https:' ||
      url.port ||
      url.username ||
      url.password ||
      !FACEBOOK_HOSTS.includes(url.hostname)
    ) {
      return null;
    }
    return url;
  } catch {
    return null;
  }
}

/**
 * Same rule as backend GroupReference: accepts /groups/<id> or /groups/<name> URLs
 * (also pasted inside text, or without scheme) or a bare numeric id, and always
 * returns https://www.facebook.com/groups/<token>/.
 */
export function normalizeFacebookUrl(value: string): string | null {
  const link = extractFacebookLink(value);
  if (!link) return null;
  if (/^\d+$/.test(link)) return `https://www.facebook.com/groups/${link}/`;
  const url = parseFacebookUrl(value);
  if (!url || !/^\/groups\/[A-Za-z0-9._-]+\/?$/.test(url.pathname)) return null;
  return 'https://www.facebook.com' + url.pathname.replace(/\/$/, '') + '/';
}

/** True for Facebook short share links such as https://www.facebook.com/share/g/155BbPjdhFM/. */
export function isFacebookShareLink(value: string): boolean {
  const url = parseFacebookUrl(value);
  return !!url && url.pathname.startsWith('/share/');
}

/** The group id or name taken from a canonical group URL. */
export function facebookGroupToken(canonicalUrl: string): string {
  return canonicalUrl.replace(/\/$/, '').split('/').pop() ?? '';
}
export function buildFacebookGroupSearchUrl(groupUrl: string, keyword: string): string | null {
  const normalized = normalizeFacebookUrl(groupUrl);
  const trimmed = keyword.trim();
  return normalized && trimmed ? normalized + 'search/?q=' + encodeURIComponent(trimmed) : null;
}

export function loadFacebookUrlHistory(): string[] {
  try {
    const saved: unknown = JSON.parse(localStorage.getItem(FACEBOOK_HISTORY_KEY) ?? '[]');
    if (!Array.isArray(saved)) return [];
    return [
      ...new Set(
        saved
          .filter((url): url is string => typeof url === 'string')
          .map((url) => normalizeFacebookUrl(url))
          .filter((url): url is string => url !== null),
      ),
    ].slice(0, MAX_HISTORY_ITEMS);
  } catch {
    /* Storage may be disabled or contain invalid JSON. */
    return [];
  }
}

export function rememberFacebookUrl(history: string[], url: string): string[] {
  const next = [url, ...history.filter((item) => item !== url)].slice(0, MAX_HISTORY_ITEMS);
  try {
    localStorage.setItem(FACEBOOK_HISTORY_KEY, JSON.stringify(next));
  } catch {
    /* Search still works when browser storage is unavailable. */
  }
  return next;
}
