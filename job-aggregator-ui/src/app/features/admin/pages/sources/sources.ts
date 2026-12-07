import { Component } from '@angular/core';
import { ScrapeWorkspaceComponent } from '../../../jobs/components/scrape-workspace/scrape-workspace';

/** Admin data-source tab. The workspace is shared with the user page and runs in admin mode. */
@Component({
  selector: 'app-admin-sources',
  imports: [ScrapeWorkspaceComponent],
  template: `<app-scrape-workspace [adminWorkspace]="true" />`,
})
export class AdminSources {}
