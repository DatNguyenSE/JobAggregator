import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { JobUserStatus } from '../../models/job.model';
import { JobService } from '../../services/job.service';
import { ApplicationStatusComponent } from './application-status';

describe('Application status toggle', () => {
  let fixture: ComponentFixture<ApplicationStatusComponent>;
  let api: jasmine.SpyObj<JobService>;

  const buttons = () =>
    Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('.status-btn'),
    );
  const applied = () => buttons()[0];
  const rejected = () => buttons()[1];
  const status = () => fixture.componentInstance.status();

  beforeEach(() => {
    api = jasmine.createSpyObj<JobService>('JobService', ['setUserStatus']);
    TestBed.configureTestingModule({
      imports: [ApplicationStatusComponent],
      providers: [{ provide: JobService, useValue: api }],
    });
    fixture = TestBed.createComponent(ApplicationStatusComponent);
    fixture.componentRef.setInput('jobId', 'job-1');
    fixture.detectChanges();
  });

  function answer(value: JobUserStatus | null) {
    api.setUserStatus.and.returnValue(of({ jobId: 'job-1', status: value }));
  }

  it('marks a job applied and shows it as pressed', () => {
    answer('applied');
    applied().click();
    fixture.detectChanges();
    expect(api.setUserStatus).toHaveBeenCalledWith('job-1', 'applied');
    expect(status()).toBe('applied');
    expect(applied().getAttribute('aria-pressed')).toBe('true');
    expect(rejected().getAttribute('aria-pressed')).toBe('false');
  });

  it('switches from applied to rejected', () => {
    fixture.componentInstance.status.set('applied');
    answer('rejected');
    rejected().click();
    fixture.detectChanges();
    expect(api.setUserStatus).toHaveBeenCalledWith('job-1', 'rejected');
    expect(status()).toBe('rejected');
  });

  it('clears the mark when the pressed button is pressed again', () => {
    fixture.componentInstance.status.set('rejected');
    answer(null);
    rejected().click();
    fixture.detectChanges();
    expect(api.setUserStatus).toHaveBeenCalledWith('job-1', null);
    expect(status()).toBeNull();
  });

  it('shows the change at once and blocks a second click while saving', () => {
    const pending = new Subject<{ jobId: string; status: JobUserStatus | null }>();
    api.setUserStatus.and.returnValue(pending);
    applied().click();
    fixture.detectChanges();
    expect(status()).toBe('applied');
    expect(applied().disabled).toBeTrue();
    rejected().click();
    expect(api.setUserStatus).toHaveBeenCalledTimes(1);
    pending.next({ jobId: 'job-1', status: 'applied' });
    pending.complete();
    fixture.detectChanges();
    expect(applied().disabled).toBeFalse();
  });

  it('puts the previous mark back and explains when saving fails', () => {
    fixture.componentInstance.status.set('applied');
    api.setUserStatus.and.returnValue(throwError(() => new Error('offline')));
    rejected().click();
    fixture.detectChanges();
    expect(status()).toBe('applied');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[role="alert"]')?.textContent,
    ).toContain('Không lưu được');
  });

  it('does not let the click reach the card behind it', () => {
    answer('applied');
    const parentClick = jasmine.createSpy('parentClick');
    (fixture.nativeElement as HTMLElement).addEventListener('click', parentClick);
    applied().click();
    expect(parentClick).not.toHaveBeenCalled();
  });
});
