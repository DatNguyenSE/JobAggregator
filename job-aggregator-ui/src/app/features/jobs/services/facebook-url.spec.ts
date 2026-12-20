import { extractFacebookLink, isFacebookShareLink, normalizeFacebookUrl } from './facebook-url';

describe('normalizeFacebookUrl', () => {
  const base = 'https://www.facebook.com/groups/';

  it('turns a bare numeric id into a group URL', () => {
    expect(normalizeFacebookUrl(' 350588362041550 ')).toBe(base + '350588362041550/');
  });

  it('accepts numeric and named group URLs on every Facebook host', () => {
    expect(normalizeFacebookUrl('https://m.facebook.com/groups/123456789')).toBe(
      base + '123456789/',
    );
    expect(normalizeFacebookUrl('https://facebook.com/groups/ten-nhom/')).toBe(base + 'ten-nhom/');
    expect(normalizeFacebookUrl('https://web.facebook.com/groups/abc')).toBe(base + 'abc/');
    expect(normalizeFacebookUrl('https://mbasic.facebook.com/groups/abc/')).toBe(base + 'abc/');
  });

  it('ignores query string and fragment', () => {
    expect(
      normalizeFacebookUrl(
        'https://www.facebook.com/groups/vieclamvinhomesgrandpark/?rdid=va4BPpCEb9xKWxzA&share_url=https%3A%2F%2Fwww.facebook.com%2Fshare%2Fg%2F155BbPjdhFM%2F#',
      ),
    ).toBe(base + 'vieclamvinhomesgrandpark/');
  });

  it('adds a missing scheme', () => {
    expect(normalizeFacebookUrl('facebook.com/groups/abc')).toBe(base + 'abc/');
    expect(normalizeFacebookUrl('www.facebook.com/groups/abc')).toBe(base + 'abc/');
  });

  it('extracts the link from surrounding text', () => {
    expect(normalizeFacebookUrl('Xem nhóm này https://www.facebook.com/groups/abc/ nhé.')).toBe(
      base + 'abc/',
    );
    expect(normalizeFacebookUrl('Nhóm: https://www.facebook.com/groups/abc/.')).toBe(base + 'abc/');
    expect(normalizeFacebookUrl('link\nfacebook.com/groups/abc)')).toBe(base + 'abc/');
  });

  it('is idempotent', () => {
    for (const input of [
      '123',
      'facebook.com/groups/abc?x=1',
      'a https://m.facebook.com/groups/x.y b',
    ]) {
      const once = normalizeFacebookUrl(input)!;
      expect(normalizeFacebookUrl(once)).toBe(once);
    }
  });

  it('rejects anything else', () => {
    for (const bad of [
      '',
      '   ',
      'abc',
      'http://www.facebook.com/groups/1',
      'https://www.facebook.com/pages/1',
      'https://www.facebook.com/groups/1/posts/2',
      'https://example.com/groups/1',
      'https://user@www.facebook.com/groups/1',
      'https://www.facebook.com:8080/groups/1',
      'https://www.facebook.com/share/g/155BbPjdhFM/',
    ]) {
      expect(normalizeFacebookUrl(bad)).toBeNull();
    }
  });
});

describe('isFacebookShareLink', () => {
  it('detects share links, including inside text or without scheme', () => {
    expect(isFacebookShareLink('https://www.facebook.com/share/g/155BbPjdhFM/')).toBeTrue();
    expect(isFacebookShareLink('facebook.com/share/g/155BbPjdhFM/')).toBeTrue();
    expect(
      isFacebookShareLink('Vào đây https://www.facebook.com/share/g/155BbPjdhFM/ nhé'),
    ).toBeTrue();
  });

  it('is false for group URLs and other values', () => {
    expect(isFacebookShareLink('https://www.facebook.com/groups/abc/')).toBeFalse();
    expect(isFacebookShareLink('123')).toBeFalse();
    expect(isFacebookShareLink('http://www.facebook.com/share/g/1/')).toBeFalse();
    expect(isFacebookShareLink('https://example.com/share/g/1/')).toBeFalse();
    expect(isFacebookShareLink('')).toBeFalse();
  });
});

describe('extractFacebookLink', () => {
  it('returns the cleaned link with scheme', () => {
    expect(extractFacebookLink('Mở facebook.com/share/g/abc/, nhé')).toBe(
      'https://facebook.com/share/g/abc/',
    );
    expect(extractFacebookLink('')).toBeNull();
  });
});
