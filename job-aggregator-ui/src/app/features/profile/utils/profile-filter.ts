import { ProfilePayload, describeSalary, splitList } from './profile-form';
import { shiftCodes } from './shifts';

/** One thing the profile filter can compare. Each can be switched on or off on its own. */
export type ProfileFilterParam =
  'occupations' | 'skills' | 'province' | 'district' | 'shifts' | 'salary';

export const PROFILE_PARAM_LABELS: Record<ProfileFilterParam, string> = {
  occupations: 'Ngành nghề',
  skills: 'Kỹ năng',
  province: 'Tỉnh / Thành phố',
  district: 'Quận / Huyện',
  shifts: 'Ca làm',
  salary: 'Mức lương',
};

/** Order the parameters are listed in. */
const ORDER: readonly ProfileFilterParam[] = [
  'occupations',
  'skills',
  'province',
  'district',
  'shifts',
  'salary',
];

/** What the stored-job search accepts for the profile filter. A key is present only when its parameter is on. */
export interface ProfileFilterCriteria {
  Occupations?: string[];
  Skills?: string[];
  Location?: string;
  Shifts?: string[];
  SalaryMinVnd?: number;
  SalaryMaxVnd?: number;
  SalaryPeriod?: string;
}

/** The profile's value for one parameter in words, or null when the profile has nothing for it. */
export function describeParam(profile: ProfilePayload, param: ProfileFilterParam): string | null {
  switch (param) {
    case 'occupations':
      return profile.desiredOccupations.length ? profile.desiredOccupations.join(', ') : null;
    case 'skills':
      return splitList(profile.skills).join(', ') || null;
    case 'province':
      return profile.province.trim() || null;
    case 'district':
      // A district only makes sense inside a province.
      return profile.province.trim() && profile.district.trim() ? profile.district.trim() : null;
    case 'shifts': {
      const labels = splitList(profile.preferredShifts).filter(
        (label) => shiftCodes([label]).length > 0,
      );
      return labels.length ? labels.join(', ') : null;
    }
    case 'salary':
      return describeSalary(
        profile.salaryMinVnd,
        profile.salaryMaxVnd,
        profile.salaryPeriod || 'month',
      );
  }
}

/** The parameters the profile has data for, in display order. */
export function availableParams(profile: ProfilePayload | null): ProfileFilterParam[] {
  return profile ? ORDER.filter((param) => describeParam(profile, param) !== null) : [];
}

/**
 * The search criteria for the chosen parameters. A parameter that is off, or that the profile has nothing for,
 * is left out, so it does not narrow the results. The district is only used together with the province.
 */
export function buildProfileCriteria(
  profile: ProfilePayload,
  enabled: ReadonlySet<ProfileFilterParam>,
): ProfileFilterCriteria {
  const on = (param: ProfileFilterParam) =>
    enabled.has(param) && describeParam(profile, param) !== null;
  const criteria: ProfileFilterCriteria = {};
  if (on('occupations')) criteria.Occupations = [...profile.desiredOccupations];
  if (on('skills')) criteria.Skills = splitList(profile.skills);
  if (on('province')) {
    const province = profile.province.trim();
    criteria.Location = on('district') ? `${profile.district.trim()}, ${province}` : province;
  }
  if (on('shifts')) criteria.Shifts = shiftCodes(splitList(profile.preferredShifts));
  if (on('salary')) {
    if (profile.salaryMinVnd !== null) criteria.SalaryMinVnd = profile.salaryMinVnd;
    if (profile.salaryMaxVnd !== null) criteria.SalaryMaxVnd = profile.salaryMaxVnd;
    criteria.SalaryPeriod = profile.salaryPeriod || 'month';
  }
  return criteria;
}

/** A short line for the active-filter chip, e.g. "Ngành nghề (2) · Kỹ năng (3) · Đà Nẵng". */
export function describeProfileFilter(
  profile: ProfilePayload,
  enabled: ReadonlySet<ProfileFilterParam>,
): string {
  const on = (param: ProfileFilterParam) =>
    enabled.has(param) && describeParam(profile, param) !== null;
  const parts: string[] = [];
  if (on('occupations')) parts.push(`Ngành nghề (${profile.desiredOccupations.length})`);
  if (on('skills')) parts.push(`Kỹ năng (${splitList(profile.skills).length})`);
  if (on('province')) {
    parts.push(
      on('district')
        ? `${profile.district.trim()}, ${profile.province.trim()}`
        : profile.province.trim(),
    );
  }
  if (on('shifts')) parts.push(`Ca làm (${shiftCodes(splitList(profile.preferredShifts)).length})`);
  if (on('salary')) parts.push(describeParam(profile, 'salary') as string);
  return parts.join(' · ');
}
