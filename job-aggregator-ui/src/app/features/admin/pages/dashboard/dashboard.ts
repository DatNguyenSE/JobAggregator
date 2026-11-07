import { Membership } from '../../components/membership/membership';
import { Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { JobWorkspaceComponent } from '../../../jobs/components/job-workspace/job-workspace';
@Component({
  selector: 'app-admin-dashboard',
  imports: [JobWorkspaceComponent, RouterLink, Membership],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class AdminDashboard {
  readonly section = signal<'overview' | 'scraping' | 'membership'>('overview');
}
