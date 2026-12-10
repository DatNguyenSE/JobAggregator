import {
  ProfilePayload,
  compactVnd,
  completeness,
  describeExperience,
  describeSalary,
  formatVnd,
  splitList,
  toTotalMonths,
  toYearsMonths,
} from './profile-form';

const EMPTY: ProfilePayload = {
  desiredJobTitle: '',
  skills: '',
  experienceMonths: null,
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

describe('experience', () => {
  it('converts between months and years plus months', () => {
    expect(toTotalMonths(2, 3)).toBe(27);
    expect(toTotalMonths(null, 8)).toBe(8);
    expect(toTotalMonths(1, null)).toBe(12);
    expect(toTotalMonths(null, null)).toBeNull();
    expect(toYearsMonths(27)).toEqual({ years: 2, months: 3 });
    expect(toYearsMonths(null)).toEqual({ years: null, months: null });
  });

  it('ignores negative numbers', () => {
    expect(toTotalMonths(-3, 2)).toBe(2);
  });

  it('describes the total in words', () => {
    expect(describeExperience(27)).toBe('2 năm 3 tháng');
    expect(describeExperience(8)).toBe('8 tháng');
    expect(describeExperience(36)).toBe('3 năm');
    expect(describeExperience(0)).toBe('');
    expect(describeExperience(null)).toBe('');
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

describe('completeness', () => {
  it('is empty for a new profile and lists everything missing', () => {
    const result = completeness(EMPTY);
    expect(result.percent).toBe(0);
    expect(result.missing).toEqual([
      'Nghề mong muốn',
      'Kỹ năng',
      'Kinh nghiệm',
      'Ca làm',
      'Khu vực',
      'Mức lương',
    ]);
  });

  it('adds up the filled parts', () => {
    const result = completeness({
      ...EMPTY,
      desiredJobTitle: 'Pha chế',
      province: 'Hà Nội',
      experienceMonths: 0,
    });
    expect(result.percent).toBe(60);
    expect(result.missing).toEqual(['Kỹ năng', 'Ca làm', 'Mức lương']);
  });

  it('reaches 100 when everything is set', () => {
    const result = completeness({
      desiredJobTitle: 'Pha chế',
      skills: 'Giao tiếp',
      experienceMonths: 12,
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
