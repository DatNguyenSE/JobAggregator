import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../../../core/config/api.config';
import { ProfilePayload } from '../utils/profile-form';

/** The profile as the API returns it: empty fields are null. */
export interface ProfileView {
  desiredOccupations: string[];
  skills: string | null;
  province: string | null;
  district: string | null;
  preferredShifts: string | null;
  salaryMinVnd: number | null;
  salaryMaxVnd: number | null;
  salaryPeriod: string | null;
  /** Name used when applying by email ({{ho_ten}}). */
  fullName?: string | null;
}

/** What the profile page saves: the search profile plus the name used when applying. */
export type ProfileSave = ProfilePayload & { fullName: string };

export interface ProfileResponse {
  /** Every active account can edit. Kept for older clients. */
  canEdit: boolean;
  /** All occupation labels the form can offer. */
  occupationCatalog: string[];
  profile: ProfileView | null;
}

/** The API's view as the plain values the form and the home filter work with. */
export function toPayload(view: ProfileView | null): ProfilePayload {
  return {
    desiredOccupations: view?.desiredOccupations ?? [],
    skills: view?.skills ?? '',
    province: view?.province ?? '',
    district: view?.district ?? '',
    preferredShifts: view?.preferredShifts ?? '',
    salaryMinVnd: view?.salaryMinVnd ?? null,
    salaryMaxVnd: view?.salaryMaxVnd ?? null,
    salaryPeriod: view?.salaryPeriod ?? '',
  };
}

/** Reads and saves the signed-in user's job-search profile. */
@Injectable({ providedIn: 'root' })
export class ProfileService {
  private readonly http = inject(HttpClient);
  private readonly url = inject(API_BASE_URL) + 'account/profile';

  load(): Observable<ProfileResponse> {
    return this.http.get<ProfileResponse>(this.url);
  }

  save(payload: ProfileSave): Observable<ProfileResponse> {
    return this.http.put<ProfileResponse>(this.url, payload);
  }
}
