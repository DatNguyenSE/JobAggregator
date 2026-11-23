export interface AppUser {
  id: string;
  plan?: 'Free' | 'Pro';
  proExpiresAt?: string | null;
  canScrape?: boolean;
  limits?: {
    facebookGroupLimit: number;
    postsPerRun: number;
    groupsUsed: number;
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
