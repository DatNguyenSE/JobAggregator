import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { ProfileResponse, ProfileService } from '../../../profile/services/profile.service';
import { ApplyService, CvState, GmailStatus } from '../../services/apply.service';
import { ApplySettingsComponent } from './apply-settings';

describe('Apply settings tab', () => {
  let fixture: ComponentFixture<ApplySettingsComponent>;
  let api: jasmine.SpyObj<ApplyService>;
  let profiles: jasmine.SpyObj<ProfileService>;
  const host = () => fixture.nativeElement as HTMLElement;
  const cvInput = () => host().querySelector<HTMLInputElement>('.drop input[type="file"]');
  const profile = (fullName: string | null): ProfileResponse => ({
    canEdit: true,
    occupationCatalog: [],
    profile: {
      desiredOccupations: [],
      skills: null,
      province: null,
      district: null,
      preferredShifts: null,
      salaryMinVnd: null,
      salaryMaxVnd: null,
      salaryPeriod: null,
      fullName,
    },
  });
  const noGmail: GmailStatus = {
    configured: true,
    connected: false,
    email: null,
    needsReconnect: false,
  };

  function open(cv: CvState | 'fail', fullName: string | null = null) {
    api = jasmine.createSpyObj<ApplyService>('ApplyService', [
      'getCv',
      'uploadCv',
      'getTemplate',
      'saveTemplate',
      'getGmail',
      'connectGmail',
      'disconnectGmail',
    ]);
    api.getCv.and.returnValue(cv === 'fail' ? throwError(() => new Error('500')) : of(cv));
    api.getTemplate.and.returnValue(of({ body: null, variables: [] }));
    api.getGmail.and.returnValue(of(noGmail));
    profiles = jasmine.createSpyObj<ProfileService>('ProfileService', ['load', 'saveFullName']);
    profiles.load.and.returnValue(of(profile(fullName)));
    TestBed.configureTestingModule({
      imports: [ApplySettingsComponent],
      providers: [
        provideRouter([]),
        { provide: ApplyService, useValue: api },
        { provide: ProfileService, useValue: profiles },
        { provide: AuthService, useValue: { user: signal({ displayName: 'Tên Cognito' }) } },
      ],
    });
    fixture = TestBed.createComponent(ApplySettingsComponent);
    fixture.detectChanges();
  }

  it('always shows the CV picker, enabled when storage is set up', () => {
    open({ configured: true, cv: null, maxBytes: 5 * 1024 * 1024 });
    expect(cvInput()).not.toBeNull();
    expect(cvInput()!.disabled).toBeFalse();
    expect(cvInput()!.accept).toContain('application/pdf');
    expect(host().querySelector('.drop')?.textContent).toContain('Chọn tệp CV');
  });

  it('shows the CV picker disabled, with the reason, when storage is not set up', () => {
    open({ configured: false, cv: null, maxBytes: 5 * 1024 * 1024 });
    expect(cvInput()!.disabled).toBeTrue();
    expect(host().querySelector('#apply-cv .notice')?.textContent).toContain('chưa bật nơi lưu CV');
  });

  it('still shows the CV picker when the CV API fails, with a retry', () => {
    open('fail');
    expect(cvInput()).not.toBeNull();
    expect(cvInput()!.disabled).toBeTrue();
    const retry = host().querySelector<HTMLButtonElement>('#apply-cv .link');
    expect(retry?.textContent).toContain('Thử lại');
    api.getCv.and.returnValue(of({ configured: true, cv: null, maxBytes: 5 * 1024 * 1024 }));
    retry!.click();
    fixture.detectChanges();
    expect(cvInput()!.disabled).toBeFalse();
  });

  it('uploads a picked PDF and shows it', () => {
    open({ configured: true, cv: null, maxBytes: 5 * 1024 * 1024 });
    api.uploadCv.and.returnValue(
      of({ cv: { fileName: 'CV A.pdf', sizeBytes: 2048, uploadedAt: '2026-12-12T08:00:00Z' } }),
    );
    const file = new File(['%PDF-1.4'], 'CV A.pdf', { type: 'application/pdf' });
    const input = cvInput()!;
    Object.defineProperty(input, 'files', { value: [file] });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(api.uploadCv).toHaveBeenCalledWith(file);
    expect(host().querySelector('.file')?.textContent).toContain('CV A.pdf');
    expect(host().querySelector('.drop')?.textContent).toContain('Thay CV khác');
  });

  it('refuses a file that is not a PDF before uploading', () => {
    open({ configured: true, cv: null, maxBytes: 5 * 1024 * 1024 });
    const input = cvInput()!;
    Object.defineProperty(input, 'files', { value: [new File(['x'], 'cv.docx')] });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(api.uploadCv).not.toHaveBeenCalled();
    expect(host().querySelector('#apply-cv .message.error')?.textContent).toContain('PDF');
  });

  it('saves only the name, and shows the account name as the fallback', () => {
    open({ configured: true, cv: null, maxBytes: 1 });
    const name = host().querySelector<HTMLInputElement>('#apply-full-name')!;
    expect(name.placeholder).toBe('Tên Cognito');
    profiles.saveFullName.and.returnValue(of({ fullName: 'Nguyễn Văn A' }));
    name.value = '  Nguyễn Văn A ';
    name.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    host().querySelector<HTMLButtonElement>('.name-row button')!.click();
    fixture.detectChanges();
    expect(profiles.saveFullName).toHaveBeenCalledWith('Nguyễn Văn A');
    expect(host().querySelector('#apply-name .message.ok')?.textContent).toContain('Đã lưu');
  });

  it('previews the letter with the user name and sample post values marked as samples', () => {
    open({ configured: true, cv: null, maxBytes: 1 }, 'Nguyễn Thành Đạt');
    const editor = host().querySelector<HTMLTextAreaElement>('textarea')!;
    editor.value = 'Em là {{ho_ten}}, ứng tuyển {{vi_tri}} tại {{ten_cong_ty}}.';
    editor.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const body = host().querySelector('.paper-body')!;
    expect(body.textContent?.replace(/\s+/g, ' ').trim()).toBe(
      'Em là Nguyễn Thành Đạt, ứng tuyển IT Supportmẫu tại Công ty FPTmẫu.',
    );
    expect(host().querySelectorAll('.paper-body mark.sample').length).toBe(2);
    const meta = host().querySelector('.paper-meta')!.textContent!.replace(/\s+/g, ' ');
    expect(meta).toContain('Tới: hr.fpt@gmail.com (tự khớp với bài tuyển)');
    expect(meta).toContain(
      'Tiêu đề: [Ứng tuyển vị trí thực tập sinh - Nguyễn Thành Đạt] (tự khớp với bài tuyển)',
    );
  });

  it('counts what is ready', () => {
    open(
      {
        configured: true,
        cv: { fileName: 'CV.pdf', sizeBytes: 10, uploadedAt: '2026-12-12T08:00:00Z' },
        maxBytes: 1,
      },
      'Nguyễn Văn A',
    );
    expect(host().querySelector('.ready-count')?.textContent?.replace(/\s+/g, '')).toBe('2/4');
    expect(host().querySelectorAll('.step.done').length).toBe(2);
  });
});
