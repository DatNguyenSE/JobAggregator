import { TestBed } from '@angular/core/testing';
import { UserAvatarComponent, initialsOf } from './user-avatar';

describe('initialsOf', () => {
  it('takes the first and last word of a name', () => {
    expect(initialsOf('Nguyễn Văn An')).toBe('NA');
    expect(initialsOf('đỗ minh')).toBe('ĐM');
  });

  it('uses the first two letters of a single word, and the two parts of an email', () => {
    expect(initialsOf('An')).toBe('AN');
    expect(initialsOf('an@gmail.com')).toBe('AC');
  });

  it('falls back to a question mark', () => {
    expect(initialsOf('')).toBe('?');
    expect(initialsOf(null)).toBe('?');
  });
});

describe('UserAvatarComponent', () => {
  function render(inputs: { pro?: boolean; src?: string }) {
    const fixture = TestBed.createComponent(UserAvatarComponent);
    fixture.componentRef.setInput('name', 'Nguyễn Văn An');
    for (const [key, value] of Object.entries(inputs)) fixture.componentRef.setInput(key, value);
    fixture.detectChanges();
    return { fixture, host: fixture.nativeElement as HTMLElement };
  }

  it('shows the ring only for Pro accounts', () => {
    expect(render({ pro: true }).host.querySelector('.avatar.pro')).not.toBeNull();
    expect(render({ pro: false }).host.querySelector('.avatar.pro')).toBeNull();
  });

  it('shows initials without a picture and the picture when there is one', () => {
    expect(render({}).host.querySelector('.initials')?.textContent).toBe('NA');
    const { host } = render({ src: 'https://example.com/a.png' });
    expect(host.querySelector('img')?.getAttribute('src')).toBe('https://example.com/a.png');
    expect(host.querySelector('.initials')).toBeNull();
  });

  it('goes back to initials when the picture fails to load', () => {
    const { fixture, host } = render({ src: 'https://example.com/broken.png' });
    host.querySelector('img')?.dispatchEvent(new Event('error'));
    fixture.detectChanges();
    expect(host.querySelector('img')).toBeNull();
    expect(host.querySelector('.initials')?.textContent).toBe('NA');
  });
});
