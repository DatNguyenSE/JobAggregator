import { Component } from '@angular/core';
import { JobWorkspaceComponent } from '../components/job-workspace/job-workspace';
/** User route: management controls are disabled, including when viewed by an admin. */
@Component({
  selector: 'app-jobs-page',
  imports: [JobWorkspaceComponent],
  template: '<main><app-job-workspace /></main>',
})
export class JobsPage {}
