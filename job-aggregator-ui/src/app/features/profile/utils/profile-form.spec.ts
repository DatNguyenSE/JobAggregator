import {
  ProfilePayload,
  compactVnd,
  completeness,
  describeSalary,
  formatVnd,
  hasProfileData,
  splitList,
} from './profile-form';
import { shiftCodes } from './shifts';

const EMPTY: ProfilePayload = {
  desiredOccupations: [],
  skills: '',
  province: '',
  district: '',
  preferredShifts: '',
  salaryMinVnd: null,
  salaryMaxVnd: null,
  salaryPeriod: '',
};

describe('splitList', () => {
  it('splits on comma, semicolon and new line and drops blanks', () => {
    expect(splitList('Giao tiếp, Excel;  \n Tiếng Anh,, ')).toEqual([
      'Giao tiếp',
      'Excel',
      'Tiếng Anh',
    ]);
  });

  it('removes duplicates regardless of case and accents', () => {
    expect(splitList('Excel, excel, Giao tiếp, GIAO TIEP')).toEqual(['Excel', 'Giao tiếp']);
  });

  it('handles empty input', () => {
    expect(splitList(null)).toEqual([]);
    expect(splitList('  ')).toEqual([]);
  });
});

describe('salary', () => {
  it('writes an amount in full', () => {
    expect(formatVnd(8_000_000).replace(/\s/g, ' ')).toBe('8.000.000 ₫');
  });

  it('shortens amounts', () => {
    expect(compactVnd(12_000_000)).toBe('12 triệu');
    expect(compactVnd(1_500_000)).toBe('1,5 triệu');
    expect(compactVnd(25_000)).toBe('25k');
    expect(compactVnd(500)).toBe('500đ');
  });

  it('describes a range, one bound, or nothing', () => {
    expect(describeSalary(10_000_000, 15_000_000, 'month')).toBe('10 triệu – 15 triệu/tháng');
    expect(describeSalary(30_000, null, 'hour')).toBe('Từ 30k/giờ');
    expect(describeSalary(null, 20_000_000, 'month')).toBe('Đến 20 triệu/tháng');
    expect(describeSalary(8_000_000, null, '')).toBe('Từ 8 triệu');
    expect(describeSalary(null, null, 'month')).toBeNull();
  });
});

describe('shiftCodes', () => {
  it('maps stored labels to API codes and skips old free text', () => {
    expect(shiftCodes(['Ca sáng', 'Cuối tuần', 'Giờ hành chính'])).toEqual(['morning', 'weekend']);
    expect(shiftCodes(['Ca sáng', 'Ca sáng'])).toEqual(['morning']);
    expect(shiftCodes([])).toEqual([]);
  });
});

describe('hasProfileData', () => {
  it('is false for an empty profile and true when anything is filled', () => {
    expect(hasProfileData(EMPTY)).toBe(false);
    expect(hasProfileData({ ...EMPTY, desiredOccupations: ['Marketing'] })).toBe(true);
    expect(hasProfileData({ ...EMPTY, salaryMaxVnd: 10_000_000 })).toBe(true);
    expect(hasProfileData({ ...EMPTY, district: 'Quận 1' })).toBe(false);
  });
});

describe('completeness', () => {
  it('is empty for a new profile and lists everything missing', () => {
    const result = completeness(EMPTY);
    expect(result.percent).toBe(0);
    expect(result.missing).toEqual(['Ngành nghề', 'Kỹ năng', 'Khu vực', 'Ca làm', 'Mức lương']);
  });

  it('adds up the filled parts', () => {
    const result = completeness({
      ...EMPTY,
      desiredOccupations: ['Marketing', 'IT Phần mềm'],
      province: 'Hà Nội',
    });
    expect(result.percent).toBe(55);
    expect(result.missing).toEqual(['Kỹ năng', 'Ca làm', 'Mức lương']);
  });

  it('reaches 100 when everything is set', () => {
    const result = completeness({
      desiredOccupations: ['Marketing'],
      skills: 'Giao tiếp',
      province: 'Hà Nội',
      district: '',
      preferredShifts: 'Ca sáng',
      salaryMinVnd: 8_000_000,
      salaryMaxVnd: null,
      salaryPeriod: 'month',
    });
    expect(result.percent).toBe(100);
    expect(result.missing).toEqual([]);
  });
});
