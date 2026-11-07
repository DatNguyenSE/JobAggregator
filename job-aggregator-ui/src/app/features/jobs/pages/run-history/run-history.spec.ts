import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, Subject, throwError } from 'rxjs';
import { RunHistoryPage } from './run-history';
import { JobService } from '../../services/job.service';
import { JobSearchResponse, RunHistoryItem, RunHistoryResponse } from '../../models/job.model';

describe('Personal run history', () => {
  let fixture: ComponentFixture<RunHistoryPage>;
  let api: jasmine.SpyObj<JobService>;
  const run: RunHistoryItem = {
    id: 'run-one',
    platform: 'facebook',
    groupName: 'Nhóm việc làm',
    createdAt: '2026-09-19T03:00:00Z',
    completedAt: null,
    status: 'failed',
    message: null,
    requestedLimit: 20,
    fetchedCount: 5,
    insertedCount: 2,
    updatedCount: 1,
    failedCount: 2,
    canRetry: true,
  };
  const response: JobSearchResponse = {
    requestId: run.id,
    jobs: [],
    requestedCount: 20,
    missingCount: 20,
    status: 'failed',
    isScraping: false,
    canRetry: true,
    fetchedCount: 5,
  };
  beforeEach(() => {
    api = jasmine.createSpyObj<JobService>('JobService', [
      'getRunHistory',
      'getSearchStatus',
      'retryProcessing',
      'scrapeJobs',
    ]);
    api.getRunHistory.and.returnValue(of({ runs: [run], page: 1, hasMore: true }));
    api.getSearchStatus.and.returnValue(of(response));
    api.retryProcessing.and.returnValue(
      of({ ...response, status: 'processing', isScraping: true, canRetry: false }),
    );
    TestBed.configureTestingModule({
      imports: [RunHistoryPage],
      providers: [provideRouter([]), { provide: JobService, useValue: api }],
    });
    fixture = TestBed.createComponent(RunHistoryPage);
    fixture.detectChanges();
  });
  afterEach(() => fixture.destroy());

  it('loads personal history without starting a scrape or loading detail', () => {
    expect(fixture.nativeElement.textContent).toContain('Nhóm việc làm');
    expect(api.getSearchStatus).not.toHaveBeenCalled();
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('opens and resumes a running job, stopping polling on close', fakeAsync(() => {
    api.getSearchStatus.and.returnValue(
      of({ ...response, status: 'processing', isScraping: true }),
    );
    fixture.componentInstance.open(run);
    tick(3000);
    expect(api.getSearchStatus).toHaveBeenCalledTimes(2);
    fixture.componentInstance.close();
    tick(6000);
    expect(api.getSearchStatus).toHaveBeenCalledTimes(2);
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  }));
  it('retries only the selected saved data and prevents duplicate clicks', () => {
    fixture.componentInstance.open(run);
    fixture.componentInstance.retry();
    fixture.componentInstance.retry();
    expect(api.retryProcessing).toHaveBeenCalledOnceWith(run.id);
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('does not retry when the server says no saved data is available', () => {
    api.getSearchStatus.and.returnValue(of({ ...response, canRetry: false }));
    fixture.componentInstance.open(run);
    fixture.componentInstance.retry();
    fixture.detectChanges();
    expect(api.retryProcessing).not.toHaveBeenCalled();
    expect(fixture.nativeElement.textContent).not.toContain('Xử lý lại dữ liệu đã lấy');
  });
  it('ignores an older list response after changing pages', () => {
    const older = new Subject<RunHistoryResponse>();
    api.getRunHistory.and.returnValue(older);
    fixture.componentInstance.load(1);
    api.getRunHistory.and.returnValue(of({ runs: [], page: 2, hasMore: false }));
    fixture.componentInstance.load(2);
    older.next({ runs: [run], page: 1, hasMore: true });
    expect(fixture.componentInstance.page()).toBe(2);
    expect(fixture.componentInstance.runs()).toEqual([]);
  });
  it('shows detail errors and never offers a stale retry after switching runs', () => {
    fixture.componentInstance.open(run);
    api.getSearchStatus.and.returnValue(throwError(() => new Error('Không có quyền truy cập.')));
    fixture.componentInstance.open({ ...run, id: 'other' });
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Không có quyền truy cập.');
    expect(fixture.componentInstance.response()).toBeNull();
    expect(fixture.nativeElement.textContent).not.toContain('Xử lý lại dữ liệu đã lấy');
  });
});
