/** Lower-case, accent-free, punctuation-free form: "Bán hàng - Kinh doanh" -> "ban hang kinh doanh". */
export function foldText(value: string): string {
  return value
    .replace(/[đĐ]/g, 'd')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, ' ')
    .trim();
}
