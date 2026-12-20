import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { of, Subject, throwError } from 'rxjs';
import { JobWorkspaceFacade } from './job-workspace.facade';
import { JobService } from './job.service';
import { JobSearchResponse, SearchCriteriaDto } from '../models/job.model';
import { AppError } from '../../../core/errors/app-error';
describe('Workspace run orchestration', () => {
  let facade: JobWorkspaceFacade, api: jasmine.SpyObj<JobService>;
  const input: SearchCriteriaDto = {
    Keyword: 'sale',
    Location: '',
    JobType: '',
    Sources: ['facebook'],
    MaxJobs: 10,
  };
  const result: JobSearchResponse = {
    requestId: 'r',
    jobs: [],
    requestedCount: 10,
    missingCount: 10,
    status: 'processing',
    isScraping: true,
  };
  beforeEach(() => {
    api = jasmine.createSpyObj('JobService', [
      'searchJobs',
      'scrapeJobs',
      'retryProcessing',
      'getSearchStatus',
    ]);
    api.scrapeJobs.and.returnValue(of(result));
    api.getSearchStatus.and.returnValue(of({ ...result, isScraping: false, status: 'complete' }));
    TestBed.configureTestingModule({
      providers: [JobWorkspaceFacade, { provide: JobService, useValue: api }],
    });
    facade = TestBed.inject(JobWorkspaceFacade);
  });
  afterEach(() => facade.ngOnDestroy());
  it('reuses the key after an uncertain POST error, but rotates it after acknowledgement', () => {
    api.scrapeJobs.and.returnValue(throwError(() => new AppError('network')));
    facade.execute(input, true);
    const key = api.scrapeJobs.calls.mostRecent().args[1];
    api.scrapeJobs.and.returnValue(of({ ...result, isScraping: false }));
    facade.execute(input, true);
    expect(api.scrapeJobs.calls.mostRecent().args[1]).toBe(key);
    facade.execute(input, true);
    expect(api.scrapeJobs.calls.mostRecent().args[1]).not.toBe(key);
  });
  it('cancels polling when leaving the workspace', fakeAsync(() => {
    facade.execute(input, true);
    facade.cancel();
    tick(10000);
    expect(api.getSearchStatus).not.toHaveBeenCalled();
  }));
  it('stops polling on permission errors without resubmitting the crawl', fakeAsync(() => {
    api.getSearchStatus.and.returnValue(throwError(() => new AppError('Forbidden', 403)));
    facade.execute(input, true);
    tick(20000);
    expect(api.getSearchStatus).toHaveBeenCalledTimes(1);
    expect(api.scrapeJobs).toHaveBeenCalledTimes(1);
  }));
  it('reprocesses a run by id and follows it until it settles, without scraping', fakeAsync(() => {
    api.retryProcessing.and.returnValue(of({ ...result, requestId: 'run-1' }));
    const seen: string[] = [];
    facade.events.subscribe((event) => {
      if (event.kind === 'response') seen.push(event.response.status);
    });
    facade.retryRun('run-1');
    tick(2000);
    expect(api.retryProcessing).toHaveBeenCalledOnceWith('run-1');
    expect(api.getSearchStatus).toHaveBeenCalledWith('run-1');
    expect(seen).toEqual(['processing', 'complete']);
    tick(10000);
    expect(api.getSearchStatus).toHaveBeenCalledTimes(1);
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  }));
  it('slows polling while the run shows no progress and speeds up again on progress', fakeAsync(() => {
    const answers = [result, result, result, result, { ...result, fetchedCount: 1 }];
    api.getSearchStatus.and.callFake(() => of(answers.shift() ?? { ...result, fetchedCount: 1 }));
    facade.execute(input, true);
    tick(1800 * 3); // three unchanged answers at the normal rate
    expect(api.getSearchStatus).toHaveBeenCalledTimes(3);
    tick(2699);
    expect(api.getSearchStatus).toHaveBeenCalledTimes(3);
    tick(1); // fourth answer after 2.7 s
    expect(api.getSearchStatus).toHaveBeenCalledTimes(4);
    tick(4050); // fifth after 4.05 s, and it shows progress
    expect(api.getSearchStatus).toHaveBeenCalledTimes(5);
    tick(1800); // back to the normal rate
    expect(api.getSearchStatus).toHaveBeenCalledTimes(6);
    facade.cancel();
  }));
  it('never waits more than 5 s between polls', fakeAsync(() => {
    api.getSearchStatus.and.returnValue(of(result));
    facade.execute(input, true);
    tick(1800 * 3 + 2700 + 4050);
    const before = api.getSearchStatus.calls.count();
    tick(5000);
    expect(api.getSearchStatus.calls.count()).toBe(before + 1);
    tick(5000);
    expect(api.getSearchStatus.calls.count()).toBe(before + 2);
    facade.cancel();
  }));
  it('pauses polling in a hidden tab and resumes without spending the time budget', fakeAsync(() => {
    let visibility: DocumentVisibilityState = 'visible';
    spyOnProperty(document, 'visibilityState').and.callFake(() => visibility);
    api.getSearchStatus.and.returnValue(of(result));
    const errors: string[] = [];
    facade.events.subscribe((event) => {
      if (event.kind === 'error') errors.push(event.message);
    });
    facade.execute(input, true);
    visibility = 'hidden';
    tick(11 * 60000); // longer than the 10 minute polling budget
    expect(api.getSearchStatus).not.toHaveBeenCalled();
    visibility = 'visible';
    document.dispatchEvent(new Event('visibilitychange'));
    tick(0);
    expect(api.getSearchStatus).toHaveBeenCalledTimes(1);
    expect(errors).toEqual([]);
    facade.cancel();
  }));
  it('ignores cancelled retry responses', () => {
    facade.execute(input, true);
    facade.cancel();
    api.scrapeJobs.and.returnValue(of({ ...result, status: 'failed', isScraping: false }));
    facade.execute(input, true);
    const response = new Subject<JobSearchResponse>();
    api.retryProcessing.and.returnValue(response);
    let events = 0;
    facade.events.subscribe(() => events++);
    facade.retry();
    facade.cancel();
    response.next(result);
    expect(events).toBe(0);
  });
});
