import {
  ProfileFilterParam,
  availableParams,
  buildProfileCriteria,
  describeParam,
  describeProfileFilter,
} from './profile-filter';
import { ProfilePayload } from './profile-form';

const FULL: ProfilePayload = {
  desiredOccupations: ['IT Phần mềm', 'Khách sạn - Nhà hàng - Du lịch'],
  skills: 'Thành thạo Excel, Giao tiếp tốt',
  province: 'Đà Nẵng',
  district: 'Hải Châu',
  preferredShifts: 'Ca sáng, Cuối tuần',
  salaryMinVnd: 8_000_000,
  salaryMaxVnd: 12_000_000,
  salaryPeriod: 'month',
};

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

const ALL = new Set<ProfileFilterParam>([
  'occupations',
  'skills',
  'province',
  'district',
  'shifts',
  'salary',
]);

describe('availableParams', () => {
  it('lists every parameter the profile has data for, in order', () => {
    expect(availableParams(FULL)).toEqual([
      'occupations',
      'skills',
      'province',
      'district',
      'shifts',
      'salary',
    ]);
  });

  it('is empty without a profile or with an empty one', () => {
    expect(availableParams(null)).toEqual([]);
    expect(availableParams(EMPTY)).toEqual([]);
  });

  it('offers the district only together with a province', () => {
    expect(availableParams({ ...EMPTY, district: 'Hải Châu' })).toEqual([]);
    expect(availableParams({ ...EMPTY, province: 'Đà Nẵng', district: 'Hải Châu' })).toEqual([
      'province',
      'district',
    ]);
  });

  it('ignores shifts typed as free text before the presets existed', () => {
    expect(availableParams({ ...EMPTY, preferredShifts: 'Giờ hành chính' })).toEqual([]);
  });
});

describe('buildProfileCriteria', () => {
  it('sends everything when every parameter is on', () => {
    expect(buildProfileCriteria(FULL, ALL)).toEqual({
      Occupations: ['IT Phần mềm', 'Khách sạn - Nhà hàng - Du lịch'],
      Skills: ['Thành thạo Excel', 'Giao tiếp tốt'],
      Location: 'Hải Châu, Đà Nẵng',
      Shifts: ['morning', 'weekend'],
      SalaryMinVnd: 8_000_000,
      SalaryMaxVnd: 12_000_000,
      SalaryPeriod: 'month',
    });
  });

  it('leaves out a parameter that is switched off', () => {
    const without = new Set(ALL);
    without.delete('skills');
    without.delete('salary');
    const criteria = buildProfileCriteria(FULL, without);
    expect(criteria.Skills).toBeUndefined();
    expect(criteria.SalaryMinVnd).toBeUndefined();
    expect(criteria.SalaryPeriod).toBeUndefined();
    expect(criteria.Occupations?.length).toBe(2);
  });

  it('uses only the province when the district is off', () => {
    const without = new Set(ALL);
    without.delete('district');
    expect(buildProfileCriteria(FULL, without).Location).toBe('Đà Nẵng');
  });

  it('ignores the district when the province is off', () => {
    const without = new Set(ALL);
    without.delete('province');
    expect(buildProfileCriteria(FULL, without).Location).toBeUndefined();
  });

  it('skips a parameter the profile has no data for, even when it is on', () => {
    expect(buildProfileCriteria(EMPTY, ALL)).toEqual({});
  });

  it('defaults the salary period to month and keeps a single bound', () => {
    expect(
      buildProfileCriteria(
        { ...EMPTY, salaryMinVnd: 30_000 },
        new Set<ProfileFilterParam>(['salary']),
      ),
    ).toEqual({ SalaryMinVnd: 30_000, SalaryPeriod: 'month' });
  });
});

describe('describing the filter', () => {
  it('describes one parameter in words', () => {
    expect(describeParam(FULL, 'occupations')).toBe('IT Phần mềm, Khách sạn - Nhà hàng - Du lịch');
    expect(describeParam(FULL, 'shifts')).toBe('Ca sáng, Cuối tuần');
    expect(describeParam(FULL, 'salary')).toBe('8 triệu – 12 triệu/tháng');
    expect(describeParam(EMPTY, 'province')).toBeNull();
  });

  it('summarises the active parameters for the chip', () => {
    expect(describeProfileFilter(FULL, ALL)).toBe(
      'Ngành nghề (2) · Kỹ năng (2) · Hải Châu, Đà Nẵng · Ca làm (2) · 8 triệu – 12 triệu/tháng',
    );
    expect(describeProfileFilter(FULL, new Set<ProfileFilterParam>(['province']))).toBe('Đà Nẵng');
  });
});
