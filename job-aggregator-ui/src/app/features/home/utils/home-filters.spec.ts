import {
  DEFAULT_HOME_FILTERS,
  describeExperience,
  homeFiltersKey,
  isDefaultHomeFilters,
  loadHomeFilters,
  readHomeFilters,
  saveHomeFilters,
  statusFilterValues,
} from './home-filters';

describe('home filters storage', () => {
  it('falls back to the default for missing or broken data', () => {
    expect(readHomeFilters(null)).toEqual(DEFAULT_HOME_FILTERS);
    expect(readHomeFilters('not json')).toEqual(DEFAULT_HOME_FILTERS);
    expect(readHomeFilters('42')).toEqual(DEFAULT_HOME_FILTERS);
  });

  it('keeps valid fields and drops unknown values', () => {
    const filters = readHomeFilters(
      JSON.stringify({
        source: 'facebook',
        jobType: 'Part-time',
        occupation: 'Marketing',
        includeExpired: true,
        experienceLevels: ['OneToTwoYears', 3],
        province: 'Kiên Giang',
        district: 'Rạch Giá',
        groupId: 'g1',
        profileParams: ['province', 'nonsense'],
        userStatus: 'hide-rejected',
      }),
    );
    expect(filters).toEqual({
      source: 'facebook',
      jobType: 'Part-time',
      occupation: 'Marketing',
      includeExpired: true,
      experienceLevels: ['OneToTwoYears'],
      province: 'Kiên Giang',
      district: 'Rạch Giá',
      groupId: 'g1',
      profileParams: ['province'],
      userStatus: 'hide-rejected',
    });
    expect(readHomeFilters(JSON.stringify({ source: 'tiktok' })).source).toBe('all');
    expect(readHomeFilters(JSON.stringify({ userStatus: 'maybe' })).userStatus).toBeNull();
  });

  it('turns a status choice into search values', () => {
    expect(statusFilterValues(null)).toEqual([]);
    expect(statusFilterValues('hide-rejected')).toEqual(['none', 'applied']);
    expect(statusFilterValues('rejected')).toEqual(['rejected']);
  });

  it('says an experience range by the years it spans', () => {
    expect(describeExperience([])).toBeNull();
    expect(describeExperience(['OneToTwoYears'])).toBe('1 đến 2 năm');
    expect(describeExperience(['OneToTwoYears', 'ThreeToFiveYears'])).toBe('1 – 5 năm');
    expect(describeExperience(['NoExperience', 'UnderOneYear', 'OneToTwoYears'])).toBe(
      'Tối đa 2 năm',
    );
    expect(describeExperience(['ThreeToFiveYears', 'OverFiveYears'])).toBe('Từ 3 năm');
    expect(
      describeExperience([
        'NoExperience',
        'UnderOneYear',
        'OneToTwoYears',
        'ThreeToFiveYears',
        'OverFiveYears',
      ]),
    ).toBe('Mọi mức kinh nghiệm');
  });

  it('drops a district without its province', () => {
    expect(readHomeFilters(JSON.stringify({ district: 'Rạch Giá' })).district).toBeNull();
  });

  it('saves per account and clears storage when back to the default', () => {
    const key = homeFiltersKey('u1');
    localStorage.removeItem(key);
    saveHomeFilters('u1', { ...DEFAULT_HOME_FILTERS, province: 'Hà Nội' });
    expect(loadHomeFilters('u1').province).toBe('Hà Nội');
    expect(loadHomeFilters('u2').province).toBeNull();
    saveHomeFilters('u1', { ...DEFAULT_HOME_FILTERS });
    expect(localStorage.getItem(key)).toBeNull();
    expect(isDefaultHomeFilters(loadHomeFilters('u1'))).toBeTrue();
  });
});
