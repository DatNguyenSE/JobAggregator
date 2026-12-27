import { TestBed } from '@angular/core/testing';
import { FilterPopoverComponent } from './filter-popover';

describe('FilterPopoverComponent', () => {
  function create(summary: string | null, clearable = false) {
    const fixture = TestBed.createComponent(FilterPopoverComponent);
    fixture.componentRef.setInput('label', 'Tỉnh / thành');
    fixture.componentRef.setInput('summary', summary);
    fixture.componentRef.setInput('clearable', clearable);
    fixture.detectChanges();
    return fixture;
  }

  it('shows the label while off, and the choice with the label kept for screen readers once on', () => {
    const off: HTMLElement = create(null).nativeElement;
    expect(off.querySelector('.trigger')?.textContent?.trim()).toBe('Tỉnh / thành');

    const on: HTMLElement = create('Hà Nội').nativeElement;
    const trigger = on.querySelector('.trigger')!;
    expect(trigger.classList).toContain('active');
    expect(trigger.querySelector('.summary')?.textContent).toBe('Hà Nội');
    expect(trigger.textContent?.replace(/\s+/g, ' ').trim()).toBe('Tỉnh / thành: Hà Nội');
  });

  it('offers an × only when clearable and on, and reports the click', () => {
    expect(create('Hà Nội').nativeElement.querySelector('.clear')).toBeNull();
    expect(create(null, true).nativeElement.querySelector('.clear')).toBeNull();

    const fixture = create('Hà Nội', true);
    let cleared = 0;
    fixture.componentInstance.cleared.subscribe(() => cleared++);
    const clear: HTMLButtonElement = fixture.nativeElement.querySelector('.clear');
    expect(clear.getAttribute('aria-label')).toBe('Bỏ lọc Tỉnh / thành');
    clear.click();
    expect(cleared).toBe(1);
    expect(document.activeElement).toBe(fixture.nativeElement.querySelector('.trigger'));
  });
});
