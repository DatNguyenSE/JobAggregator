import { Membership } from '../../components/membership/membership';
import { Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ScrapeWorkspaceComponent } from '../../../jobs/components/scrape-workspace/scrape-workspace';
@Component({
  selector: 'app-admin-dashboard',
  imports: [ScrapeWorkspaceComponent, RouterLink, Membership],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class AdminDashboard {
  readonly section = signal<'overview' | 'scraping' | 'membership'>('overview');
}
