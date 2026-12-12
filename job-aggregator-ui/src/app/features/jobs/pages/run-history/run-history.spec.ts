import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, Subject } from 'rxjs';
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
      'getRunStats',
      'getSearchStatus',
      'retryProcessing',
      'scrapeJobs',
    ]);
    api.getRunHistory.and.returnValue(of({ runs: [run], page: 1, hasMore: true }));
    api.getRunStats.and.returnValue(
      of({
        days: 30,
        totals: {
          runs: 1,
          newJobs: 2,
          updatedJobs: 1,
          matchedJobs: 3,
          requestedJobs: 20,
          filledJobs: 3,
          runsReachedTarget: 0,
          failedRuns: 1,
          runningRuns: 0,
        },
        daily: [{ date: '2026-09-19', runs: 1, newJobs: 2, updatedJobs: 1, matchedJobs: 3 }],
        bySource: [{ name: 'facebook', runs: 1, newJobs: 2 }],
        topGroups: [{ name: 'Nhóm việc làm', runs: 1, newJobs: 2 }],
        topKeywords: [],
        stopReasons: [{ name: 'failed', runs: 1, newJobs: 2 }],
      }),
    );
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

  it('loads personal history without starting a scrape', () => {
    expect(fixture.nativeElement.textContent).toContain('Nhóm việc làm');
    expect(api.getSearchStatus).not.toHaveBeenCalled();
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('shows the statistics for 30 days and reloads them for another range', () => {
    const text: string = fixture.nativeElement.textContent;
    expect(api.getRunStats).toHaveBeenCalledWith(30);
    expect(text).toContain('Thống kê cào');
    expect(text).toContain('Tin mới vào kho');
    expect(text).toContain('15%');
    expect(text).toContain('Có lỗi khi xử lý');
    fixture.componentInstance.setDays(7);
    expect(api.getRunStats).toHaveBeenCalledWith(7);
    fixture.componentInstance.setDays(7);
    expect(api.getRunStats).toHaveBeenCalledTimes(2);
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
});
