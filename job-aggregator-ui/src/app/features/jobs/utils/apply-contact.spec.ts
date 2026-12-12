import { phoneNumbers, subjectParts, zaloUrl } from './apply-contact';

describe('apply contact helpers', () => {
  it('splits a required subject into text and parts to fill in', () => {
    expect(subjectParts('[D&J - {{ho_ten}}]')).toEqual([
      { text: '[D&J - ', slot: false },
      { text: 'Họ tên của bạn', slot: true },
      { text: ']', slot: false },
    ]);
    expect(subjectParts('{{vi_tri}} - {{ho_ten}}').filter((p) => p.slot).length).toBe(2);
    expect(subjectParts(null)).toEqual([]);
  });

  it('keeps unknown braces as plain text', () => {
    expect(subjectParts('CV {{other}}')).toEqual([{ text: 'CV {{other}}', slot: false }]);
  });

  it('reads Vietnamese numbers written in any common way', () => {
    expect(phoneNumbers('Zalo: 0339.432.783').map((p) => p.digits)).toEqual(['0339432783']);
    expect(phoneNumbers('+84 339 432 783 hoặc 84339432783').map((p) => p.digits)).toEqual([
      '0339432783',
    ]);
    expect(phoneNumbers('Bếp: 0900-000-001\n\nPhục vụ: 0911 222 333').length).toBe(2);
    expect(phoneNumbers('0339 432 783')[0].display).toBe('0339 432 783');
  });

  it('ignores text that is not a phone number', () => {
    expect(phoneNumbers('Liên hệ inbox')).toEqual([]);
    expect(phoneNumbers('Mã 012345678901234')).toEqual([]);
    expect(phoneNumbers(undefined)).toEqual([]);
  });

  it('builds a Zalo chat link from the digits', () => {
    expect(zaloUrl(phoneNumbers('0339.432.783')[0])).toBe('https://zalo.me/0339432783');
  });
});
