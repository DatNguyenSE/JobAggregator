import { TestBed } from '@angular/core/testing';
import {
  CompanyAvatarComponent,
  companyHue,
  companyInitials,
  companyLabel,
} from './company-avatar';

describe('companyLabel', () => {
  it('drops the legal-form words that start the name and keeps the rest whole', () => {
    expect(companyLabel('Công Ty TNHH Zensho Việt Nam')).toBe('Zensho Việt Nam');
    expect(companyLabel('Công Ty Cổ Phần Diệp Phú Thành')).toBe('Diệp Phú Thành');
    expect(companyLabel('Công Ty TNHH Licon')).toBe('Licon');
  });
  it('keeps the full name when nothing else is left', () => {
    expect(companyLabel('Công Ty TNHH')).toBe('Công Ty TNHH');
    expect(companyLabel('FPT Software')).toBe('FPT Software');
  });
  it('falls back to the job title, then a question mark', () => {
    expect(companyLabel('', 'Nhân viên phục vụ')).toBe('Nhân viên phục vụ');
    expect(companyLabel(null)).toBe('?');
  });
});

describe('companyInitials', () => {
  it('takes the first letters of the first two words after the legal-form words', () => {
    expect(companyInitials('Công Ty TNHH Thương Mại Dịch Vụ Minh Phát')).toBe('MP');
    expect(companyInitials('Công Ty Cổ Phần Giao Hàng Tiết Kiệm')).toBe('GH');
    expect(companyInitials('Công Ty TNHH Licon')).toBe('L');
  });
  it('keeps an acronym the name starts with', () => {
    expect(companyInitials('FPT Software')).toBe('FPT');
    expect(companyInitials('VNG Corporation')).toBe('VNG');
  });
  it('upper-cases Vietnamese letters and skips punctuation', () => {
    expect(companyInitials('"điện" máy xanh')).toBe('ĐM');
  });
  it('falls back to a question mark when there is no name', () => {
    expect(companyInitials(null)).toBe('?');
    expect(companyInitials('  ')).toBe('?');
  });
});

describe('companyHue', () => {
  it('is stable for the same name and within 0-359', () => {
    expect(companyHue('Công Ty A')).toBe(companyHue('Công Ty A'));
    expect(companyHue('Công Ty A')).toBeLessThan(360);
  });
});

describe('CompanyAvatarComponent', () => {
  function create(logoUrl: string | null) {
    const fixture = TestBed.createComponent(CompanyAvatarComponent);
    fixture.componentRef.setInput('name', 'Công Ty TNHH Licon');
    fixture.componentRef.setInput('logoUrl', logoUrl);
    fixture.detectChanges();
    return fixture;
  }

  it('shows the logo when a URL is given', () => {
    const el: HTMLElement = create('https://cdn.example.com/a.png').nativeElement;
    expect(el.querySelector('img.logo-img')).not.toBeNull();
    expect(el.querySelector('.tile')).toBeNull();
  });

  it('prints the company name in a tile when there is no logo', () => {
    const el: HTMLElement = create(null).nativeElement;
    expect(el.querySelector('img')).toBeNull();
    expect(el.querySelector('.tile')?.textContent?.trim()).toBe('Licon');
  });

  it('prints initials, with the name as the tile title, when asked for a monogram', () => {
    const fixture = TestBed.createComponent(CompanyAvatarComponent);
    fixture.componentRef.setInput('name', 'Công Ty TNHH Minh Phát');
    fixture.componentRef.setInput('monogram', true);
    fixture.detectChanges();
    const tile: HTMLElement | null = fixture.nativeElement.querySelector('.tile');
    expect(tile?.textContent?.trim()).toBe('MP');
    expect(tile?.getAttribute('title')).toBe('Minh Phát');
  });

  it('falls back to the name tile when the logo fails to load', () => {
    const fixture = create('https://cdn.example.com/broken.png');
    fixture.nativeElement.querySelector('img').dispatchEvent(new Event('error'));
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('img')).toBeNull();
    expect(fixture.nativeElement.querySelector('.tile')?.textContent?.trim()).toBe('Licon');
  });
});
