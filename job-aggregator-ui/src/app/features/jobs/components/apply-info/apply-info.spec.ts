import { ComponentFixture, TestBed } from '@angular/core/testing';
import { JobPost } from '../../models/job.model';
import { ApplyInfoComponent } from './apply-info';

describe('Apply info', () => {
  let fixture: ComponentFixture<ApplyInfoComponent>;
  const base: JobPost = {
    id: 'j1',
    title: 'IT Support',
    sourceUrl: 'https://www.facebook.com/groups/1/posts/2/',
    platform: 'facebook',
    externalId: 'dj',
    postedDate: '2026-12-01',
  };
  const host = () => fixture.nativeElement as HTMLElement;
  const render = (job: JobPost) => {
    fixture.componentRef.setInput('job', job);
    fixture.detectChanges();
  };

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [ApplyInfoComponent] });
    fixture = TestBed.createComponent(ApplyInfoComponent);
  });

  it('shows the sample post: email, subject with the name slot, phone with Zalo', () => {
    render({
      ...base,
      contactEmail: 'vuhuyentrang.hr08@gmail.com',
      applySubject: '[D&J - {{ho_ten}}]',
      contactPhone: '0339.432.783',
    });
    const mail = host().querySelector<HTMLAnchorElement>('a[href^="mailto:"]');
    expect(mail?.getAttribute('href')).toBe('mailto:vuhuyentrang.hr08@gmail.com');
    expect(host().querySelector('.subject')?.textContent?.replace(/\s+/g, '')).toBe(
      '[D&J-Họtêncủabạn]',
    );
    expect(host().querySelector('.slot')?.textContent?.trim()).toBe('Họ tên của bạn');
    expect(host().querySelector('a[href^="tel:"]')?.getAttribute('href')).toBe('tel:0339432783');
    const zalo = host().querySelector<HTMLAnchorElement>('a.zalo');
    expect(zalo?.href).toBe('https://zalo.me/0339432783');
    expect(zalo?.rel).toContain('noopener');
  });

  it('shows only what the post states', () => {
    render({ ...base, contactPhone: '0900000001' });
    expect(host().querySelector('a[href^="mailto:"]')).toBeNull();
    expect(host().querySelector('.subject')).toBeNull();
    expect(host().querySelector('a.zalo')).not.toBeNull();
  });

  it('keeps an unreadable phone text as written, without links', () => {
    render({ ...base, contactPhone: 'Inbox fanpage' });
    expect(host().textContent).toContain('Inbox fanpage');
    expect(host().querySelector('a[href^="tel:"]')).toBeNull();
  });

  it('sends Vieclam24h jobs to the source site', () => {
    render({ ...base, platform: 'vieclam24h', sourceUrl: 'https://vieclam24h.vn/job/1' });
    const source = host().querySelector<HTMLAnchorElement>('a.source');
    expect(source?.href).toBe('https://vieclam24h.vn/job/1');
    expect(source?.target).toBe('_blank');
  });

  it('renders nothing when the post says nothing about applying', () => {
    render(base);
    expect(host().querySelector('.apply')).toBeNull();
  });

  it('copies the email without toggling the card behind it', async () => {
    const write = jasmine.createSpy('writeText').and.resolveTo();
    spyOnProperty(navigator, 'clipboard', 'get').and.returnValue({
      writeText: write,
    } as unknown as Clipboard);
    render({ ...base, contactEmail: 'hr@x.vn' });
    const parentClick = jasmine.createSpy('parentClick');
    host().addEventListener('click', parentClick);
    host().querySelector<HTMLButtonElement>('.copy')!.click();
    // Let the clipboard promise and the component's then() settle.
    await write.calls.mostRecent().returnValue;
    await Promise.resolve();
    fixture.detectChanges();
    expect(write).toHaveBeenCalledWith('hr@x.vn');
    expect(parentClick).not.toHaveBeenCalled();
    expect(host().querySelector('.copy')?.textContent).toContain('Đã chép');
  });
});
