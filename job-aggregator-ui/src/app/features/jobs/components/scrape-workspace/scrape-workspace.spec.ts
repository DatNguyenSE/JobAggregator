import { AuthService } from '../../../../core/auth/services/auth.service';
import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Subject, of } from 'rxjs';
import { ScrapeWorkspaceComponent } from './scrape-workspace';
import { JobService } from '../../services/job.service';
import { JobSearchResponse, FacebookGroup } from '../../models/job.model';

describe('Stored catalog and explicit scraping', () => {
  let fixture: ComponentFixture<ScrapeWorkspaceComponent>;
  let component: ScrapeWorkspaceComponent;
  let api: jasmine.SpyObj<JobService>;
  const group: FacebookGroup = {
    id: 'g1',
    name: 'Group one',
    canonicalUrl: 'https://www.facebook.com/groups/group-one/',
    jobCount: 4,
  };
  const response = (pending = false): JobSearchResponse => ({
    requestId: pending ? 'r1' : null,
    jobs: [],
    requestedCount: 20,
    missingCount: 20,
    status: pending ? 'processing' : 'complete',
    isScraping: pending,
  });
  beforeEach(() => {
    localStorage.clear();
    api = jasmine.createSpyObj<JobService>('JobService', [
      'searchJobs',
      'getSearchStatus',
      'getGroups',
      'scrapeJobs',
      'retryProcessing',
    ]);
    api.searchJobs.and.returnValue(of(response()));
    api.getGroups.and.returnValue(of({ groups: [group], page: 1, hasMore: false }));
    api.scrapeJobs.and.returnValue(of(response(true)));
    api.getSearchStatus.and.returnValue(of({ ...response(), requestId: 'r1' }));
    TestBed.configureTestingModule({
      imports: [ScrapeWorkspaceComponent],
      providers: [
        // Job cards link to the detail page.
        provideRouter([]),
        { provide: JobService, useValue: api },
        {
          provide: AuthService,
          useValue: {
            isAdmin: () => false,
            user: () => null,
            restore: () => Promise.resolve(true),
          },
        },
      ],
    });
    fixture = TestBed.createComponent(ScrapeWorkspaceComponent);
    component = fixture.componentInstance;
    component.adminWorkspace = true;
    fixture.detectChanges();
    api.searchJobs.calls.reset();
    component.vl24Keyword = 'sale';
  });
  afterEach(() => fixture.destroy());
  it('allows active Pro to crawl both Facebook and Vieclam24h in the user workspace', () => {
    const auth = TestBed.inject(AuthService);
    spyOn(auth, 'isAdmin').and.returnValue(false);
    spyOn(auth, 'user').and.returnValue({
      id: 'pro',
      role: 'User',
      status: 'Active',
      plan: 'Pro',
      canScrape: true,
      limits: {
        facebookGroupLimit: 4,
        postsPerRun: 20,
        groupsUsed: 0,
        facebookJobsPerDay: 100,
        facebookJobsUsed: 0,
        vieclam24hJobsPerDay: 300,
        vieclam24hJobsUsed: 0,
        resetsAt: '2026-09-20T17:00:00Z',
        period: 'day',
        resetTimeZone: 'Asia/Ho_Chi_Minh',
      },
    });
    component.adminWorkspace = false;
    expect(component.canScrape).toBeTrue();
    component.setTab('facebook');
    expect(component.canScrape).toBeTrue();
    expect(component.postLimit).toBe(20);
    expect(component.isAdmin).toBeFalse();
  });
  it('does not enable crawling for an expired Pro profile', () => {
    const auth = TestBed.inject(AuthService);
    spyOn(auth, 'isAdmin').and.returnValue(false);
    spyOn(auth, 'user').and.returnValue({
      id: 'expired',
      role: 'User',
      status: 'Active',
      plan: 'Free',
      canScrape: false,
    });
    component.adminWorkspace = false;
    component.setTab('facebook');
    component.startScrape();
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('keeps admin crawl controls out of the user page', () => {
    component.adminWorkspace = false;
    fixture.detectChanges();
    component.startScrape();
    expect(component.isAdmin).toBeFalse();
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('blocks crawling for ordinary users', () => {
    component.adminWorkspace = false;
    fixture.detectChanges();
    component.startScrape();
    expect(component.isAdmin).toBeFalse();
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('reads DB without scraping even when empty', fakeAsync(() => {
    component.searchJobs();
    tick(4000);
    expect(api.searchJobs).toHaveBeenCalledTimes(1);
    expect(api.scrapeJobs).not.toHaveBeenCalled();
    expect(api.getSearchStatus).not.toHaveBeenCalled();
  }));
  it('loads groups without crawling or automatically selecting a group', () => {
    component.setTab('facebook');
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelectorAll('.group-card').length).toBe(1);
    expect(api.searchJobs).not.toHaveBeenCalled();
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('selects a group and filters saved jobs by group identity', () => {
    component.setTab('facebook');
    component.selectGroup(group);
    expect(api.searchJobs.calls.mostRecent().args[0].facebookGroupId).toBe('g1');
    component.fbSearchText = 'bếp';
    component.searchJobs();
    expect(api.searchJobs.calls.mostRecent().args[0].keyword).toBe('bếp');
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('paginates through the database', () => {
    component.searchJobs();
    component.changePage(1);
    expect(api.searchJobs.calls.mostRecent().args[0].page).toBe(2);
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('builds a Facebook group search link with the separate, encoded keyword', () => {
    component.setTab('facebook');
    component.newGroup();
    component.facebookGroupUrl = 'https://www.facebook.com/groups/558952182482387?ref=share';
    component.facebookGroupSearchKeyword = '  nhân viên văn phòng  ';
    fixture.detectChanges();
    const link: HTMLAnchorElement = fixture.nativeElement.querySelector(
      '.facebook-group-search-link',
    );
    expect(link.getAttribute('href')).toBe(
      'https://www.facebook.com/groups/558952182482387/search/?q=nh%C3%A2n%20vi%C3%AAn%20v%C4%83n%20ph%C3%B2ng',
    );
    expect(link.target).toBe('_blank');
    expect(api.searchJobs).not.toHaveBeenCalled();
    expect(api.scrapeJobs).not.toHaveBeenCalled();
  });
  it('disables the Facebook search link for a blank keyword or an invalid group URL', () => {
    component.setTab('facebook');
    component.newGroup();
    fixture.detectChanges();
    const link: HTMLAnchorElement = fixture.nativeElement.querySelector(
      '.facebook-group-search-link',
    );
    expect(link.getAttribute('href')).toBeNull();
    component.facebookGroupSearchKeyword = 'nhân viên';
    component.facebookGroupUrl = 'https://example.com/groups/558952182482387/';
    fixture.detectChanges();
    expect(link.getAttribute('href')).toBeNull();
    expect(link.getAttribute('aria-disabled')).toBe('true');
  });
  it('crawls Facebook by group and count without the saved-job keyword', fakeAsync(() => {
    component.setTab('facebook');
    component.selectGroup(group);
    component.fbSearchText = '  thu ngân  ';
    component.facebookGroupSearchKeyword = '  ';
    component.startScrape();
    const input = api.scrapeJobs.calls.mostRecent().args[0];
    expect(input.keyword).toBe('');
    expect(input.facebookSearchKeyword).toBeUndefined();
    expect(input.facebookGroupUrl).toBe(group.canonicalUrl);
    expect(input.maxJobs).toBe(component.maxJobs);
    expect(input.facebookGroupId).toBe('g1');
    tick(3000);
    expect(api.getSearchStatus).toHaveBeenCalledTimes(1);
    expect(api.scrapeJobs).toHaveBeenCalledTimes(1);
  }));
  it('uses the typed Facebook keyword in the primary crawl button', fakeAsync(() => {
    component.setTab('facebook');
    component.selectGroup(group);
    component.showScrapeForm = true;
    component.maxJobs = 5;
    fixture.detectChanges();
    const field: HTMLInputElement = fixture.nativeElement.querySelector(
      '#facebook-group-search-keyword',
    );
    const button: HTMLButtonElement = fixture.nativeElement.querySelector('.main-scrape-btn');
    expect(button.textContent?.trim()).toBe('Lấy tin mới từ nhóm');
    field.value = '  thu ngân  ';
    field.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(button.textContent?.trim()).toBe('Lấy tin theo từ khóa');
    button.click();
    const input = api.scrapeJobs.calls.mostRecent().args[0];
    expect(input.facebookSearchKeyword).toBe('thu ngân');
    expect(input.facebookGroupId).toBe(group.id);
    expect(input.maxJobs).toBe(5);
    tick(3000);
  }));
  it('shows a completed crawl with no matching jobs as information', fakeAsync(() => {
    const message = 'Apify trả 2/2 mục. Đã xử lý 1 bài. 1 không tuyển dụng, 0 lỗi.';
    api.getSearchStatus.and.returnValue(of({ ...response(), requestId: 'r1', message }));
    component.setTab('facebook');
    component.selectGroup(group);
    component.startScrape();
    tick(3000);
    fixture.detectChanges();
    const alert = fixture.nativeElement.querySelector('.info-alert');
    expect(alert?.textContent).toContain(message);
    expect(fixture.nativeElement.querySelector('.error-alert')).toBeNull();
  }));
  it('rejects invalid new-group links before starting a crawl', () => {
    component.setTab('facebook');
    component.newGroup();
    component.facebookGroupUrl = 'https://evil.com/groups/a/';
    component.startScrape();
    expect(api.scrapeJobs).not.toHaveBeenCalled();
    expect(component.facebookUrlError).toBeTruthy();
  });
  it('shows crawl controls for authenticated admin', () => {
    expect(component.isAdmin).toBeTrue();
    expect(fixture.nativeElement.querySelector('#admin-token')).toBeNull();
  });
  it('cancels stale responses on tab changes', () => {
    const old = new Subject<JobSearchResponse>();
    api.searchJobs.and.returnValue(old);
    component.searchJobs();
    component.setTab('facebook');
    old.next({ ...response(), message: 'stale' });
    expect(component.message).not.toBe('stale');
    expect(component.jobs).toEqual([]);
  });
  it('lists saved jobs as the tiles of the home page', () => {
    component.session.jobs = [
      {
        id: 'flower',
        title: 'Nhân viên gói hoa, cắm hoa, soạn và đóng hàng',
        platform: 'facebook',
        externalId: 'flower',
        sourceUrl: '',
        postedDate: '2026-09-15',
      },
    ];
    component.session.hasSearched = true;
    fixture.detectChanges();
    const tiles = fixture.nativeElement.querySelectorAll('app-job-tile');
    expect(tiles.length).toBe(1);
    expect(tiles[0].textContent).toContain('Nhân viên gói hoa, cắm hoa, soạn và đóng hàng');
  });
  it('shows the fetch count and action only once a group can be fetched', () => {
    component.setTab('facebook');
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.main-scrape-btn')).toBeNull();
    expect(fixture.nativeElement.querySelector('#scrape-count')).toBeNull();
    component.selectGroup(group);
    component.showScrapeForm = true;
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.main-scrape-btn')).not.toBeNull();
    const count: HTMLInputElement = fixture.nativeElement.querySelector('#scrape-count');
    count.value = '999';
    count.dispatchEvent(new Event('change'));
    expect(component.maxJobs).toBe(component.postLimit);
  });
});
