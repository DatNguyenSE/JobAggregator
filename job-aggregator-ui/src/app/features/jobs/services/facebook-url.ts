const FACEBOOK_HISTORY_KEY = 'job-aggregator.facebook-group-urls';
const MAX_HISTORY_ITEMS = 10;

export function normalizeFacebookUrl(value: string): string | null {
  try {
    const url = new URL(value.trim());
    if (
      url.protocol !== 'https:' ||
      url.port ||
      url.username ||
      url.password ||
      !['facebook.com', 'www.facebook.com', 'm.facebook.com'].includes(url.hostname) ||
      !/^\/groups\/[A-Za-z0-9._-]+\/?$/.test(url.pathname)
    ) {
      return null;
    }
    return 'https://www.facebook.com' + url.pathname.replace(/\/$/, '') + '/';
  } catch {
    return null;
  }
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
