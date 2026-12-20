import { toListItems } from './job-text';

describe('toListItems', () => {
  it('returns an empty list for blank input', () => {
    expect(toListItems('')).toEqual([]);
    expect(toListItems(null)).toEqual([]);
  });

  it('splits on line breaks and removes "- " markers', () => {
    expect(toListItems('- Tốt nghiệp THPT\n- Thành thạo Excel')).toEqual([
      'Tốt nghiệp THPT',
      'Thành thạo Excel',
    ]);
  });

  it('splits on bullet symbols even inside one line', () => {
    expect(toListItems('•    Nam/Nữ, 25 – 35 tuổi •    Giao tiếp tốt •    Nhanh nhẹn')).toEqual([
      'Nam/Nữ, 25 – 35 tuổi',
      'Giao tiếp tốt',
      'Nhanh nhẹn',
    ]);
  });

  it('removes numbering', () => {
    expect(toListItems('1. Làm việc nhóm\n2) Chịu áp lực')).toEqual([
      'Làm việc nhóm',
      'Chịu áp lực',
    ]);
  });

  it('splits old single-line text that only uses " - " between sentences', () => {
    expect(toListItems('- Tốt nghiệp THPT - Có kinh nghiệm 2 năm - Thành thạo Excel')).toEqual([
      'Tốt nghiệp THPT',
      'Có kinh nghiệm 2 năm',
      'Thành thạo Excel',
    ]);
  });

  it('keeps time ranges and hyphenated words in one piece', () => {
    expect(toListItems('Làm việc 8h30 - 12h, thứ 2 - thứ 6')).toEqual([
      'Làm việc 8h30 - 12h, thứ 2 - thứ 6',
    ]);
  });
});
