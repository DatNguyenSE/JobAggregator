import { describeRange, nextRange } from './range-filter';

const ORDER = ['a', 'b', 'c', 'd', 'e'];

describe('nextRange', () => {
  it('starts with the clicked level', () => {
    expect(nextRange(ORDER, [], 'c')).toEqual(['c']);
  });

  it('extends the range to a level outside it', () => {
    expect(nextRange(ORDER, ['c'], 'e')).toEqual(['c', 'd', 'e']);
    expect(nextRange(ORDER, ['c', 'd'], 'a')).toEqual(['a', 'b', 'c', 'd']);
  });

  it('starts over from a level inside the range', () => {
    expect(nextRange(ORDER, ['a', 'b', 'c'], 'b')).toEqual(['b']);
  });

  it('clears when the only chosen level is clicked again', () => {
    expect(nextRange(ORDER, ['c'], 'c')).toEqual([]);
  });

  it('ignores a level that is not on the scale', () => {
    expect(nextRange(ORDER, ['b'], 'zzz')).toEqual(['b']);
  });
});

describe('describeRange', () => {
  const options = ORDER.map((value) => ({ value, label: value.toUpperCase() }));

  it('names one level or the two ends of a range', () => {
    expect(describeRange(options, ['b'])).toBe('B');
    expect(describeRange(options, ['b', 'c', 'd'])).toBe('B – D');
  });

  it('is null when nothing is selected', () => {
    expect(describeRange(options, [])).toBeNull();
  });
});
