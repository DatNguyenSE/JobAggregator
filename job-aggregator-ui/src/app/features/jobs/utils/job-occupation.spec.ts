import { primaryOccupation } from './job-occupation';

describe('primaryOccupation', () => {
  it('picks the label whose parts appear in the title', () => {
    expect(
      primaryOccupation(
        ['Hành chính - Văn phòng', 'Bán hàng - Kinh doanh', 'Marketing'],
        ['Nhân viên kinh doanh bất động sản'],
      ),
    ).toBe('Bán hàng - Kinh doanh');
  });

  it('matches whole phrases only, ignoring accents and case', () => {
    // "nhân" alone must not pull in "Nhân sự".
    expect(primaryOccupation(['Nhân sự', 'Kho vận - Vật tư'], ['NHÂN VIÊN KHO VẬN ca đêm'])).toBe(
      'Kho vận - Vật tư',
    );
  });

  it('also reads the roles', () => {
    expect(
      primaryOccupation(
        ['Thực phẩm - Đồ uống', 'Nhà hàng - Khách sạn'],
        ['Tuyển gấp', 'Khách sạn'],
      ),
    ).toBe('Nhà hàng - Khách sạn');
  });

  it('keeps the first label when nothing matches or scores tie', () => {
    expect(primaryOccupation(['Marketing', 'Bán hàng - Kinh doanh'], ['Tuyển gấp'])).toBe(
      'Marketing',
    );
    expect(primaryOccupation(['Marketing', 'Kế toán'], ['Marketing kế toán'])).toBe('Marketing');
  });

  it('handles missing or single labels', () => {
    expect(primaryOccupation(undefined, ['x'])).toBeNull();
    expect(primaryOccupation(['', '  '], ['x'])).toBeNull();
    expect(primaryOccupation(['Kế toán'], [])).toBe('Kế toán');
  });
});
