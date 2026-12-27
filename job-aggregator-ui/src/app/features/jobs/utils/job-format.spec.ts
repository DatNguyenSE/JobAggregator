import { describeExpiry, formatSalary, parseSalary } from './job-format';

describe('parseSalary', () => {
  it('takes the first amount as the headline and lists the other items', () => {
    const pay = parseSalary('13tr/tháng + 4tr chuyên cần + 2tr tăng ca + thùng + phụ cấp');
    expect(pay.headline).toBe('13tr/tháng');
    expect(pay.extras).toEqual(['4tr chuyên cần', '2tr tăng ca', 'thùng', 'phụ cấp']);
  });

  it('keeps a range and its unit together', () => {
    expect(
      parseSalary('Lương từ 37.500 – 40.000đ/giờ\nCó tip riêng + phụ cấp gửi xe').headline,
    ).toBe('Từ 37.500 – 40.000đ/giờ');
    expect(parseSalary('Part time: 26k - 28k/h').headline).toBe('26k - 28k/h');
    expect(parseSalary('8 - 20+ triệu/tháng (Không lương cứng)').headline).toBe(
      '8 - 20+ triệu/tháng',
    );
  });

  it('reads English wording', () => {
    expect(parseSalary('Senior Java Developer: Up to 55M gross/tháng').headline).toBe(
      'Up to 55M gross/tháng',
    );
  });

  it('drops label-only lines and keeps the remaining lines as extras', () => {
    const pay = parseSalary('Lương chính thức:\nFull time: thu nhập từ 6.500.000 VNĐ + thưởng');
    expect(pay.headline).toBe('Từ 6.500.000 VNĐ');
    expect(pay.extras).toEqual(['thưởng']);
  });

  it('shows "Thỏa thuận" when no amount is given', () => {
    const pay = parseSalary('Lương thỏa thuận khi phỏng vấn.\nHoa hồng 1% trên doanh thu tiệm.');
    expect(pay.headline).toBe('Thỏa thuận');
    expect(pay.extras).toEqual(['Hoa hồng 1% trên doanh thu tiệm.']);
  });

  it('prefers the official salary over the probation rate', () => {
    const pay = parseSalary('Lương thử việc: 23.000đ/giờ\nLương chính thức: 25.000đ/giờ');
    expect(pay.headline).toBe('25.000đ/giờ');
    expect(pay.extras).toEqual(['Lương thử việc: 23.000đ/giờ']);
  });

  it('uses the label line above an amount to tell official from probation', () => {
    const pay = parseSalary(
      'Lương học việc/ thử việc: 22k - 23k / h\nLương chính thức:\nFull time: thu nhập từ 6.500.000 VNĐ + thưởng',
    );
    expect(pay.headline).toBe('Từ 6.500.000 VNĐ');
    expect(pay.extras).toContain('Lương học việc/ thử việc: 22k - 23k / h');
  });

  it('prefers official inside one line', () => {
    expect(parseSalary('Thử việc 8tr, chính thức 10tr').headline).toBe('10tr');
  });

  it('falls back to the probation amount when it is the only one', () => {
    expect(parseSalary('Lương thử việc: 7 triệu').headline).toBe('7 triệu');
  });

  it('is empty for blank input', () => {
    expect(parseSalary('')).toEqual({ headline: '', extras: [], lines: [] });
  });
});

describe('formatSalary', () => {
  it('still converts Vieclam24h raw VND', () => {
    expect(formatSalary('8000000 - 10000000 VNĐ')).toBe('8 - 10 triệu');
  });

  it('never returns a long block of text for free-form pay', () => {
    const long =
      'Lương học việc: 22k - 23k / h\nLương chính thức: 25k/h\nThưởng chuyên cần\nTăng lương 6 tháng';
    expect(formatSalary(long)).toBe('25k/h');
  });
});

describe('describeExpiry', () => {
  const now = new Date('2026-05-10T00:00:00Z');
  const inDays = (days: number) => new Date(now.getTime() + days * 86_400_000).toISOString();

  it('counts the days left and flags the last three', () => {
    expect(describeExpiry(inDays(12), false, now)).toEqual({
      text: 'Còn 12 ngày',
      short: 'Còn 12 ngày',
      state: 'open',
    });
    expect(describeExpiry(inDays(2), false, now)?.state).toBe('soon');
  });

  it('keeps the estimate out of the badge wording', () => {
    expect(describeExpiry(inDays(20), true, now)).toEqual({
      text: 'Chưa rõ hạn (ước tính: 20 ngày)',
      short: 'Chưa rõ hạn',
      state: 'estimated',
    });
  });

  it('reports a past deadline and nothing without one', () => {
    expect(describeExpiry(inDays(-1), false, now)?.short).toBe('Đã hết hạn');
    expect(describeExpiry(inDays(-1), true, now)?.short).toBe('Có thể đã hết tuyển');
    expect(describeExpiry(null, false, now)).toBeNull();
  });
});
