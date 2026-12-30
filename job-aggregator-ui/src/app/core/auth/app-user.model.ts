export interface AppUser {
  id: string;
  plan?: 'Free' | 'Pro';
  proExpiresAt?: string | null;
  canScrape?: boolean;
  limits?: {
    facebookGroupLimit: number;
    postsPerRun: number;
    groupsUsed: number;
    /** Jobs a day over all runs of one source, and how many today's runs already asked for. */
    facebookJobsPerDay: number;
    facebookJobsUsed: number;
    vieclam24hJobsPerDay: number;
    vieclam24hJobsUsed: number;
    resetsAt: string;
    period: string;
    resetTimeZone: string;
  };
  displayName?: string;
  avatarUrl?: string;
  role: 'Admin' | 'User';
  status: 'Active' | 'Suspended';
  createdAt?: string;
  updatedAt?: string;
  lastLoginAt?: string | null;
}
