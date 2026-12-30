import { ConfirmService } from '../../../../core/ui/confirm.service';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AppError } from '../../../../core/errors/app-error';
import { ApplyPreview, ApplyService } from '../../services/apply.service';
import { ApplyComposeComponent } from './apply-compose';

describe('Apply compose window', () => {
  let fixture: ComponentFixture<ApplyComposeComponent>;
  let api: jasmine.SpyObj<ApplyService>;
  const ready: ApplyPreview = {
    from: 'me@gmail.com',
    to: 'vuhuyentrang.hr08@gmail.com',
    subject: '[D&J - Nguyễn Văn A]',
    body: 'Kính gửi D&J,\nTôi là Nguyễn Văn A.',
    cvFileName: 'CV Nguyễn Văn A.pdf',
    cvSizeBytes: 1536000,
    missing: [],
    sentToday: 2,
    dailyLimit: 20,
  };
  const host = () => fixture.nativeElement as HTMLElement;
  const inputs = () => host().querySelectorAll<HTMLInputElement>('input');
  const textarea = () => host().querySelector<HTMLTextAreaElement>('textarea')!;
  const sendButton = () => host().querySelector<HTMLButtonElement>('.send')!;
  const type = (element: HTMLInputElement | HTMLTextAreaElement, value: string) => {
    element.value = value;
    element.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  };

  function open(preview: ApplyPreview) {
    api = jasmine.createSpyObj<ApplyService>('ApplyService', ['preview', 'send']);
    api.preview.and.returnValue(of(preview));
    TestBed.configureTestingModule({
      imports: [ApplyComposeComponent],
      providers: [provideRouter([]), { provide: ApplyService, useValue: api }],
    });
    fixture = TestBed.createComponent(ApplyComposeComponent);
    fixture.componentRef.setInput('jobId', 'job-1');
    fixture.detectChanges();
  }

  it('opens filled in like a Gmail draft: From, To, Subject, letter and the CV', () => {
    open(ready);
    expect(api.preview).toHaveBeenCalledWith('job-1');
    expect(host().querySelector('.from')?.textContent).toContain('me@gmail.com');
    expect(inputs()[0].value).toBe('vuhuyentrang.hr08@gmail.com');
    expect(inputs()[1].value).toBe('[D&J - Nguyễn Văn A]');
    expect(textarea().value).toBe('Kính gửi D&J,\nTôi là Nguyễn Văn A.');
    expect(host().querySelector('.attachment')?.textContent).toContain('CV Nguyễn Văn A.pdf');
    expect(host().querySelector('.attachment')?.textContent).toContain('1,5 MB');
    expect(sendButton().disabled).toBeFalse();
    expect(host().querySelector('.foot-note')?.textContent).toContain('2/20');
  });

  it('sends exactly what the user edited, then reports success', () => {
    open(ready);
    api.send.and.returnValue(of({ messageId: 'm1', status: 'applied' }));
    const sent = jasmine.createSpy('sent');
    fixture.componentInstance.sent.subscribe(sent);
    type(inputs()[0], 'hr@dj.vn');
    type(inputs()[1], 'Tiêu đề mới');
    type(textarea(), 'Thư đã sửa');
    sendButton().click();
    fixture.detectChanges();
    expect(api.send).toHaveBeenCalledWith('job-1', {
      to: 'hr@dj.vn',
      subject: 'Tiêu đề mới',
      body: 'Thư đã sửa',
    });
    expect(sent).toHaveBeenCalled();
    expect(host().querySelector('.success')?.textContent).toContain('hr@dj.vn');
  });

  it('sends with Ctrl+Enter', () => {
    open(ready);
    api.send.and.returnValue(of({ messageId: 'm1', status: 'applied' }));
    textarea().dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Enter', ctrlKey: true, bubbles: true }),
    );
    expect(api.send).toHaveBeenCalledTimes(1);
  });

  it('lists what is missing with a link, and blocks sending until it is set up', () => {
    open({ ...ready, from: null, cvFileName: null, missing: ['gmail', 'cv', 'template'] });
    const needs = host().querySelectorAll('.needs li');
    expect(needs.length).toBe(3);
    expect(host().querySelector('.needs li.blocking a')?.getAttribute('href')).toBe(
      '/profile?tab=apply',
    );
    expect(host().querySelector('.from')?.textContent).toContain('Chưa kết nối Gmail');
    expect(sendButton().disabled).toBeTrue();
  });

  it('a missing template alone does not block: the user writes the letter', () => {
    open({ ...ready, body: '', missing: ['template'] });
    expect(sendButton().disabled).toBeTrue();
    type(textarea(), 'Tự viết');
    expect(sendButton().disabled).toBeFalse();
  });

  it('shows the server field errors next to the fields', () => {
    open(ready);
    api.send.and.returnValue(
      throwError(
        () =>
          new AppError('x', 400, 'validation_error', undefined, {
            to: ['Nhập một địa chỉ email hợp lệ.'],
          }),
      ),
    );
    sendButton().click();
    fixture.detectChanges();
    expect(host().querySelector('.field-error')?.textContent).toContain('địa chỉ email hợp lệ');
    expect(host().querySelector('.row.invalid')).not.toBeNull();
  });

  it('stops at the daily limit', () => {
    open({ ...ready, sentToday: 20 });
    expect(sendButton().disabled).toBeTrue();
    expect(host().querySelector('.foot-note')?.textContent).toContain('Đã đủ 20 thư');
  });

  it('asks before throwing away an edited letter', async () => {
    open(ready);
    const closed = jasmine.createSpy('closed');
    fixture.componentInstance.closed.subscribe(closed);
    type(textarea(), 'Đang viết dở');
    const confirm = spyOn(TestBed.inject(ConfirmService), 'ask').and.resolveTo(false);
    await fixture.componentInstance.close();
    expect(confirm).toHaveBeenCalled();
    expect(closed).not.toHaveBeenCalled();
    confirm.and.resolveTo(true);
    await fixture.componentInstance.close();
    expect(closed).toHaveBeenCalled();
  });

  it('opens as a modal dialog naming the post, and closes from the backdrop', () => {
    open(ready);
    fixture.componentRef.setInput('jobTitle', 'IT SUPPORT');
    fixture.componentRef.setInput('employer', 'HIGHGATE');
    fixture.detectChanges();
    expect(host().querySelector('[role="dialog"]')?.getAttribute('aria-modal')).toBe('true');
    expect(host().querySelector('.head-text p')?.textContent).toContain('IT SUPPORT');
    expect(host().querySelector('.head-text p')?.textContent).toContain('HIGHGATE');
    expect(document.body.style.overflow).toBe('hidden');
    const closed = jasmine.createSpy('closed');
    fixture.componentInstance.closed.subscribe(closed);
    host().querySelector<HTMLElement>('.backdrop')!.click();
    expect(closed).toHaveBeenCalled();
    fixture.destroy();
    expect(document.body.style.overflow).not.toBe('hidden');
  });
});
